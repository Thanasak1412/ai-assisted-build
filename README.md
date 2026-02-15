# Clinic POS (Thin Vertical Slice)

Multi-tenant Clinic POS slice using .NET 10 Web API, PostgreSQL, Redis, RabbitMQ, and Next.js.

## Architecture Overview
- **Backend**: ASP.NET Core Minimal API (`ClinicPos.Api`)
- **Data**: PostgreSQL via EF Core (`ApplicationDbContext` + migrations)
- **Cache**: Redis for tenant-scoped patient list caching
- **Messaging**: RabbitMQ publish on `PatientCreated` and `AppointmentCreated`
- **Frontend**: Next.js (`clinicpos-web`)

## Tenant Safety Model
- Tenant context is taken from authenticated JWT claims (`tenantId`), never from request body.
- All patient reads apply explicit `Where(p => p.TenantId == tenantId)` filtering.
- Cache keys are tenant-scoped: `tenant:{tenantId}:patients:list:{branchId|all}`.
- Phone uniqueness is enforced by DB constraint: unique index on `(TenantId, PhoneNumber)`.
- Conflict handling relies on PostgreSQL unique constraint violation (`23505`), returning `409`.

## Assumptions & Trade-offs
- Thin-slice focus: minimal clean architecture, minimal abstraction.
- RabbitMQ publish is best-effort (no outbox yet).
- Seeder is idempotent and startup-based.
- Auth is JWT claim-based; no full login/password flow implemented yet.

## Run (One Command)
1. Copy env file:
   ```bash
   copy .env.example .env
   ```
2. Start full stack:
   ```bash
   docker compose up --build
   ```

URLs:
- Frontend: `http://localhost:3000`
- API: `http://localhost:5153`
- RabbitMQ UI: `http://localhost:15672` (guest/guest)

Backend startup behavior:
- Runs EF migrations automatically (`Database.MigrateAsync()`)
- Runs database seeder automatically (`DatabaseSeeder.SeedAsync(...)`)

## Environment Variables
See `.env.example` for all supported variables, including:
- Postgres: `POSTGRES_*`
- Redis: `REDIS_PORT`
- RabbitMQ: `RABBITMQ_*`
- JWT: `JWT_ISSUER`, `JWT_AUDIENCE`, `JWT_SIGNING_KEY`
- Ports/API URL: `API_PORT`, `FRONTEND_PORT`, `NEXT_PUBLIC_API_URL`

## Seeded Users (Identity Records)
Seeded users are inserted into DB for tenant/role association:
- `seed.admin` (Role: `Admin`)
- `seed.user` (Role: `User`)
- `seed.viewer` (Role: `Viewer`)

Current state:
- No username/password login endpoint yet.
- Use JWTs containing `userId`, `tenantId`, `role` (and optional `branches`) to call APIs.

## Example cURL Calls

Set token first (example only):
```bash
set TOKEN=<jwt_with_userId_tenantId_role_claims>
```

Create patient:
```bash
curl -X POST "http://localhost:5153/patients" ^
  -H "Authorization: Bearer %TOKEN%" ^
  -H "Content-Type: application/json" ^
  -d "{\"primaryBranchId\":null,\"firstName\":\"Jane\",\"lastName\":\"Doe\",\"phoneNumber\":\"+1-555-0100\"}"
```

List patients:
```bash
curl "http://localhost:5153/patients" ^
  -H "Authorization: Bearer %TOKEN%"
```

Create appointment (publishes `AppointmentCreated` with `TenantId`):
```bash
curl -X POST "http://localhost:5153/appointments" ^
  -H "Authorization: Bearer %TOKEN%" ^
  -H "Content-Type: application/json" ^
  -d "{\"patientId\":\"<patient-id>\",\"branchId\":null,\"startsAt\":\"2026-02-16T09:00:00Z\"}"
```

## Run Tests

Backend integration tests:
```bash
dotnet test ClinicPos.Api.IntegrationTests/ClinicPos.Api.IntegrationTests.csproj -v minimal
```

Frontend minimal integration test:
```bash
cd clinicpos-web
npm test
```
