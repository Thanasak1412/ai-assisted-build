using Microsoft.EntityFrameworkCore;

namespace ClinicPos.Api.Infrastructure;

public static class DatabaseSeeder
{
    private static readonly Guid TenantId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid BranchMainId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1");
    private static readonly Guid BranchDowntownId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb2");
    private static readonly Guid AdminUserId = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc1");
    private static readonly Guid UserUserId = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc2");
    private static readonly Guid ViewerUserId = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc3");

    public static async Task SeedAsync(ApplicationDbContext db, CancellationToken cancellationToken = default)
    {
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS tenants (
                "Id" uuid PRIMARY KEY,
                "Name" character varying(150) NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL DEFAULT now()
            );
            CREATE UNIQUE INDEX IF NOT EXISTS ux_tenants_name ON tenants ("Name");

            CREATE TABLE IF NOT EXISTS branches (
                "Id" uuid PRIMARY KEY,
                "TenantId" uuid NOT NULL,
                "Name" character varying(120) NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL DEFAULT now(),
                CONSTRAINT fk_branches_tenant FOREIGN KEY ("TenantId") REFERENCES tenants("Id") ON DELETE RESTRICT
            );
            CREATE UNIQUE INDEX IF NOT EXISTS ux_branches_tenant_name ON branches ("TenantId", "Name");

            CREATE TABLE IF NOT EXISTS users (
                "Id" uuid PRIMARY KEY,
                "TenantId" uuid NOT NULL,
                "BranchId" uuid NULL,
                "UserName" character varying(120) NOT NULL,
                "Role" character varying(30) NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL DEFAULT now(),
                CONSTRAINT fk_users_tenant FOREIGN KEY ("TenantId") REFERENCES tenants("Id") ON DELETE RESTRICT,
                CONSTRAINT fk_users_branch FOREIGN KEY ("BranchId") REFERENCES branches("Id") ON DELETE RESTRICT
            );
            CREATE UNIQUE INDEX IF NOT EXISTS ux_users_tenant_username ON users ("TenantId", "UserName");

            CREATE TABLE IF NOT EXISTS appointments (
                "Id" uuid PRIMARY KEY,
                "TenantId" uuid NOT NULL,
                "PatientId" uuid NOT NULL,
                "BranchId" uuid NULL,
                "StartsAt" timestamp with time zone NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL DEFAULT now(),
                CONSTRAINT fk_appointments_tenant FOREIGN KEY ("TenantId") REFERENCES tenants("Id") ON DELETE RESTRICT,
                CONSTRAINT fk_appointments_patient FOREIGN KEY ("PatientId") REFERENCES patients("Id") ON DELETE RESTRICT,
                CONSTRAINT fk_appointments_branch FOREIGN KEY ("BranchId") REFERENCES branches("Id") ON DELETE RESTRICT
            );
            CREATE INDEX IF NOT EXISTS ix_appointments_tenant_starts_at ON appointments ("TenantId", "StartsAt");
        """, cancellationToken);

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO tenants ("Id", "Name")
            VALUES ({TenantId}, 'Seed Clinic Tenant')
            ON CONFLICT ("Id") DO NOTHING;

            INSERT INTO branches ("Id", "TenantId", "Name")
            VALUES ({BranchMainId}, {TenantId}, 'Main Branch')
            ON CONFLICT ("Id") DO NOTHING;

            INSERT INTO branches ("Id", "TenantId", "Name")
            VALUES ({BranchDowntownId}, {TenantId}, 'Downtown Branch')
            ON CONFLICT ("Id") DO NOTHING;

            INSERT INTO users ("Id", "TenantId", "BranchId", "UserName", "Role")
            VALUES ({AdminUserId}, {TenantId}, {BranchMainId}, 'seed.admin', 'Admin')
            ON CONFLICT ("Id") DO NOTHING;

            INSERT INTO users ("Id", "TenantId", "BranchId", "UserName", "Role")
            VALUES ({UserUserId}, {TenantId}, {BranchDowntownId}, 'seed.user', 'User')
            ON CONFLICT ("Id") DO NOTHING;

            INSERT INTO users ("Id", "TenantId", "BranchId", "UserName", "Role")
            VALUES ({ViewerUserId}, {TenantId}, {BranchMainId}, 'seed.viewer', 'Viewer')
            ON CONFLICT ("Id") DO NOTHING;
        """, cancellationToken);
    }
}