using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using ClinicPos.Api.Infrastructure;
using ClinicPos.Api.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace ClinicPos.Api.IntegrationTests;

public sealed class PatientsTenantIsolationTests
{
    [Fact]
    public async Task TenantB_Must_Not_See_TenantA_Patients()
    {
        await using var testDb = await PostgresTestDatabase.CreateAsync();
        await using var factory = new ClinicApiFactory(testDb.ConnectionString);
        using var client = factory.CreateClient();

        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Tenants.Add(new Tenant { Id = tenantA, Name = $"Tenant-A-{tenantA:N}" });
            db.Tenants.Add(new Tenant { Id = tenantB, Name = $"Tenant-B-{tenantB:N}" });
            await db.SaveChangesAsync();
        }

        var createRequest = new HttpRequestMessage(HttpMethod.Post, "/patients")
        {
            Content = JsonContent.Create(new
            {
                primaryBranchId = (Guid?)null,
                firstName = "Alice",
                lastName = "TenantA",
                phoneNumber = $"+1-555-{Random.Shared.Next(1000, 9999)}"
            })
        };
        AddTestAuthHeaders(createRequest, tenantA, "User");

        var createResponse = await client.SendAsync(createRequest);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

        var listAsTenantB = new HttpRequestMessage(HttpMethod.Get, "/patients");
        AddTestAuthHeaders(listAsTenantB, tenantB, "Viewer");

        var listResponse = await client.SendAsync(listAsTenantB);
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);

        var payload = await listResponse.Content.ReadFromJsonAsync<List<PatientResponseDto>>();
        Assert.NotNull(payload);
        Assert.Empty(payload!);
    }

    [Fact]
    public async Task SameTenant_DuplicatePhoneNumber_SecondCreate_MustFail()
    {
        await using var testDb = await PostgresTestDatabase.CreateAsync();
        await using var factory = new ClinicApiFactory(testDb.ConnectionString);
        using var client = factory.CreateClient();

        var tenantId = Guid.NewGuid();
        await SeedTenantAsync(factory, tenantId);

        var sharedPhone = $"+1-555-{Random.Shared.Next(1000, 9999)}";

        var firstCreate = new HttpRequestMessage(HttpMethod.Post, "/patients")
        {
            Content = JsonContent.Create(new
            {
                primaryBranchId = (Guid?)null,
                firstName = "John",
                lastName = "One",
                phoneNumber = sharedPhone
            })
        };
        AddTestAuthHeaders(firstCreate, tenantId, "User");

        var firstResponse = await client.SendAsync(firstCreate);
        Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);

        var secondCreate = new HttpRequestMessage(HttpMethod.Post, "/patients")
        {
            Content = JsonContent.Create(new
            {
                primaryBranchId = (Guid?)null,
                firstName = "Jane",
                lastName = "Two",
                phoneNumber = sharedPhone
            })
        };
        AddTestAuthHeaders(secondCreate, tenantId, "User");

        var secondResponse = await client.SendAsync(secondCreate);
        Assert.Equal(HttpStatusCode.Conflict, secondResponse.StatusCode);
    }

    private static async Task SeedTenantAsync(WebApplicationFactory<Program> factory, Guid tenantId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.Tenants.Add(new Tenant { Id = tenantId, Name = $"Tenant-{tenantId:N}" });
        await db.SaveChangesAsync();
    }

    private static void AddTestAuthHeaders(HttpRequestMessage request, Guid tenantId, string role)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue(TestAuthHandler.SchemeName);
        request.Headers.Add("X-Test-UserId", Guid.NewGuid().ToString());
        request.Headers.Add("X-Test-TenantId", tenantId.ToString());
        request.Headers.Add("X-Test-Role", role);
    }

    private sealed class ClinicApiFactory(string testDbConnectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("IntegrationTest");

            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = testDbConnectionString,
                    ["ConnectionStrings:Redis"] = "localhost:6379",
                    ["Jwt:Issuer"] = "ClinicPos",
                    ["Jwt:Audience"] = "ClinicPos.Api",
                    ["Jwt:SigningKey"] = "integration-tests-signing-key-32-characters-min",
                    ["RabbitMq:HostName"] = "localhost",
                    ["RabbitMq:Port"] = "5672",
                    ["RabbitMq:UserName"] = "guest",
                    ["RabbitMq:Password"] = "guest",
                    ["RabbitMq:PatientCreatedQueueName"] = "clinic.patient.created",
                    ["RabbitMq:AppointmentCreatedQueueName"] = "clinic.appointment.created"
                });
            });

            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IDistributedCache>();
                services.AddDistributedMemoryCache();

                services.RemoveAll<IEventPublisher>();
                services.AddSingleton<IEventPublisher, NoopEventPublisher>();

                services.AddAuthentication(options =>
                    {
                        options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                        options.DefaultChallengeScheme = TestAuthHandler.SchemeName;
                    })
                    .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });
            });
        }
    }

    private sealed class NoopEventPublisher : IEventPublisher
    {
        public Task PublishPatientCreatedAsync(object payload, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task PublishAppointmentCreatedAsync(object payload, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class TestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "Test";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var userId = Request.Headers["X-Test-UserId"].FirstOrDefault();
            var tenantId = Request.Headers["X-Test-TenantId"].FirstOrDefault();
            var role = Request.Headers["X-Test-Role"].FirstOrDefault();

            if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(tenantId) || string.IsNullOrWhiteSpace(role))
            {
                return Task.FromResult(AuthenticateResult.Fail("Missing test auth headers."));
            }

            var claims = new List<Claim>
            {
                new("userId", userId),
                new("tenantId", tenantId),
                new(ClaimTypes.Role, role),
                new("role", role)
            };

            var identity = new ClaimsIdentity(claims, SchemeName);
            var principal = new ClaimsPrincipal(identity);
            var ticket = new AuthenticationTicket(principal, SchemeName);

            return Task.FromResult(AuthenticateResult.Success(ticket));
        }
    }

    private sealed class PostgresTestDatabase : IAsyncDisposable
    {
        private readonly string _adminConnectionString;
        private readonly string _databaseName;

        private PostgresTestDatabase(string adminConnectionString, string databaseName)
        {
            _adminConnectionString = adminConnectionString;
            _databaseName = databaseName;

            var builder = new NpgsqlConnectionStringBuilder(adminConnectionString)
            {
                Database = databaseName
            };
            ConnectionString = builder.ConnectionString;
        }

        public string ConnectionString { get; }

        public static async Task<PostgresTestDatabase> CreateAsync()
        {
            var adminConnectionString = Environment.GetEnvironmentVariable("TEST_POSTGRES_ADMIN_CONNECTION")
                                        ?? "Host=localhost;Port=5432;Database=postgres;Username=postgres;Password=postgres";
            var databaseName = $"clinic_pos_it_{Guid.NewGuid():N}";

            await using var conn = new NpgsqlConnection(adminConnectionString);
            await conn.OpenAsync();

            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = $"CREATE DATABASE \"{databaseName}\"";
                await cmd.ExecuteNonQueryAsync();
            }

            return new PostgresTestDatabase(adminConnectionString, databaseName);
        }

        public async ValueTask DisposeAsync()
        {
            await using var conn = new NpgsqlConnection(_adminConnectionString);
            await conn.OpenAsync();

            await using (var terminate = conn.CreateCommand())
            {
                terminate.CommandText = $"""
                    SELECT pg_terminate_backend(pid)
                    FROM pg_stat_activity
                    WHERE datname = '{_databaseName}' AND pid <> pg_backend_pid();
                """;
                await terminate.ExecuteNonQueryAsync();
            }

            await using (var drop = conn.CreateCommand())
            {
                drop.CommandText = $"DROP DATABASE IF EXISTS \"{_databaseName}\"";
                await drop.ExecuteNonQueryAsync();
            }
        }
    }

    private sealed record PatientResponseDto(
        Guid Id,
        Guid? PrimaryBranchId,
        string FirstName,
        string LastName,
        string PhoneNumber,
        DateTime CreatedAt);
}
