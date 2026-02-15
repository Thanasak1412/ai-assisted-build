# AI Prompts Log (Reasoning-Focused)

## Scope
This file records the exact AI prompts used during the thin-slice delivery, what was accepted/rejected, how work was validated, and the key judgment calls made under a strict 90-minute-style scope.

## Exact Prompts Used

1. **Initial architecture and constraints**
   > "You are a senior .NET 10 backend engineer helping me build a multi-tenant Clinic POS system..."
   >
   > "Constraints: Backend .NET 10 Web API, PostgreSQL, Redis, RabbitMQ, Next.js, strict 90-minute timebox, thin vertical slice only..."
   >
   > "Architecture rules: tenant isolation mandatory, all queries filter by TenantId, PhoneNumber unique per Tenant, rely on DB constraints for concurrency, minimal clean architecture, avoid over-engineering..."

2. **RabbitMQ implementation check**
   > "The `RabbitMQ` to implement successfully yet?"

3. **Patient model and EF mapping**
   > "Create a Patient entity for a multi-tenant system..."
   >
   > "Add EF Core configuration: Unique index on (TenantId, PhoneNumber), CreatedAt default value = now(), proper column constraints."

4. **DbContext refactor**
   > "Create an ApplicationDbContext using EF Core for PostgreSQL... No automatic global query filter yet."

5. **Create patient endpoint rules**
   > "Create a REST endpoint... TenantId must come from authenticated user claims, not request body... catch unique constraint... return 201..."

6. **List patient endpoint rules**
   > "Create a GET endpoint to list patients... TenantId from claims, optional BranchId filter, sorted CreatedAt DESC, no cross-tenant data."

7. **JWT + policy auth**
   > "Configure JWT authentication... token must include userId, tenantId, role, branches (optional list). Enable role-based authorization using policies."

8. **Permission policy matrix**
   > "Create authorization policies... Admin/User/Viewer... Use policy-based authorization, not manual checks."

9. **Startup seeder + compose auto-run**
   > "Create a database seeder that runs on application startup... 1 Tenant, 2 Branches, 3 Users... idempotent... auto-run via docker compose."

10. **Build error handling**
    > "There are some error occurred... `Too many characters in character literal` from `DatabaseSeeder.cs`."

11. **Redis caching requirements**
    > "Add Redis caching to the List Patients endpoint... key format tenant:{tenantId}:patients:list:{branchId|all}, TTL 5 minutes, invalidate on CreatePatient..."

12. **Appointment event publishing**
    > "Add RabbitMQ publishing when Appointment is created... Event Name: AppointmentCreated... Payload must include TenantId... simple publisher service..."

13. **Tenant isolation integration test**
    > "Write an integration test: Tenant A creates a patient; Tenant B lists patients; Tenant B must not see Tenant A data. Use test database."

14. **Duplicate phone constraint integration test**
    > "Write a test: Same Tenant, create two patients with same PhoneNumber, second must fail. Use database constraint validation."

15. **Frontend minimal test**
    > "Create a minimal frontend test: render patient list page, create patient, verify patient appears in list..."

16. **Compose + auto-migrate/seed requirement**
    > "Create a docker-compose.yml for PostgreSQL, Redis, RabbitMQ, Backend, Frontend... one command... backend auto-runs migrations... seeder auto-runs."

17. **Professional README**
    > "Generate a professional README.md including architecture overview, tenant safety, assumptions/trade-offs, one-command run, .env.example, seeded users credentials, curl calls, tests..."

18. **Transient migration timeout issue**
    > (Runtime exception trace for migration timeout)

19. **Current request**
    > "Generate AI_PROMPTS.md including exact prompts, iterations, accepted/rejected, validation, trade-offs due to timebox... focus on reasoning and judgment."

## Iterations and Decision Outcomes

1. **Initial vertical slice scaffold**
   - **Accepted:** minimal API + Next.js + infra compose baseline.
   - **Rejected:** adding extra layers (generic repository/CQRS/event bus) to keep delivery tight.

2. **Tenant model hardening**
   - **Accepted:** DB-enforced uniqueness `(TenantId, PhoneNumber)` and claim-based tenant source.
   - **Rejected:** trusting tenant from request body/headers for write operations.

3. **Auth and authorization**
   - **Accepted:** JWT bearer + policy names (`CreatePatient`, `ViewPatient`) mapped to roles.
   - **Rejected:** manual controller role checks, to avoid drift and duplicated logic.

4. **Seeder strategy**
   - **Accepted:** idempotent startup seeding plus table bootstrap SQL for reused DB volumes.
   - **Rejected:** non-idempotent one-time scripts that fail on reruns.

5. **Caching strategy**
   - **Accepted:** tenant-scoped cache keys + branch suffix + selective invalidation on create.
   - **Rejected:** broad cache clear patterns that risk cross-tenant leakage.

6. **Messaging strategy**
   - **Accepted:** simple RabbitMQ publisher with distinct queues and best-effort publish.
   - **Rejected:** outbox/event bus complexity (deferred due to timebox).

7. **Testing strategy**
   - **Accepted:** high-value integration tests (tenant isolation + DB unique constraint) and one minimal frontend flow test.
   - **Rejected:** broad end-to-end framework setup (full Playwright stack) for this slice.

## Accepted vs Rejected (Summary)

### Accepted
- Claims-based tenant resolution.
- PostgreSQL constraints as source of concurrency truth.
- Explicit tenant filtering in queries.
- Policy-based authorization.
- Startup auto-migrate + auto-seed.
- Minimal, targeted tests that verify core risks.

### Rejected
- Generic repository abstraction.
- CQRS/event bus over-architecture.
- Full outbox reliability pattern (for now).
- Feature breadth beyond thin vertical slice.

## How Code Was Validated

- **Compile checks:** repeated `dotnet build` for API after each significant change.
- **Infra checks:** `docker compose config` and selective `docker compose up` service verification.
- **Runtime checks:** API smoke calls for tenant isolation and unique-constraint behavior.
- **Backend tests:** integration tests against a real PostgreSQL test DB:
  - Tenant A write / Tenant B read isolation.
  - Same-tenant duplicate phone returns conflict.
- **Frontend tests:** minimal UI test for create-and-list behavior using Vitest + RTL.
- **Error-driven fixes:** addressed seeder SQL casing mismatch and transient migration timeout with resilience logic.

## Trade-offs Made Due to Timebox

1. **Reliability vs speed**
   - Chose best-effort RabbitMQ publish (no outbox) to deliver working event flow quickly.

2. **Schema evolution**
   - Added migration support and startup migration execution, but avoided complex migration orchestration service.

3. **Auth completeness**
   - Implemented JWT claim validation/policies; deferred full login/token issuance flow.

4. **Test depth**
   - Focused on highest-risk multi-tenant/data-integrity scenarios, not exhaustive suite.

5. **Architecture purity**
   - Kept minimal clean structure with explicit code paths over deeper abstraction layers.

## Judgment Principles Applied

- Prefer **database guarantees** over in-memory checks for correctness under concurrency.
- Treat **tenant leakage prevention** as non-negotiable in data, cache, and auth layers.
- Use **small, explicit components** that are easy to inspect and operate.
- Prioritize **incremental verification** after each substantive change.
- Defer complexity that does not materially improve this thin slice within time constraints.
