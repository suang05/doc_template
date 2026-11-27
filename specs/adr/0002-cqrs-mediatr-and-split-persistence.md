# ADR-0002: CQRS with MediatR Pipeline Behaviors and Split Read/Write Persistence

## Status
Accepted

## Context
Using custom `IUseCase<TRequest, TResponse>` interfaces without a unified mediator forced API Controllers to inject up to 7 individual UseCase interfaces per constructor, required manual DI decorator wiring for every new feature, and caused friction with LLM pre-training priors. Additionally, reusing aggregate write repositories for read-only list and detail queries caused EF Core to hydrate large JSONB columns (`SchemaJson`, `MappingsJson`) and enable unnecessary change tracking on read hot paths.

## Decision
1. **MediatR CQRS Dispatch (`ISender`, `IRequest<T>`, `IRequestHandler<,>`):**
   - API Controllers inject `ISender` only (1 constructor dependency) and dispatch immutable Command or Query records.
   - Every Handler has a single responsibility (`1 Handler = 1 Business Action`), injects at most 5 dependencies, and must **never** inject `ISender` to call other Handlers.
2. **Ordered MediatR Pipeline Behaviors (`IPipelineBehavior<TRequest, TResponse>`):**
   - Cross-cutting concerns execute in a strict outer-to-inner pipeline order:
     `1. LoggingBehavior` $\rightarrow$ `2. TenantGuardBehavior` $\rightarrow$ `3. ValidationBehavior` (FluentValidation) $\rightarrow$ `4. IdempotencyBehavior` (for `IIdempotentCommand`).
3. **Split Persistence (Write Repositories vs. ReadModel Projections):**
   - **Write Path (Commands):** Consume narrow Aggregate Root repositories (`I{Aggregate}Repository` defined in `SmkDoc.Domain/{Module}/`) that load tracked Aggregate Roots to enforce domain invariants and commit via `IUnitOfWork.CommitAsync(ct)`. Generic `IRepository<T>` and `Update(entity)` methods are prohibited.
   - **Read Path (Queries):** Consume dedicated read models (`I{Feature}ReadModel` defined in `SmkDoc.Application/Features/{Module}/Abstractions/`) implemented in `SmkDoc.Infrastructure` using `.AsNoTracking()` and `.Select(...)` projections (or Dapper) directly to immutable `*Dto` records.

## Consequences
- **Positive:** Eliminates controller constructor bloat; standardizes cross-cutting validation and idempotency; reduces memory allocation and query latency on read endpoints by avoiding aggregate hydration.
- **Negative / Trade-offs:** Requires maintaining separate interface contracts for write repositories (`Domain`) and read models (`Application`).

## Enforcement
- `NetArchTest` rules verifying Controllers inject only `ISender`, Handlers have $\le 5$ dependencies and never inject `ISender`, and Query Handlers never inject `I{Aggregate}Repository`.
