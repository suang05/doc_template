# [MECH-003]: database_persistence_and_schema_mechanics.md — Database Persistence, Schema Governance & Concurrency Mechanics SSoT

<context>
Category: 03_specialized_mechanics
Domain: PostgreSQL Physical Schema, EF Core Persistence & Concurrency Mechanics
SoleResponsibilities:
  - PostgreSQL physical table configurations (`IEntityTypeConfiguration<T>`) in strict snake_case with explicit constraint names (`pk_`, `fk_`, `uq_`, `ix_`)
  - Multi-tenant data isolation via EF Core Global Query Filters (`IMustHaveProject`), matching child filters, `TenantWriteEnforcementInterceptor`, and PostgreSQL Row-Level Security (RLS)
  - Two-Phase Explicit Optimistic Concurrency on `IConcurrencyAware.Version` (`version bigint` mapped with `.IsConcurrencyToken()`)
  - Foreign key cascade isolation (restrict cross-aggregate, cascade owned children only)
  - Zero-downtime expand/contract schema migration protocols
Target: `backend-v2/` (`SmkDoc.Infrastructure/Persistence/`, `Configurations/`, `Migrations/`, `AppDbContext.cs`)
Signal: [ARCH_EVOLUTION_DATABASE]
</context>

---

## 1. Level 1: Affirmative Database & Schema Invariants Matrix

### 1.1 Architectural Wiring & Data Persistence Flow
| Direction | Upstream Origin | Current Layer Role (PostgreSQL Persistence Core) | Downstream Destination |
|---|---|---|---|
| **Entity Mutation** | Application UseCase (`IUnitOfWork.CommitAsync`) | Translates Domain POCO + Outbox messages to Relational Rows via EF Core | PostgreSQL Database Engine |
| **Tenant Boundary** | `ICurrentProjectContext` (`TryGetProjectId`) | Applies Automatic Row-Level Query Filter (`IMustHaveProject`), Write Interceptor & PostgreSQL RLS (`SET LOCAL app.current_project_id`) | EF Core & PostgreSQL RLS Engine |
| **Concurrency Safeguard**| Two-Phase Explicit Concurrency (`If-Match: "v{version}"`) | Verifies `entity.Version == command.ExpectedVersion` in UseCase Step 2 and `WHERE version = @p_original_version` at commit | `TransactionalUnitOfWork` (`DbUpdateConcurrencyException` → `412`) |
| **Identity Assignment**| Domain Factory (`Guid.CreateVersion7()`) | Persists pre-allocated sequential UUID (`ValueGeneratedNever`) | Primary Key Column (`uuid`) |
| **Unstructured Data** | Complex JSON Payloads / Schemas | Serializes directly to binary JSON (`jsonb`) | Column Storage (`jsonb`) |
| **Audit Tracking** | Ambient Injected Time (`TimeProvider`) | Tracks creation and modification timestamps in UTC | Audit Columns (`created_at`, `updated_at`) |

### 1.2 Affirmative Database Schema & Storage Invariants
| Database Architectural Concern | Affirmative Database Invariant (Positive SSoT Law) | Boundary Vector |
|---|---|---|
| **Physical Table, Column & Constraint Naming**| Physical PostgreSQL database objects use plural `snake_case` tables (`templates`, `template_versions`), singular `snake_case` columns (`project_id`, `created_at`), and explicit constraint prefixes (`pk_`, `fk_`, `uq_`, `ix_`). PascalCase in SQL DDL is prohibited. | Schema Naming |
| **Primary Key Generation** | Primary keys use sequential UUIDv7 instantiated in C# (`Guid.CreateVersion7()`) with `builder.Property(e => e.Id).ValueGeneratedNever()`. In-database identity/sequence generation is prohibited. | Identity Generation |
| **Temporal Storage Invariant** | All date/time columns use `timestamptz` (Timestamp with time zone) in UTC. Local timestamp types (`timestamp without time zone`) and client-supplied dates are prohibited. | Temporal Storage |
| **Multi-Tenant Row Isolation**| All tenant-scoped entities implement `IMustHaveProject` with automated Global Query Filter (`IsTenantResolved && e.ProjectId == CurrentTenantId`), write-side `TenantWriteEnforcementInterceptor`, and PostgreSQL Row-Level Security (RLS). Unfiltered tenant data queries are prohibited. | Multi-Tenancy |
| **Child Filter Alignment** | All child entities in an aggregate declare matching Global Query Filters through navigation properties (`v.Template != null && IsTenantResolved && v.Template.ProjectId == CurrentTenantId`) to eliminate EF Core warning 10622. | Query Filter Integrity |
| **Composite Unique Indexes** | Unique constraints on tenant-scoped entities combine `(project_id, slug)` or `(project_id, identifier)`. Global unique indexes on tenant entities are prohibited. | Index Strategy |
| **Cascade Boundary Rules** | `DeleteBehavior.Cascade` is strictly restricted to owned child entities within the same aggregate root (`Template` -> `TemplateVersion`). Cross-aggregate foreign keys enforce `DeleteBehavior.Restrict`. | Referential Integrity |
| **Runtime Query Footprint Isolation** | Production document generation queries (`TemplateRepository.FindBySlugWithPublishedVersionAsync`) fetch strictly the template and its published version, excluding historical version collections (`.Include(t => t.Versions)`). Eager loading historical versions in hot paths is prohibited. | Query Footprint & Throughput |
| **Optimistic Concurrency Engine**| Mutable entities implement `IConcurrencyAware` (`long Version`, incremented by `SetUpdated(now)`). Concurrency is mapped in EF Core via `builder.Property(e => e.Version).HasColumnName("version").IsConcurrencyToken()`, serialized on the wire as strong `ETag: "v{version}"`, and translated on `DbUpdateConcurrencyException` to `412 PreconditionFailedException`. Timestamp-based concurrency tokens and ambient `IConcurrencyContext` are prohibited. | Concurrency Control |
| **Unstructured Document Storage**| Dynamic schemas, layout trees, and JSON bindings utilize PostgreSQL `jsonb` with optional GIN indexes for queried keys. Relational decomposition of volatile schema trees is prohibited. | Document Storage |
| **Zero-Downtime Migration Policy**| Database migrations follow the Expand and Contract pattern: adding nullable columns first, backfilling, and dropping columns in a subsequent deployment. Breaking single-phase column drops are prohibited. | Migration Lifecycle |

### 1.3 PostgreSQL Column Mapping & Data Type Taxonomy
| Domain / C# Type | PostgreSQL Physical Type | EF Core Mapping Snippet | Primary Architectural Rationale |
|---|---|---|---|
| Strongly-Typed ID (`ProjectId`) | `uuid` | `.HasConversion(DomainValueConverters.ProjectIdConverter)` | 16-byte binary UUIDv7; sequential, time-sortable, zero lock contention |
| Monomorphic String (`Slug`) | `varchar(100)` | `.HasMaxLength(100).IsRequired()` | Bounded length string for indexed query parameters |
| Dynamic Content (`DataSchema`)| `jsonb` | `.HasColumnType("jsonb")` | Binary structured JSON allowing native PostgreSQL path querying |
| Concurrency Token (`Version`) | `bigint` | `.Property(e => e.Version).HasColumnName("version").IsConcurrencyToken()` | Monotonically increasing 64-bit integer (`1, 2, 3...`); immune to sub-millisecond clock collisions; maps directly to strong `ETag: "v{version}"` |
| Audit Timestamp (`CreatedAt`, `UpdatedAt`) | `timestamptz` | `.HasDefaultValueSql("NOW()")` | Absolute UTC timestamp with microsecond precision |
| Lifecycle Flag (`IsActive`) | `boolean` | `.HasDefaultValue(true)` | Soft-deactivation flag for non-destructive entity retirement |

---

## 2. Level 2: Core Data Architecture & Cognitive Rationale

### 2.1 Engineering Rationale & Architectural Decisions
* **Why Application UUIDv7 over Database Sequences:** Sequential UUIDv7 generated in C# provides chronological time-ordering and index locality in B-Trees (eliminating page splits), allows ID allocation before persistence (pure domain event emission), and eliminates database roundtrips required by database sequence triggers.
* **Why Monotonic `Version` (`bigint`) over Timestamp Concurrency Tokens:** Timestamp-based concurrency tokens (`UpdatedAt.ToUnixTimeMilliseconds()`) suffer from sub-millisecond clock collisions on modern multi-core CPUs and precision truncation across serialization boundaries. A monotonically incremented `long Version` on `BaseEntity<TId>` (incremented inside `SetUpdated(now)`) is 100% deterministic, human-debuggable (`ETag: "v1"` → `"v2"`), zero-ORM in Domain, and enforced both at UseCase Step 2 (`entity.Version != command.ExpectedVersion`) and in SQL (`WHERE id = @p0 AND version = @p1`).
* **Why `snake_case` in SQL vs `camelCase` on the Wire:** PostgreSQL folds unquoted identifiers to lowercase; `snake_case` provides natural readability in raw SQL queries, pgAdmin, and monitoring scripts, while ASP.NET Core EF Core conventions handle the mapping transparently.
* **Why `DeleteBehavior.Cascade` is Prohibited Across Aggregates:** Accidental deletion of a `User` or `Project` must never automatically wipe business documents, templates, or audit logs via hidden database cascades. Cross-aggregate links must enforce `DeleteBehavior.Restrict` or `SetNull`.
* **Why Matching Child Filters are Mandatory:** When an aggregate root has an EF Core Global Query Filter, querying child entities directly (or via navigation properties) without an equivalent filter bypasses tenant security or triggers EF Core warning 10622 (Required navigation filter mismatch).

### 2.2 Proactive Database Schema Firewalls
```yaml
TableNamingFirewall:
  Invariant: "All database tables must be plural snake_case; columns must be singular snake_case."
  ActionOnViolation: "Ensure DbContext uses UsePostgreSqlConventions(...) (UseSnakeCaseNamingConvention) and explicit builder.ToTable('plural_snake_case')."

PrimaryKeyGenerationFirewall:
  Invariant: "Entities must use C# UUIDv7 with ValueGeneratedNever()."
  ActionOnViolation: "Add builder.Property(e => e.Id).ValueGeneratedNever() in EntityTypeConfiguration."

CascadeBoundaryFirewall:
  Invariant: "Cross-aggregate foreign keys must use DeleteBehavior.Restrict."
  ActionOnViolation: "Change OnDelete(DeleteBehavior.Cascade) to OnDelete(DeleteBehavior.Restrict)."

MultiTenantIndexFirewall:
  Invariant: "Unique indexes on tenant entities must include ProjectId."
  ActionOnViolation: "Change HasIndex(e => e.Slug) to HasIndex(e => new { e.ProjectId, e.Slug })."

ConcurrencyTokenFirewall:
  Invariant: "Mutable entities must implement IConcurrencyAware with Version mapped as concurrency token."
  ActionOnViolation: "Implement IConcurrencyAware and configure builder.Property(e => e.Version).HasColumnName(\"version\").IsConcurrencyToken() (with UseSnakeCaseNamingConvention)."

MigrationExpandContractFirewall:
  Invariant: "Never drop or rename a column in a single migration pass while old code is running."
  ActionOnViolation: "Add new column as nullable; backfill data; drop old column in subsequent deployment."
```

### 2.3 Multi-Tenant Isolation & Filter Inheritance Taxonomy
Every entity in the database belongs to one of three multi-tenant tiers:

| Tenancy Tier | Identifying Contract | EF Core Global Query Filter | Referential Rule |
|---|---|---|---|
| **Tier 1: Tenant-Root Aggregate** | Implements `IMustHaveProject` | `IsTenantResolved && e.ProjectId == CurrentTenantId` | Foreign key to `projects` table (`DeleteBehavior.Cascade` allowed only from Project) |
| **Tier 2: Child Member of Tenant Aggregate** | Navigates to Parent Aggregate | `v.Parent != null && IsTenantResolved && v.Parent.ProjectId == CurrentTenantId` | Foreign key to Parent (`DeleteBehavior.Cascade`); matches Parent tenant filter |
| **Tier 3: Platform Governance Entity** | Does NOT implement `IMustHaveProject` | Unfiltered (Access governed strictly by `RequireSuperAdmin`) | Global entities (`projects`, `users`, `companies`, `platform_api_keys`) |

### 2.4 Zero-Downtime Migration & Evolution Protocol
1. **Migration Naming Standard**: Name migrations using PascalCase with descriptive intent prefixed by domain: `AddTemplateCategoryIndex`, `IntroduceDocumentAsyncRenderQueue`, `MigrateDataConnectionCredentialsToJsonb`.
2. **EF Core CLI Command**:
   ```bash
   dotnet ef migrations add <MigrationName> \
       --project backend-v2/src/SmkDoc.Infrastructure \
       --startup-project backend-v2/src/SmkDoc.Api \
       --output-dir Persistence/Migrations
   ```
3. **Expand-and-Contract Migration Phases**:
   * **Phase 1 (Expand)**: Add new column as nullable in EF Core; deploy backend.
   * **Phase 2 (Dual-Write)**: Application writes to both old and new columns; run background backfill script.
   * **Phase 3 (Contract)**: Update code to read exclusively from new column; make column non-nullable.
   * **Phase 4 (Purge)**: Safe drop of obsolete column in a dedicated migration.

---

## 3. Level 3: Canonical Persistence Archetypes (Surgical AST Recipes)

### 3.1 Primary Aggregate Configuration Blueprint (`IEntityTypeConfiguration<{Aggregate}>`)
>> MANDATORY CANONICAL BLUEPRINT [RULE-DB-001]:
* Canonical Configuration: `SmkDoc.Infrastructure.Persistence.Configurations.Authoring.TemplateConfiguration`
* Configures table name as plural `snake_case` with explicit constraint names (`pk_`, `uq_`, `fk_`).
* Configures sequential UUIDv7 with `builder.Property(e => e.Id).ValueGeneratedNever()`.
* Enforces composite unique index `(ProjectId, Slug)` and optimistic concurrency token on `Version` (`version bigint`).

```csharp
public sealed class {Aggregate}Configuration : IEntityTypeConfiguration<{Aggregate}>
{
    public void Configure(EntityTypeBuilder<{Aggregate}> builder)
    {
        builder.ToTable("{aggregate_plural_snake}");
        builder.HasKey(e => e.Id).HasName("pk_{aggregate_plural_snake}");
        builder.Property(e => e.Id).ValueGeneratedNever();

        // Tenant Partition Uniqueness Index
        builder.HasIndex(e => new { e.ProjectId, e.Slug }).IsUnique().HasDatabaseName("uq_{aggregate_plural_snake}_project_id_slug");

        // Two-Phase Concurrency Token (mapped to version bigint)
        builder.Property(e => e.Version).HasColumnName("version").IsConcurrencyToken();

        // Cross-Aggregate Cascade Prohibited (Cascade from parent project only)
        builder.HasOne<Project>().WithMany().HasForeignKey(e => e.ProjectId).OnDelete(DeleteBehavior.Cascade);
    }
}
```

### 3.2 Child Member Configuration Blueprint (`IEntityTypeConfiguration<{ChildEntity}>`)
>> MANDATORY CANONICAL BLUEPRINT [RULE-DB-002]:
* Canonical Configuration: `SmkDoc.Infrastructure.Persistence.Configurations.Authoring.TemplateVersionConfiguration`
* Invariant 1: Restricts `DeleteBehavior.Cascade` strictly to owned child entities within the same aggregate root (`Template` -> `TemplateVersion`). Cross-aggregate cascades are strictly prohibited.
* Invariant 2: Maps dynamic unstructured content (`DataSchema`, `MappingsSnapshot`) to PostgreSQL `jsonb`.

### 3.3 Multi-Tenant Global Query Filter & Concurrency Registration in `AppDbContext`
>> MANDATORY CANONICAL BLUEPRINT [RULE-DB-003]:
* Canonical Context: `SmkDoc.Infrastructure.Persistence.AppDbContext`
* Invariant 1: Automatically registers fail-closed query filter (`IsTenantResolved && e.ProjectId == CurrentTenantId`) on all `IMustHaveProject` entities.
* Invariant 2: Automatically configures `.IsConcurrencyToken()` on `IConcurrencyAware.Version`.
* Invariant 3: Registers matching child query filters (via parent navigation) to eliminate EF Core warning 10622.

### 3.4 Write-Side Tenant Enforcement Interceptor & PostgreSQL RLS Blueprint
>> MANDATORY CANONICAL BLUEPRINT [RULE-DB-004]:
* Canonical Interceptor: `SmkDoc.Infrastructure.Persistence.Interceptors.TenantWriteEnforcementInterceptor`
* Intercepts `SavingChangesAsync` before relational SQL execution (Layer 3 & 4 of 5-Layer Isolation).
* Invariant 1: Verifies that every `Added`, `Modified`, or `Deleted` `IMustHaveProject` entity matches `projectContext.GetRequiredProjectId()`.
* Invariant 2: Prohibits `ProjectId` modification on existing rows (throws `BusinessRuleViolationException` `TENANT_REASSIGNMENT_PROHIBITED`).
* Invariant 3: Sets `SET LOCAL app.current_project_id` on the PostgreSQL transaction for Layer 4 Row-Level Security (RLS).

---

## 4. Level 4: Anti-Patterns & Unified Micro-Diffs

### [TRAP-DB-001]: Global Unique Index on Multi-Tenant Entity (Missing ProjectId)
```diff
- builder.HasIndex(e => e.Slug).IsUnique();
+ builder.HasIndex(e => new { e.ProjectId, e.Slug }).IsUnique().HasDatabaseName("uq_templates_project_id_slug");
```
*Rationale: A global unique index on slug prevents different tenants from using the same slug (e.g. 'invoice'), violating multi-tenant isolation.*

### [TRAP-DB-002]: In-Database ID Generation via Sequence/Identity
```diff
- builder.Property(e => e.Id).ValueGeneratedOnAdd();
+ builder.Property(e => e.Id).ValueGeneratedNever(); // Pre-allocated UUIDv7 in C#
```
*Rationale: ValueGeneratedOnAdd requires database roundtrips to obtain generated keys, prevents assigning IDs in Domain Factories, and complicates domain event harvesting.*

### [TRAP-DB-003]: Accidental Cascading Delete Across Aggregate Boundaries
```diff
- builder.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Cascade);
+ builder.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Restrict);
```
*Rationale: Cascading deletes across aggregate roots cause catastrophic data loss when a shared entity (e.g. User or Project) is deactivated or deleted.*

### [TRAP-DB-004]: Incomplete Global Query Filter on Child Entities (EF Core Warning 10622)
```diff
- // No query filter configured for {Aggregate}Version
+ modelBuilder.Entity<{Aggregate}Version>().HasQueryFilter(v => v.{Aggregate} != null && IsTenantResolved && v.{Aggregate}.ProjectId == CurrentTenantId);
```
*Rationale: Missing matching query filters on child entities bypasses tenant isolation during direct child queries and causes EF Core 10622 navigation filter mismatch warnings.*

### [TRAP-DB-005]: Timestamp-Based or Unmapped Concurrency Token Allowing Lost Updates
```diff
- builder.Property(e => e.UpdatedAt).IsConcurrencyToken();
+ builder.Property(e => e.Version).HasColumnName("version").IsConcurrencyToken();
```
*Rationale: Timestamp-based concurrency tokens (`UpdatedAt`) suffer from sub-millisecond clock collisions and precision loss across serialization boundaries. Mapping `IConcurrencyAware.Version` (`version bigint`, incremented in `SetUpdated(now)`) with `.IsConcurrencyToken()` enables Two-Phase Explicit Concurrency (`ETag: "v{version}"`), guaranteeing that concurrent updates fail deterministically with `DbUpdateConcurrencyException` → `412 PreconditionFailedException`.*

### [TRAP-DB-006]: Destructive Single-Step Column Drop Breaking Active Application Pods
```diff
- migrationBuilder.DropColumn(name: "old_column", table: "templates");
+ // Phase 1: Deploy nullable new_column; Dual-write in code.
+ // Phase 2: Backfill data.
+ // Phase 3: Drop old_column in a subsequent migration after all pods are running Phase 2 code.
```
*Rationale: Dropping a column immediately in a rolling Kubernetes deployment crashes older pods that still expect the column to exist.*
