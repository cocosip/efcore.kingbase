# Sharp.Kingbase.EntityFrameworkCore

Entity Framework Core 8 provider for KingbaseES V9 through the managed `KingbaseConnector`
ADO.NET driver's public API. All four concrete compatibility modes are delivered together in
this one package:

- `PostgreSql`
- `Oracle`
- `MySql`
- `SqlServer`

`Auto` is not an EF option identity. The mode selects SQL, type profiles, literals, DDL,
pagination and functions explicitly; one mode is never used as a fallback for another.

```csharp
using Kingbase.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

var options = new DbContextOptionsBuilder<AppDbContext>()
    .UseKingbase(connectionString, KingbaseCompatibilityMode.PostgreSql)
    .EnableKingbaseSchemaManagement("app")
    .Options;
```

For a caller-supplied connection use the `UseKingbase(DbConnection, KingbaseCompatibilityMode)`
overload. The supplied `KingbaseConnection` must already carry the matching explicit
compatibility mode; the provider never rewrites it. Provider-created connection strings may
omit the mode or use `Auto`, which is normalized to the selected explicit mode before use.

## Schema safety

The provider never creates or drops databases, schemas or users, and `EnsureDeleted` throws
`NotSupportedException`. Schema-changing APIs require `EnableKingbaseSchemaManagement(schema)`
and fail before DDL when the session current schema differs from that scope. Model objects
explicitly mapped to another schema are rejected, and the provider never creates the opted-in
schema. `migrationBuilder.Sql(...)` / `SqlOperation` is an explicit raw escape hatch that is
emitted verbatim and is not parsed for schema scope.

## Supported surface in this package

- Options, mode/connection validation, provider services and mode-aware model/service cache keys.
- Mode-aware identifier quoting (`"..."`, backticks, brackets), literals, typed parameters and
  explicit profiles for booleans/integers, exact decimals, floating values, text, binary, Guid
  and temporal CLR types. Oracle mode uses its own `NUMBER`, `VARCHAR2`/`CLOB`, `BLOB` and
  `CHAR(36)` Guid profile.
- Relational CRUD/query pipeline: generated-value readback and affected-row concurrency checks
  use `RETURNING` in all four compatibility modes (tracked entity updates/deletes emit
  `RETURNING 1`; non-tracked migration data operations stay plain so idempotent DO blocks
  execute), explicit concurrency tokens including nullable values, local transactions and
  savepoints, and set-based `ExecuteUpdate`/`ExecuteDelete` through EF's standard services.
- `EnsureCreated`/`CreateTables`/`GenerateCreateScript`, schema-guarded DDL generation, a
  migrations history repository and a bounded migrations SQL generator. EF Core 8 has no
  database migration lock; concurrent migration execution is unsupported and requires external
  serialization.
- Provider configuration code generation, design-time services and catalog-based reverse
  engineering for tables, columns, keys, unique constraints, ordinary indexes, identity/serial,
  defaults and computed columns.

## EF Core 8 scope

This package targets the EF Core 8 P0 baseline plus the 13 branch-applicable promoted P1/P2
features across all four compatibility modes: TPT/TPC/entity splitting, keyless mappings,
opt-in batching, allowlisted retry, single-resource ambient transactions, migration bundles,
sequences/HiLo, compiled models and lazy proxies, advanced reverse engineering, native types,
stored-procedure write mappings, COPY/LOB streaming and `HasDbFunction`. EF Core 8 uses the
single-filter query-filter API (named query filters are EF 10-only) and expression-tree
`ExecuteUpdate`/`ExecuteDelete` setters; it has no database migration lock, no seeding
callbacks and no `EF.Parameter` API, so `QRY-08` and `MIG-03` are N/A on EF8 because those
EF9/10 APIs are absent. NativeAOT/trimming and precompiled queries (`QRY-09`) are
experimental in EF Core and explicitly not supported on all branches; no provider
precompiled-query hooks or AOT sample are shipped. EF 8.0.0 migration-bundle generation requires a separate
startup project because the CLI design-time host locks the target assembly.
The provider's schema guard, deterministic create script, typed parameters/literals,
four-mode SQL generation and design-time services follow the same contracts as the other
version lines, with branch-local evidence recorded in the repository progress ledger.

Dependency security: the package declares `Microsoft.Extensions.Caching.Memory` `8.0.1` or later
so consumers do not resolve the vulnerable `8.0.0` transitive version through EF Core 8.0.0.

EF Core 8 collection `Contains` over non-empty, duplicate, NULL-containing and local collections
expands to scalar parameters/literals without native array mappings. EF Core 8 itself does not
translate empty inline collections (`Array.Empty<T>().Contains(...)`); the provider leaves EF's
standard translation error intact instead of emitting native array SQL.

### Supported query function overloads

The advertised translation list is intentionally bounded; anything outside it (including
unlisted rounding overloads and culture-sensitive comparisons) must fall through to EF's
translation error rather than client-side evaluation:

- Strings (`PostgreSql`, `MySql`, `SqlServer`): `Length`, `Contains(string)`, `StartsWith(string)`,
  `EndsWith(string)`, `ToUpper()`, `ToLower()`, `Trim()`, `TrimStart()`, `TrimEnd()`,
  `Substring(int)` / `Substring(int, int)`, `Replace(string, string)`, `IndexOf(string)`,
  `string.IsNullOrEmpty(string)`, and EF's `EF.Functions.Like` baseline. In `SqlServer` mode
  length uses `CHAR_LENGTH` and string equality/inequality adds a `CHAR_LENGTH` guard so
  trailing spaces remain significant as in .NET.
- Strings (`Oracle`): `Length`, `Contains(string)`, `StartsWith(string)`, `EndsWith(string)`,
  `ToUpper()`, `ToLower()`, `IndexOf(string)`, `string.IsNullOrEmpty(string)`, and
  `EF.Functions.Like` only. KingbaseES Oracle compatibility mode represents empty strings as
  NULL, so `Trim`/`TrimStart`/`TrimEnd`/`Substring`/`Replace` are intentionally untranslated
  and fail with EF's standard translation error in SQL predicates; this avoids silently
  returning NULL where .NET returns `""`.
- Math: `Math.Abs`, `Ceiling`, `Floor`, `Truncate`, `Pow`, `Sqrt`, and single-argument
  `Math.Round(decimal)` / `decimal.Round(decimal)` with .NET midpoint-to-even handling. Other
  `Round` overloads (floating-point or scale/midpoint overloads) are not advertised.
- Temporal components (`Year`, `Month`, `Day`, `Hour`, `Minute`, `Second`) for mapped
  `DateTime`/`DateTimeOffset`/`DateOnly`/`TimeOnly`, and `AddYears`/`AddMonths` for
  `DateTime`/`DateTimeOffset`/`DateOnly`, `AddDays` for `DateTime`/`DateTimeOffset`/`DateOnly`,
  `AddHours`/`AddMinutes` for `DateTime`/`DateTimeOffset`/`TimeOnly`, and `AddSeconds` for
  `DateTime`/`DateTimeOffset`.

Mode-specific SQL shapes are generated for these translations, but live semantic acceptance
remains gated by the evidence ledger in the repository; SQL shape checks alone are not live
proof. Stored computed columns are supported in `PostgreSql`, `Oracle` and `MySql` modes;
the declared KingbaseES V9 `SqlServer` profile has no stored computed-column DDL, so models
configured with `HasComputedColumnSql` are rejected before any DDL in `SqlServer` mode.

Binary SQL literals use each mode's hex syntax (`decode(...,'hex')`, `hextoraw(...)`, `X'...'`,
or `0x...`). In P0, non-finite `float`/`double` SQL literals (defaults/seed data) are emitted
only in `PostgreSql` mode; Oracle/MySQL/SQLServer modes reject them until the declared live
profile proves support.

## Migrations and tooling

Install `Microsoft.EntityFrameworkCore.Design` in the application for `dotnet ef`. Design-time
services are discovered from this provider assembly. Scaffolding requires the scaffold
connection string to contain an explicit `Compatibility Mode=PostgreSql|Oracle|MySql|SqlServer`
and generated configuration calls `UseKingbase(connectionString, KingbaseCompatibilityMode.X)`.
Embedded migrations and `GenerateCreateScript` use the same schema guard and generator; add
`EnableKingbaseSchemaManagement(schema)` to the application context before applying DDL.

This package is the EF Core 8 line (`net8.0`, version `8.0.0`). EF Core 9 and 10 are separate
version branches and are not assets of this package. The repository's progress ledger distinguishes
implemented/offline-checked work from live, package and tooling acceptance.
