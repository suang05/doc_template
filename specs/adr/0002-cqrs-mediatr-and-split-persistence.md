# ADR-0002: CQRS with MediatR Pipeline Behaviors and Split Read/Write Persistence

## Status
Accepted (Amended)

## Context
Custom `IUseCase<TRequest, TResponse>` interfaces forced Controllers to inject up to 7 individual dependencies, required manual DI decorator wiring per slice, and worked against LLM pre-training priors. Reusing aggregate write repositories for read endpoints hydrated heavy JSONB columns and enabled unnecessary EF Core change tracking.

## Decision
1. **MediatR CQRS Dispatch (`ISender`, `IRequest<T>`, `IRequestHandler<,>`):**
   - API Controllers inject `ISender` only (1 constructor dependency) and dispatch immutable Command/Query records carrying primitive `Guid` identifiers at the API boundary (Handlers convert to Strongly-Typed IDs in Step 1).
   - Every Handler has 1 business responsibility, injects `<= 5` dependencies, and never injects `ISender`.
2. **Ordered MediatR Pipeline Behaviors (Outer -> Inner):**
   - `1. LoggingBehavior` -> `2. TenantGuardBehavior` -> `3. ValidationBehavior` (sequential `foreach` over I/O-free FluentValidation validators) -> `4. IdempotencyBehavior` (for `IIdempotentCommand`).
3. **Split Persistence (Write Repositories vs. ReadModel Projections):**
   - **Write Path (Commands):** Narrow Aggregate Root repositories (`I{Aggregate}Repository` in `SmkDoc.Domain/{Module}/`) returning tracked aggregates, committed via `IUnitOfWork.CommitAsync(ct)`. Generic `IRepository<T>` and `Update(entity)` are banned.
   - **Read Path (Queries):** Dedicated read models (`I{Module}ReadModel` in `SmkDoc.Application/Features/{Module}/Abstractions/`) implemented in Infrastructure with `.AsNoTracking().Select(...)` (or Dapper) projecting directly to immutable `*Dto` records.

## Consequences
- **Positive:** Thin 3-line Controllers; zero `Api -> Domain` coupling; uniform cross-cutting behaviors; fast low-allocation reads.
- **Negative / Trade-offs:** Separate contracts maintained for write repositories (`Domain`) and read models (`Application`).

## Enforcement
- `ArchitectureFirewallTests` asserting Controllers inject only `ISender`, Handlers are `sealed` with `<= 5` deps and no `ISender`, Query Handlers never inject `I*Repository`, and `Api` never references `Domain`.
