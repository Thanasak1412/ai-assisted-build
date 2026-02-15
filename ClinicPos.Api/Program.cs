using System.Text.Json;
using System.Security.Claims;
using System.Text;
using System.Net.Sockets;
using ClinicPos.Api.Infrastructure;
using ClinicPos.Api.Models;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddDbContext<ApplicationDbContext>(options =>
{
    options.UseNpgsql(
        builder.Configuration.GetConnectionString("DefaultConnection"),
        npgsqlOptions =>
        {
            npgsqlOptions.CommandTimeout(120);
            npgsqlOptions.EnableRetryOnFailure(maxRetryCount: 5, maxRetryDelay: TimeSpan.FromSeconds(10), errorCodesToAdd: null);
        });
});

builder.Services.AddStackExchangeRedisCache(options =>
{
    options.Configuration = builder.Configuration.GetConnectionString("Redis");
});

var redisConnectionString = builder.Configuration.GetConnectionString("Redis")
    ?? throw new InvalidOperationException("ConnectionStrings:Redis is required.");
builder.Services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redisConnectionString));

var jwtSection = builder.Configuration.GetSection("Jwt");
var jwtIssuer = jwtSection["Issuer"] ?? throw new InvalidOperationException("Jwt:Issuer is required.");
var jwtAudience = jwtSection["Audience"] ?? throw new InvalidOperationException("Jwt:Audience is required.");
var jwtSigningKey = jwtSection["SigningKey"] ?? throw new InvalidOperationException("Jwt:SigningKey is required.");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,
            ValidateAudience = true,
            ValidAudience = jwtAudience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSigningKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1),
            NameClaimType = "userId",
            RoleClaimType = "role"
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("ViewPatient", policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.RequireClaim("userId");
        policy.RequireClaim("tenantId");
        policy.RequireRole("Admin", "User", "Viewer");
    });

    options.AddPolicy("CreatePatient", policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.RequireClaim("userId");
        policy.RequireClaim("tenantId");
        policy.RequireRole("Admin", "User");
    });
});

builder.Services.Configure<RabbitMqOptions>(builder.Configuration.GetSection("RabbitMq"));
builder.Services.AddScoped<IEventPublisher, RabbitMqPublisher>();

builder.Services.AddCors(options =>
{
    options.AddPolicy("frontend", policy =>
    {
        policy
            .WithOrigins(builder.Configuration["FrontendOrigin"] ?? "http://localhost:3000")
            .AllowAnyMethod()
            .AllowAnyHeader();
    });
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("frontend");
app.UseAuthentication();
app.UseAuthorization();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    await RunMigrationsAndSeedAsync(db, logger);
}

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

if (app.Environment.IsDevelopment())
{
    app.MapGet("/dev/cache/patients", async (
        HttpContext httpContext,
        IConnectionMultiplexer multiplexer) =>
    {
        if (!TryGetTenantIdFromClaims(httpContext.User, out var tenantId))
        {
            return Results.Unauthorized();
        }

        var endpoint = multiplexer.GetEndPoints().FirstOrDefault();
        if (endpoint is null)
        {
            return Results.Ok(Array.Empty<object>());
        }

        var server = multiplexer.GetServer(endpoint);
        var database = multiplexer.GetDatabase();
        var pattern = BuildPatientsListCacheKey(tenantId, null).Replace("all", "*");

        var items = new List<CacheKeyInfo>();
        await foreach (var redisKey in server.KeysAsync(pattern: pattern))
        {
            var ttl = await database.KeyTimeToLiveAsync(redisKey);
            items.Add(new CacheKeyInfo(
                redisKey.ToString(),
                ttl.HasValue ? (int?)Math.Max(0, (int)ttl.Value.TotalSeconds) : null));
        }

        return Results.Ok(items.OrderBy(i => i.Key));
    }).RequireAuthorization("ViewPatient");
}

app.MapGet("/patients", async (
    ApplicationDbContext db,
    HttpContext httpContext,
    Guid? branchId,
    IDistributedCache cache,
    CancellationToken cancellationToken) =>
{
    if (!TryGetTenantIdFromClaims(httpContext.User, out var tenantId))
    {
        return Results.Unauthorized();
    }

    if (branchId.HasValue
        && TryGetBranchIdsFromClaims(httpContext.User, out var allowedBranchIds)
        && !allowedBranchIds.Contains(branchId.Value))
    {
        return Results.Forbid();
    }

    var cacheKey = BuildPatientsListCacheKey(tenantId, branchId);
    var cached = await cache.GetStringAsync(cacheKey, cancellationToken);

    if (!string.IsNullOrWhiteSpace(cached))
    {
        var cachedPatients = JsonSerializer.Deserialize<List<PatientResponse>>(cached);
        if (cachedPatients is not null)
        {
            return Results.Ok(cachedPatients);
        }
    }

    IQueryable<Patient> query = db.Patients
        .AsNoTracking()
        .Where(p => p.TenantId == tenantId);

    if (branchId.HasValue)
    {
        query = query.Where(p => p.PrimaryBranchId == branchId.Value);
    }

    var patients = await query
        .OrderByDescending(p => p.CreatedAt)
        .Select(p => new PatientResponse(p.Id, p.PrimaryBranchId, p.FirstName, p.LastName, p.PhoneNumber, p.CreatedAt))
        .ToListAsync(cancellationToken);

    await cache.SetStringAsync(
        cacheKey,
        JsonSerializer.Serialize(patients),
        new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5) },
        cancellationToken);

    return Results.Ok(patients);
}).RequireAuthorization("ViewPatient");

app.MapPost("/patients", async (
    CreatePatientRequest request,
    ApplicationDbContext db,
    HttpContext httpContext,
    IDistributedCache cache,
    IEventPublisher publisher,
    ILogger<Program> logger,
    CancellationToken cancellationToken) =>
{
    if (!TryGetTenantIdFromClaims(httpContext.User, out var tenantId))
    {
        return Results.Unauthorized();
    }

    if (string.IsNullOrWhiteSpace(request.FirstName)
        || string.IsNullOrWhiteSpace(request.LastName)
        || string.IsNullOrWhiteSpace(request.PhoneNumber))
    {
        return Results.BadRequest(new { error = "FirstName, LastName and PhoneNumber are required." });
    }

    var patient = new Patient
    {
        Id = Guid.NewGuid(),
        TenantId = tenantId,
        PrimaryBranchId = request.PrimaryBranchId,
        FirstName = request.FirstName.Trim(),
        LastName = request.LastName.Trim(),
        PhoneNumber = request.PhoneNumber.Trim()
    };

    db.Patients.Add(patient);

    try
    {
        await db.SaveChangesAsync(cancellationToken);
    }
    catch (DbUpdateException ex) when (IsUniqueViolation(ex))
    {
        return Results.Conflict(new { error = "PhoneNumber already exists for this tenant." });
    }

    await cache.RemoveAsync(BuildPatientsListCacheKey(tenantId, null), cancellationToken);
    if (patient.PrimaryBranchId.HasValue)
    {
        await cache.RemoveAsync(BuildPatientsListCacheKey(tenantId, patient.PrimaryBranchId), cancellationToken);
    }

    try
    {
        await publisher.PublishPatientCreatedAsync(new PatientCreatedEvent(
            patient.Id,
            patient.TenantId,
            patient.PrimaryBranchId,
            patient.FirstName,
            patient.LastName,
            patient.PhoneNumber,
            patient.CreatedAt), cancellationToken);
    }
    catch (Exception ex)
    {
        logger.LogWarning(ex, "Patient created but RabbitMQ publish failed.");
    }

    var response = new PatientResponse(patient.Id, patient.PrimaryBranchId, patient.FirstName, patient.LastName, patient.PhoneNumber, patient.CreatedAt);
    return Results.Created($"/patients/{patient.Id}", response);
}).RequireAuthorization("CreatePatient");

app.MapPost("/appointments", async (
    CreateAppointmentRequest request,
    ApplicationDbContext db,
    HttpContext httpContext,
    IEventPublisher publisher,
    ILogger<Program> logger,
    CancellationToken cancellationToken) =>
{
    if (!TryGetTenantIdFromClaims(httpContext.User, out var tenantId))
    {
        return Results.Unauthorized();
    }

    if (request.PatientId == Guid.Empty || request.StartsAt == default)
    {
        return Results.BadRequest(new { error = "PatientId and StartsAt are required." });
    }

    var patientExists = await db.Patients
        .AsNoTracking()
        .AnyAsync(p => p.Id == request.PatientId && p.TenantId == tenantId, cancellationToken);

    if (!patientExists)
    {
        return Results.BadRequest(new { error = "Patient not found for this tenant." });
    }

    var appointment = new Appointment
    {
        Id = Guid.NewGuid(),
        TenantId = tenantId,
        PatientId = request.PatientId,
        BranchId = request.BranchId,
        StartsAt = request.StartsAt
    };

    db.Appointments.Add(appointment);
    await db.SaveChangesAsync(cancellationToken);

    try
    {
        await publisher.PublishAppointmentCreatedAsync(new AppointmentCreatedEvent(
            "AppointmentCreated",
            appointment.Id,
            appointment.TenantId,
            appointment.PatientId,
            appointment.BranchId,
            appointment.StartsAt,
            appointment.CreatedAt), cancellationToken);
    }
    catch (Exception ex)
    {
        logger.LogWarning(ex, "Appointment created but RabbitMQ publish failed.");
    }

    var response = new AppointmentResponse(
        appointment.Id,
        appointment.TenantId,
        appointment.PatientId,
        appointment.BranchId,
        appointment.StartsAt,
        appointment.CreatedAt);

    return Results.Created($"/appointments/{appointment.Id}", response);
}).RequireAuthorization("CreatePatient");

app.Run();

static bool IsUniqueViolation(DbUpdateException ex)
{
    return ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}

static bool TryGetTenantIdFromClaims(ClaimsPrincipal user, out Guid tenantId)
{
    tenantId = Guid.Empty;

    if (user.Identity?.IsAuthenticated != true)
    {
        return false;
    }

    var tenantIdClaim = user.FindFirst("tenant_id")?.Value
        ?? user.FindFirst("tenantId")?.Value
        ?? user.FindFirst("TenantId")?.Value;

    return Guid.TryParse(tenantIdClaim, out tenantId);
}

static bool TryGetBranchIdsFromClaims(ClaimsPrincipal user, out HashSet<Guid> branchIds)
{
    branchIds = new HashSet<Guid>();

    var claims = user.FindAll("branches").Select(c => c.Value).ToList();
    if (claims.Count == 0)
    {
        return false;
    }

    foreach (var claimValue in claims)
    {
        var splitValues = claimValue.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var value in splitValues)
        {
            if (Guid.TryParse(value, out var branchId))
            {
                branchIds.Add(branchId);
            }
        }
    }

    return branchIds.Count > 0;
}

static string BuildPatientsListCacheKey(Guid tenantId, Guid? branchId)
{
    var branchSegment = branchId?.ToString() ?? "all";
    return $"tenant:{tenantId}:patients:list:{branchSegment}";
}

static async Task RunMigrationsAndSeedAsync(ApplicationDbContext db, ILogger logger, CancellationToken cancellationToken = default)
{
    const int maxAttempts = 8;

    for (var attempt = 1; attempt <= maxAttempts; attempt++)
    {
        try
        {
            await db.Database.MigrateAsync(cancellationToken);
            await DatabaseSeeder.SeedAsync(db, cancellationToken);
            return;
        }
        catch (Exception ex) when (IsTransientDatabaseStartupFailure(ex) && attempt < maxAttempts)
        {
            var delay = TimeSpan.FromSeconds(Math.Min(15, 2 * attempt));
            logger.LogWarning(ex,
                "Database migration/seeding transient failure on attempt {Attempt}/{MaxAttempts}. Retrying in {DelaySeconds}s.",
                attempt,
                maxAttempts,
                delay.TotalSeconds);
            await Task.Delay(delay, cancellationToken);
        }
    }

    await db.Database.MigrateAsync(cancellationToken);
    await DatabaseSeeder.SeedAsync(db, cancellationToken);
}

static bool IsTransientDatabaseStartupFailure(Exception exception)
{
    if (exception is TimeoutException)
    {
        return true;
    }

    if (exception is NpgsqlException)
    {
        return true;
    }

    if (exception is InvalidOperationException invalidOperationException
        && invalidOperationException.Message.Contains("transient", StringComparison.OrdinalIgnoreCase))
    {
        return true;
    }

    if (exception.InnerException is not null)
    {
        return IsTransientDatabaseStartupFailure(exception.InnerException);
    }

    return exception is SocketException;
}

public record CreatePatientRequest(Guid? PrimaryBranchId, string FirstName, string LastName, string PhoneNumber);
public record PatientResponse(Guid Id, Guid? PrimaryBranchId, string FirstName, string LastName, string PhoneNumber, DateTime CreatedAt);
public record PatientCreatedEvent(Guid PatientId, Guid TenantId, Guid? PrimaryBranchId, string FirstName, string LastName, string PhoneNumber, DateTime CreatedAt);
public record CreateAppointmentRequest(Guid PatientId, Guid? BranchId, DateTime StartsAt);
public record AppointmentResponse(Guid Id, Guid TenantId, Guid PatientId, Guid? BranchId, DateTime StartsAt, DateTime CreatedAt);
public record AppointmentCreatedEvent(string Name, Guid AppointmentId, Guid TenantId, Guid PatientId, Guid? BranchId, DateTime StartsAt, DateTime CreatedAt);
public record CacheKeyInfo(string Key, int? TtlSeconds);

public partial class Program;
