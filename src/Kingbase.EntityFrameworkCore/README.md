# Sharp.Kingbase.EntityFrameworkCore

Entity Framework Core 8 provider for KingbaseES V9 built on the public API of the managed
`KingbaseConnector` ADO.NET driver. This package targets `net8.0` and delivers all four explicit
compatibility modes together:

`PostgreSql`, `Oracle`, `MySql`, `SqlServer`

`Auto` is not an EF option identity. The selected mode explicitly chooses SQL, type profiles,
literals, DDL, pagination and functions; one mode is never used as a fallback for another.

## Install

```powershell
dotnet add package Sharp.Kingbase.EntityFrameworkCore
dotnet add package Microsoft.EntityFrameworkCore.Design   # for dotnet ef commands
```

The package accepts `Microsoft.EntityFrameworkCore` and `Microsoft.EntityFrameworkCore.Relational`
in `[8.0.0,9.0.0)`. It declares four dependencies: the provider dependencies plus
`Microsoft.Extensions.Caching.Memory` `8.0.1` or later so consumers do not resolve the vulnerable
`8.0.0` transitive version through EF Core 8.0.0. Design-time tooling is a separate consumer
dependency and is not required at runtime.

## Quick start

```csharp
using Kingbase.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

var options = new DbContextOptionsBuilder<AppDbContext>()
    .UseKingbase(connectionString, KingbaseCompatibilityMode.PostgreSql)
    .EnableKingbaseSchemaManagement("app")
    .Options;
```

- `UseKingbase(string, KingbaseCompatibilityMode)` parses the connection string with the public
  driver builder. Omitted or `Auto` mode is normalized to the selected explicit mode; a
  conflicting mode fails before any connection is created. Other driver settings are preserved.
- `UseKingbase(DbConnection, KingbaseCompatibilityMode)` accepts only a supplied
  `KingbaseConnection` whose connection string already carries the matching explicit mode. The
  provider never rewrites it and follows EF's connection ownership rules.
- `EnableKingbaseSchemaManagement(schema)` opts into provider-managed DDL in one pre-provisioned
  schema. It is required for `EnsureCreated`, `CreateTables`, `GenerateCreateScript` and
  migrations; model/script generation stays offline.
- `Database.IsKingbase()` returns true only for a context configured with this provider.

Schema safety: the provider never creates or drops databases, schemas or users, and
`EnsureDeleted` throws `NotSupportedException`. Before DDL, the session current schema and all
model objects must resolve to the opted-in schema; a mismatch fails before the first mutating
command. `migrationBuilder.Sql(...)` / `SqlOperation` is a verbatim raw-SQL escape hatch and is
not parsed or scope-checked.

## Supported surface

- Options, mode/connection validation, provider services and mode-aware model, service and
  compiled-query cache identity.
- Mode-aware identifier quoting (`"..."`, backticks, brackets), literals, typed parameters and
  explicit profiles for booleans/integers, exact decimals, floating values, text, binary, Guid
  and temporal CLR types. Oracle mode uses its own `NUMBER`, `VARCHAR2`/`CLOB`, `BLOB` and
  `CHAR(36)` Guid profile.
- Relational query/update pipeline: generated-value readback and affected-row concurrency checks
  use `RETURNING` in all four modes (tracked entity updates/deletes emit `RETURNING 1`;
  non-tracked migration data commands stay plain so idempotent `DO` blocks execute). Explicit
  concurrency tokens including nullable values, local transactions/savepoints and set-based
  `ExecuteUpdate`/`ExecuteDelete` (expression-tree setters on EF Core 8) are supported.
- `EnsureCreated`/`CreateTables`/`GenerateCreateScript`, deterministic schema-guarded DDL, a
  migrations history repository and bounded migration SQL generation. EF Core 8 has no
  migration database lock: concurrent migrations must be serialized externally. Unsupported
  migration operations fail during command generation.
- Provider configuration code generation, design-time services and catalog-based reverse
  engineering for tables, columns, keys, unique constraints, ordinary indexes, identity/serial,
  defaults and computed columns where the profile supports them.

### Promoted EF Core 8 features

All 13 branch-applicable promoted P1/P2 features are included in this package for all four modes,
with the mode limits below. EF Core 8 uses single-filter query translation and has no named
query-filter overloads (`QRY-08` N/A) or runtime seeding callbacks (`MIG-03` N/A). NativeAOT,
trimming and precompiled queries (`QRY-09`) are experimental in EF Core and explicitly not
supported.

- TPT/TPC inheritance, entity splitting, keyless/query-only mappings and views; keyless/view
  mappings are read-only for `SaveChanges` and excluded from provider DDL.
- `EnableKingbaseBatching(maxBatchSize)` (opt-in, 2..1000) preserves generated-value readback,
  concurrency checks and rollback on failure; default remains one command per batch.
- `EnableKingbaseRetryOnFailure(maxRetryCount, maxRetryDelay)` (opt-in) retries only SQLSTATE
  `40001`/`40P01`. Cancellation, connection loss (`08006`), other SQLSTATEs, timeouts, unknown
  commit outcomes and DDL/migrations are never replayed.
- Single-resource ambient `TransactionScope` through the driver; distributed/two-phase
  transactions remain unsupported.
- `UseKingbaseHiLo(...)`/sequences with schema-scoped sequence operations; migration bundles
  generated with a separate startup project and executed with the packed provider.
- Compiled models and lazy proxies: a compiled model generated for one compatibility mode is
  rejected before SQL when options select another mode.
- `UseKingbaseEnum(...)`, `UseKingbaseComposite(...)`, `UseKingbaseDomain(...)`, range mappings,
  one-dimensional primitive arrays and `json`/`jsonb` mappings for `string`. Enum/composite
  mappings require pre-provisioned schema types and a supplied `KingbaseConnection` from a
  `KingbaseDataSource` whose public `TypeMappings` registry maps the exact schema-qualified type.
  Provider DDL never creates or drops enums, composites, domains, ranges or views. Arrays use the
  driver catalog type name (for example `_int4`), including SQL Server-mode DDL. Enum/composite
  SQL literals are rejected in favor of parameters.
- Stored-procedure insert/update/delete mappings: input-only mappings use text `CALL`; mappings
  with output/input-output parameters, return values or result columns use
  `CommandType.StoredProcedure` and EF result/output propagation. SQL Server `CALL` `INOUT`
  returns no row; MySQL SQL-language `OUT` functions fail with SQLSTATE 42P13 while PL/pgSQL
  routines work. `ReturnValue` mapping is not separately tested.
- `KingbaseCopyImportAsync`/`KingbaseCopyExportAsync` (binary COPY),
  `KingbaseTextCopyImportAsync`/`KingbaseTextCopyExportAsync` (text COPY),
  `CreateKingbaseLargeObjectAsync`/`OpenKingbaseLargeObjectAsync`/`UnlinkKingbaseLargeObjectAsync`
  (LOB streaming) and `HasDbFunction`/`EF.Functions.KingbaseLeft`/`KingbaseSplitPart`/`KingbaseConcatWs`.
  COPY SQL is caller-supplied raw SQL; large objects require an explicit healthy local EF
  transaction and leases dispose their driver stream. Provider DDL never creates user-defined functions.
- Advanced reverse engineering reads views as keyless `DatabaseView`, sequences and
  representable filtered/descending indexes, records check constraints and non-default FK
  `ON UPDATE` metadata with warnings, and skips expression indexes with a warning.

### Supported query function overloads

The advertised list is intentionally bounded; anything outside it (including unlisted rounding
overloads and culture-sensitive comparisons) raises EF's standard translation error instead of
being evaluated client-side:

- Strings (`PostgreSql`, `MySql`, `SqlServer`): `Length`, `Contains(string)`, `StartsWith(string)`,
  `EndsWith(string)`, `ToUpper()`, `ToLower()`, `Trim()`, `TrimStart()`, `TrimEnd()`,
  `Substring(int)` / `Substring(int, int)`, `Replace(string, string)`, `IndexOf(string)`,
  `string.IsNullOrEmpty(string)` and `EF.Functions.Like`. In `SqlServer` mode length uses
  `CHAR_LENGTH` and string equality/inequality adds a `CHAR_LENGTH` guard so trailing spaces
  remain significant as in .NET.
- Strings (`Oracle`): `Length`, `Contains(string)`, `StartsWith(string)`, `EndsWith(string)`,
  `ToUpper()`, `ToLower()`, `IndexOf(string)`, `string.IsNullOrEmpty(string)` and
  `EF.Functions.Like` only. KingbaseES Oracle mode represents empty strings as NULL, so
  `Trim`/`TrimStart`/`TrimEnd`/`Substring`/`Replace` are intentionally untranslated.
- Math: `Math.Abs`, `Ceiling`, `Floor`, `Truncate`, `Pow`, `Sqrt`, and single-argument
  `Math.Round(decimal)` / `decimal.Round(decimal)` with .NET midpoint-to-even handling.
- Temporal components (`Year`, `Month`, `Day`, `Hour`, `Minute`, `Second`) for mapped
  `DateTime`/`DateTimeOffset`/`DateOnly`/`TimeOnly`; `AddYears`/`AddMonths` for
  `DateTime`/`DateTimeOffset`/`DateOnly`; `AddDays` for `DateTime`/`DateTimeOffset`/`DateOnly`;
  `AddHours`/`AddMinutes` for `DateTime`/`DateTimeOffset`/`TimeOnly`; `AddSeconds` for
  `DateTime`/`DateTimeOffset`.

Mode limits: stored computed columns are supported in `PostgreSql`, `Oracle` and `MySql` modes;
`SqlServer` mode rejects `HasComputedColumnSql` before DDL. Binary SQL literals use each mode's
hex syntax (`decode(...,'hex')`, `hextoraw(...)`, `X'...'`, `0x...`). Non-finite `float`/`double`
SQL literals are emitted only in `PostgreSql` mode; other modes reject them before SQL.

EF Core 8 collection `Contains` over non-empty, duplicate, NULL-containing and local collections
expands to scalar parameters/literals without native array mappings. EF Core 8 does not translate
empty inline collections (`Array.Empty<T>().Contains(...)`); the provider leaves EF's standard
translation error intact. There is no `EF.Parameter` API on EF 8.

## Migrations and tooling

Install `Microsoft.EntityFrameworkCore.Design` for `dotnet ef`; design-time services are
discovered from this provider assembly. Add `EnableKingbaseSchemaManagement(schema)` to the
application context before applying DDL. `EnsureCreated`, `GenerateCreateScript` and migrations
use the same schema guard and generator.

EF Core 8 has no provider migration database lock; deployments must serialize migrators
externally. Migration bundles require a separate startup project for `dotnet ef migrations
bundle` generation and execute with the packed provider. Migrations and DDL are never retried.

Scaffolding (`dotnet ef dbcontext scaffold`) requires a connection string with an explicit
`Compatibility Mode=PostgreSql|Oracle|MySql|SqlServer`; missing or `Auto` mode fails clearly.
Generated configuration calls `UseKingbase(connectionString, KingbaseCompatibilityMode.X)`.

This package is the EF Core 8 line (`net8.0`, package version `8.0.0`). EF Core 9 and 10 are
separate self-contained version branches and are not assets of this package.
