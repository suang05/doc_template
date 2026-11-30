# ADR-0002: CQRS with MediatR (v12 Apache-2.0) Pipeline Behaviors & Split Persistence

## Status
Accepted (Amended)

## Context
Custom `IUseCase<TRequest, TResponse>` interfaces forced Controllers to inject up to 7 individual dependencies, required manual DI decorator wiring per slice, and worked against LLM pre-training priors. Reusing aggregate write repositories for read endpoints hydrated heavy JSONB columns and enabled unnecessary EF Core change tracking. Additionally, `MediatR v13+` moved to a commercial license, requiring strict open-source version governance.

## Decision
1. **MediatR CQRS Dispatch Pinned to `12.4.1` (Apache-2.0):**
   - Pin `MediatR` strictly to **`12.4.1` (Apache-2.0)** in `Directory.Packages.props` (`MediatR >= 13.0` commercial builds are banned; if a future major upgrade is needed, migrate to an MIT/Apache mediator).
   - API Controllers inject `ISender` only (`1` constructor dependency), bind HTTP inputs strictly into `*Request` contracts (`SmkDoc.Api/Contracts/`), and dispatch immutable Command/Query records carrying primitive `Guid` identifiers.
   - Every Handler has 1 business responsibility, injects `<= 5` dependencies, and never injects `ISender`.
2. **Ordered MediatR Pipeline Behaviors (Outer -> Inner):**
   - `1. LoggingBehavior` -> `2. TenantGuardBehavior` -> `3. ValidationBehavior` (sequential `foreach` over I/O-free FluentValidation validators) -> `4. IdempotencyBehavior` (for `IIdempotentCommand`).
3. **Split Persistence (Write Repositories vs. ReadModel Projections):**
   - **Write Path (Commands):** Narrow Aggregate Root repositories (`I{Aggregate}Repository` in `SmkDoc.Domain/{Module}/`) returning tracked `AggregateRoot<TId>` instances, committed via `IUnitOfWork.CommitAsync(ct)`. Generic `IRepository<T>` and `Update(entity)` are banned.
   - **Read Path (Queries):** Dedicated read models (`I{Module}ReadModel` in `SmkDoc.Application/Features/{Module}/Abstractions/`) implemented in Infrastructure with `.AsNoTracking().Select(...)` (or Dapper) projecting directly to immutable `*Dto` records.

## Consequences
- **Positive:** Thin 3-line Controllers; zero `Api -> Domain` coupling; Apache-2.0 license safety; uniform cross-cutting behaviors; fast low-allocation reads.
- **Negative / Trade-offs:** Separate contracts maintained for `*Request` (`Api`), Write Repositories (`Domain`), and ReadModels (`Application`).

## Enforcement
- `ArchitectureFirewallTests` asserting Controllers inject only `ISender`, never bind Application Commands/Queries directly, Handlers are `sealed` with `<= 5` deps and no `ISender`, Query Handlers never inject `I*Repository`, and `Api` never references `Domain`.
