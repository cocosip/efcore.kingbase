# Sharp.Kingbase.EntityFrameworkCore

Entity Framework Core 10 provider for KingbaseES V9 through the managed `KingbaseConnector`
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
  migrations history repository, EF 9/10 migration lock and a bounded migrations SQL generator.
- Provider configuration code generation, design-time services and catalog-based reverse
  engineering for tables, columns, keys, unique constraints, ordinary indexes, identity/serial,
  defaults and computed columns.

## Promoted EF Core 10 features

All P1/P2 features promoted for EF Core 10.0.0 are available in this same package for all four
compatibility modes, with mode-specific limits where declared:

- TPT/TPC inheritance, entity splitting, keyless/query-only mappings, views and EF 10 named query
  filters; keyless/view mappings are read-only for `SaveChanges` and excluded from provider DDL.
- `EnableKingbaseBatching(maxBatchSize)` (opt-in, 2..1000): multi-command batches preserve
  generated-value readback, concurrency checks and rollback on failure.
- `EnableKingbaseRetryOnFailure(maxRetryCount, maxRetryDelay)` (opt-in): only SQLSTATE
  `40001`/`40P01` retries within the configured bounds; cancellation, connection loss (`08006`),
  other SQLSTATEs, timeouts, unknown commit outcomes and DDL/migrations are never replayed.
- Ambient single-resource `TransactionScope` enlistment through the driver; distributed/two-phase
  transactions remain unsupported.
- `UseKingbaseHiLo(...)` / sequences with schema-scoped sequence migration operations;
  `UseSeeding`/`UseAsyncSeeding` runtime seeding callbacks; migration bundles generated and
  executed with the packed provider.
- Compiled models and lazy-loading proxies. A compiled model generated for one compatibility
  mode is rejected at relational command creation when options select another mode, before SQL
  executes. NativeAOT/precompiled queries use the experimental bounded fixed-location profile
  (non-sealed entities, constant query); dynamic queries remain JIT-only.
- `UseKingbaseEnum(...)`, `UseKingbaseComposite(...)`, `UseKingbaseDomain(...)`, range mappings
  and one-dimensional primitive arrays, plus `json`/`jsonb` mappings for `string`. Enum/composite
  mappings require pre-provisioned schema types and a supplied `KingbaseConnection` from a
  `KingbaseDataSource` whose public `TypeMappings` registry maps the exact schema-qualified type;
  provider DDL never creates or drops enums, composites, domains, ranges or views. Arrays use the
  driver catalog type name (for example `_int4`), including SQL Server-mode DDL; enum/composite
  SQL literals are rejected in favor of parameters.
- Stored-procedure insert/update/delete mappings: input-only mappings use text `CALL`; mappings
  with output/input-output parameters, return values or result columns use
  `CommandType.StoredProcedure` and EF result/output propagation. SQL Server `CALL` `INOUT`
  procedures return no row to map; MySQL SQL-language `OUT` functions return SQLSTATE 42P13
  while PL/pgSQL `OUT` routines work; `ReturnValue` mapping is not separately tested.
- `KingbaseCopyImportAsync`/`KingbaseCopyExportAsync` (binary COPY),
  `KingbaseTextCopyImportAsync`/`KingbaseTextCopyExportAsync` (text COPY) and
  `CreateKingbaseLargeObjectAsync`/`OpenKingbaseLargeObjectAsync`/`UnlinkKingbaseLargeObjectAsync`
  (LOB streaming). COPY SQL is caller-supplied raw SQL; large objects require an explicit healthy
  local EF transaction, and leases dispose their driver stream. EF opens/closes only connections
  it opened, propagates cancellation and preserves the primary error.
- `HasDbFunction` scalar/table-valued mappings and `EF.Functions.KingbaseLeft`,
  `KingbaseSplitPart` and `KingbaseConcatWs`; provider DDL never creates user-defined functions.
- Advanced reverse engineering reads views as keyless `DatabaseView`, sequences and
  representable filtered/descending indexes, records check constraints and non-default foreign
  key `ON UPDATE` metadata with warnings, and skips expression indexes with a warning rather
  than guessing.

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

This package is the EF Core 10 line (`net10.0`, version `10.0.0`). EF Core 8 and 9 are separate
version branches and are not assets of this package. The repository's progress ledger distinguishes
implemented/offline-checked work from live, package and tooling acceptance.
