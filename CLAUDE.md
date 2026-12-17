# FurnitureStore

E-commerce site for a single-branch furniture store (Hebrew, RTL), with a self-service showroom and an admin panel the store owner runs herself.

## Read first
- `docs/spec/איפיון חנות רהיטים.html` — the product spec. Features are F01–F40; sections marked "לבירור" are undecided and out of scope until decided.
- `docs/work-plan.html` — the development plan: stack, project structure, data model, requirements R1–R12, API contract, status transitions, indexes, cache, tests, and tasks T-00…T-73 with dependencies. **This is the source of truth for how to build.**
- `docs/design/` — design inspiration (turquoise + gold, Frank Ruhl Libre + Assistant) and the admin screen for category attributes.
- `docs/decisions.md` — decisions already taken. Do not reopen them without being asked.

## Stack
- Backend: ASP.NET Core Web API (.NET 8+), C#, EF Core, FluentValidation, ProblemDetails, Serilog.
- Database: **SQL Server Express** (Developer Edition or a container locally). Hebrew collation `Hebrew_CI_AS`.
- Frontend: Angular with Angular SSR. RxJS for list state.
- Tests: xUnit, Testcontainers (SQL Server) for integration tests.
- Hosting later: AWS (decided in T-71).

## Project structure
Same structure as the owner's earlier project `tamarmargi/RequestsSystem` (see work-plan, section "מבנה הפרויקט"):
- `backend/src/Store.Api` — Controllers (public + `Admin/`), ErrorHandling, Http, Startup, BackgroundJobs.
- `backend/src/Store.BL` — Caching, Domain, Dtos/<area>, Exceptions, Mapping, Results, Services/<area>, Validation, DependencyInjection.cs (`AddBl()`).
- `backend/src/Store.DAL` — AppDbContext, Configurations, Entities, Migrations, Repositories (+ Filter classes), External (interfaces + implementations of external services, D19), Seeding, DependencyInjection.cs (`AddDal()`).
- `backend/tests/Store.Tests` — Api, Caching, Domain, Integration, Seeding, Validation.
- `frontend/src/app` — core, shared, models, services, features/<area> (each component in its own folder, one `*-list.state.ts` per list).

## Rules
- Api depends only on BL; BL depends on DAL through repository interfaces. Controllers are thin and map `Results` to HTTP codes.
- Separate Query and Command services. Expected outcomes (NotFound, Conflict, InvalidTransition) are closed `Results` records; only invalid input throws `ValidationException`.
- Filtering, sorting and paging always run in the database: `IQueryable` → `AsNoTracking` → projection to DTO → `Skip/Take` → `ToListAsync(ct)`. Never `ToList` before filtering.
- Return DTOs, never entities. Pass `CancellationToken` through every I/O call. async all the way; no `.Result` or `.Wait()`.
- Optimistic concurrency with `rowversion`; a stale update returns 409 with the current state. Bulk operations: up to 100 items, partial success.
- Prices, discounts and delivery fees are always computed on the server. Only the Nedarim Plus callback marks an order as paid; the callback is idempotent.
- Categories have dynamic attributes (Attributes, AttributeOptions, CategoryAttributes, ProductAttributeValues); never add per-category columns to Products.
- Delivery fee is a fixed price per product (`Products.DeliveryFee`), summed in the cart; no delivery zones. Up to 12 installments on every order. Sales are permanent (no end dates).
- No WhatsApp or SMS anywhere. Customer email = order confirmation, password reset, and the email-change confirmation and notice (D44) only.
- Database portability (keep a future move to PostgreSQL cheap):
  1. Store dates in UTC (`DateTime.UtcNow`); convert to Israel time only for display.
  2. Raw SQL only inside DAL repositories.
  3. Concurrency configured only in `Configurations`, no `[Timestamp]` on entities.
  4. Text search lives in one repository method (`ProductRepository.SearchAsync`).
  5. Do not rely on case-insensitive comparison; store `NormalizedEmail`, `NormalizedSku`.
  6. No SQL Server-only features (stored procedures, `MERGE`, `HierarchyId`, triggers).
- No over-engineering: no microservices, RabbitMQ, Redis, BFF or load balancer now. `IMemoryCache` behind interfaces.
- Logs never contain phone numbers, emails, addresses or payment data.

## Workflow
- Work task by task from `docs/work-plan.html`; mention the task id (e.g. T-01) when you start and finish one.
- A Stop hook (`.claude/hooks/after-turn.js`) runs at the end of each turn with changes: it asks for the `hebrew-comments` skill (Hebrew `/// <summary>` on changed C# functions, `/** */` on TS) and then the `commit-push` skill.
- For a code review, use the `code-reviewer` subagent.
