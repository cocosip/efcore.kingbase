# Kingbase EF Core Provider — EF Core 8

[![CI/CD](https://github.com/cocosip/efcore.kingbase/actions/workflows/ci-cd.yml/badge.svg?branch=efcore/8.0)](https://github.com/cocosip/efcore.kingbase/actions/workflows/ci-cd.yml)
[![NuGet](https://img.shields.io/nuget/v/Sharp.Kingbase.EntityFrameworkCore.svg)](https://www.nuget.org/packages/Sharp.Kingbase.EntityFrameworkCore/)
[![NuGet Downloads](https://img.shields.io/nuget/dt/Sharp.Kingbase.EntityFrameworkCore.svg)](https://www.nuget.org/packages/Sharp.Kingbase.EntityFrameworkCore/)
[![License](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

Entity Framework Core 8 provider for KingbaseES V9 built on the public API of the managed
`KingbaseConnector` ADO.NET driver. All four explicit compatibility modes are delivered
together in this provider tree and package:

`PostgreSql`, `Oracle`, `MySql`, `SqlServer`

This branch (`efcore/8.0`) targets `net8.0`, uses the EF Core dependency range
`[8.0.0,9.0.0)` and ships package line `8.0.1`.

Project references:

- [Design](docs/design.md)
- [Feature matrix](docs/feature-matrix.md)
- [Development progress and evidence](docs/development-progress.md)
- [Provider package README](src/Kingbase.EntityFrameworkCore/README.md)

## Packages

| Package | Version | Downloads | Purpose |
| --- | --- | --- | --- |
| `Sharp.Kingbase.EntityFrameworkCore` | [![NuGet](https://img.shields.io/badge/nuget-v8.0.1-orange.svg)](https://www.nuget.org/packages/Sharp.Kingbase.EntityFrameworkCore/8.0.1) | [![NuGet Downloads](https://img.shields.io/nuget/dt/Sharp.Kingbase.EntityFrameworkCore.svg)](https://www.nuget.org/packages/Sharp.Kingbase.EntityFrameworkCore/) | EF Core 8 provider for KingbaseES V9 (`net8.0`) across PostgreSQL, Oracle, MySQL and SQL Server compatibility modes. |

The provider package is published as `Sharp.Kingbase.EntityFrameworkCore` `8.0.1` on NuGet.
It declares four dependencies: the EF Core provider dependencies and
`Microsoft.Extensions.Caching.Memory` `8.0.1` or later as a security floor for EF Core 8
consumers.

## Current status

The EF Core 8 line is implemented, verified and released. Its active scope is 54 features:
41 P0 features plus 13 branch-applicable promoted P1/P2 features, verified on the declared
KingbaseES V009R001C010 profiles in all four compatibility modes. Acceptance evidence is
branch-local and recorded in [development-progress.md](docs/development-progress.md).

`QRY-08` (EF Core 10 named query filters) and `MIG-03` (EF 9/10 runtime seeding callbacks) are
N/A on EF Core 8 because those APIs do not exist. `QRY-09` (NativeAOT/trimming and precompiled
queries) is explicitly not supported: Microsoft documents EF NativeAOT and precompiled-query
support as experimental, and the project decision excludes AOT on every branch. Regular
compiled models and lazy-loading proxies remain supported.

Declared mode and version limits:

- **Oracle:** empty strings are represented as NULL by the server. `Trim`, `TrimStart`, `TrimEnd`,
  `Replace` and `Substring` are not translated for SQL predicates because their .NET results can
  be an empty string; EF's standard translation error is raised instead of silently returning NULL.
- **SQL Server:** string comparisons use `CHAR_LENGTH` guards for trailing-space compensation.
  Stored computed-column DDL is unavailable on the declared profile, so models using
  `HasComputedColumnSql` are rejected before any DDL.
- **Floating-point defaults and seed data:** non-finite `float`/`double` SQL literals are emitted
  only in `PostgreSql` mode; other modes reject them before SQL.
- **Migrations:** EF Core 8 has no provider database lock. Concurrent migration execution is
  unsupported and deployments must serialize migrators externally. Migration bundles require a
  separate startup project for `dotnet ef migrations bundle` generation.
- **Primitive collections:** `Contains` over non-empty, duplicate, NULL-containing and local
  collections expands to scalar parameters/literals without native arrays. EF Core 8 does not
  translate empty inline collections; EF's standard translation error is left intact.
- **Compiled models:** a compiled model generated for one compatibility mode is rejected before
  SQL when options select another mode.
- **Native types:** enum/composite mappings require pre-provisioned server types and a supplied
  `KingbaseConnection` from a `KingbaseDataSource` whose `TypeMappings` registry maps the exact
  schema-qualified type. The provider never creates or drops native types, views or functions.
- **Stored procedures:** input-only mappings use text `CALL`. Output/input-output parameters and
  result columns use `CommandType.StoredProcedure`. SQL Server `CALL` `INOUT` returns no row;
  MySQL SQL-language `OUT` functions are rejected by the server while PL/pgSQL routines work.

The three version lines are self-contained branches with branch-local code, tests, documentation
and evidence:

- `efcore/8.0` — EF Core 8 maintenance and release line (this branch).
- `efcore/10.0` — EF Core 10 maintenance and release line.
- `efcore/9.0` — EF Core 9 maintenance and release line.
- `master` — stable snapshot; receives merges only when explicitly directed.

## Usage

### 1. Install

```powershell
dotnet add package Sharp.Kingbase.EntityFrameworkCore
dotnet add package Microsoft.EntityFrameworkCore.Design   # required only for dotnet ef commands
```

The provider targets `net8.0`. Use a matching EF Core 8 patch release; the provider accepts
`Microsoft.EntityFrameworkCore` and `Microsoft.EntityFrameworkCore.Relational` in
`[8.0.0,9.0.0)`. `Microsoft.EntityFrameworkCore.Design` is compile/design-time only and is not
a runtime dependency of the provider package.

### 2. Configure the context

```csharp
using Kingbase.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();
}

var connectionString =
    "Host=127.0.0.1;Port=54321;Database=app;Username=app;Password=***;Compatibility Mode=PostgreSql";

var options = new DbContextOptionsBuilder<AppDbContext>()
    .UseKingbase(connectionString, KingbaseCompatibilityMode.PostgreSql)
    .EnableKingbaseSchemaManagement("app")
    .Options;

await using var db = new AppDbContext(options);
```

- `UseKingbase(connectionString, mode)` is available for generic and non-generic builders. The
  provider parses the string with the public driver builder; an omitted or `Auto` mode is
  normalized to the selected explicit mode, and a conflicting mode is rejected before connecting.
- `UseKingbase(dbConnection, mode)` accepts only a `KingbaseConnection` that already carries the
  matching explicit mode. The provider never rewrites it and disposes only connections it owns.
- **Choose the mode explicitly.** `Auto` is not an EF mode identity; the selected mode determines
  SQL, types, DDL, literals, pagination and functions. No mode is used as a fallback for another.
- `Database.IsKingbase()` checks whether a context uses this provider.

### 3. Schema and migrations

The provider never creates or drops databases, schemas or users, and `EnsureDeleted` throws
`NotSupportedException`. Schema-changing APIs require `EnableKingbaseSchemaManagement(schema)`
with a valid non-empty identifier. Before DDL, the provider verifies that the session current
schema and every model object resolve to that schema; provision the database and schema first.
`migrationBuilder.Sql(...)` / `SqlOperation` is a verbatim raw-SQL escape hatch and is not
parsed or scope-checked.

```powershell
dotnet ef migrations add Initial
dotnet ef database update
```

Keep `EnableKingbaseSchemaManagement(schema)` configured on the application context before
applying migrations. EF Core 8 has no migration lock: serialize deployments externally so
concurrent migrators do not overlap DDL. Migration bundles require a separate startup project
for generation and execute with the packed provider.

`dotnet ef dbcontext scaffold` requires a connection string with an explicit
`Compatibility Mode=PostgreSql|Oracle|MySql|SqlServer`; missing or `Auto` mode fails clearly.
Generated configuration calls `UseKingbase(connectionString, KingbaseCompatibilityMode.X)`.

### 4. Promoted EF Core 8 features

All 13 branch-applicable promoted features are available in this package; the full contracts
and limits are in [Provider package README](src/Kingbase.EntityFrameworkCore/README.md) and
[design §12-§13](docs/design.md).

- Model shapes: TPT/TPC inheritance, entity splitting, keyless/query-only views, compiled models
  and lazy-loading proxies. Named query filters and runtime seeding callbacks are absent EF APIs
  and N/A on EF Core 8.
- Options: `EnableKingbaseBatching(maxBatchSize)` (2..1000), `EnableKingbaseRetryOnFailure(...)`
  (SQLSTATE `40001`/`40P01` only; never retries DDL, migrations, cancellation or unknown commit
  outcomes) and single-resource ambient `TransactionScope` through the driver.
- Keys and artifacts: `UseKingbaseHiLo(...)`/sequences and migration bundles generated with a
  separate startup project.
- Data paths: stored-procedure write mappings, `KingbaseCopyImportAsync`/`KingbaseCopyExportAsync`,
  text COPY helpers, large-object streaming (`CreateKingbaseLargeObjectAsync`,
  `OpenKingbaseLargeObjectAsync`, `UnlinkKingbaseLargeObjectAsync`), `HasDbFunction` and
  `EF.Functions.KingbaseLeft`/`KingbaseSplitPart`/`KingbaseConcatWs`.
- Mappings: `UseKingbaseEnum`, `UseKingbaseComposite`, `UseKingbaseDomain`, range mappings and
  one-dimensional primitive arrays (SQL Server mode uses catalog names such as `_int4`),
  `json`/`jsonb` for `string`, and advanced reverse engineering for views, sequences, filtered
  indexes and constraint metadata with warnings for unsupported definitions.

## Build and test

Prerequisites: an installed .NET 10 SDK (the root `global.json` selects Microsoft.Testing.Platform
without pinning an SDK version) and a .NET 8 runtime for executing the `net8.0` tests. Unit,
functional and live tests use xUnit v3 through the official `xunit.v3` package. The selected
EF Core relational specification suites have no direct `xunit` reference: because the
specification-test package is compiled against xUnit v2, they consume its transitive xUnit v2
test types through the official `xunit.runner.visualstudio` adapter and run through
`dotnet vstest`.

```powershell
dotnet restore Kingbase.EntityFrameworkCore.slnx
dotnet build Kingbase.EntityFrameworkCore.slnx -c Release
dotnet test Kingbase.EntityFrameworkCore.slnx -c Release --no-build
dotnet vstest tests/Kingbase.EntityFrameworkCore.SpecificationTests/bin/Release/net8.0/Kingbase.EntityFrameworkCore.SpecificationTests.dll
dotnet pack src/Kingbase.EntityFrameworkCore/Kingbase.EntityFrameworkCore.csproj -c Release -o artifacts/release
python eng/verify_package.py artifacts/release/Sharp.Kingbase.EntityFrameworkCore.8.0.1.nupkg
python -m unittest discover -s eng -p "test_*.py" -v
```

The default solution contains the provider, unit, functional and selected EF Core relational
specification suites (service-collection and model-building suites). Broader relational
`ModelBuilderTest` suites are not included. Standalone projects remain outside the solution:

- `tests/Kingbase.EntityFrameworkCore.PackageConsumer` — local-nupkg-only consumer with no
  provider `ProjectReference`. Restore it from `artifacts/release` after packing and run with
  `-c Release`; pass `-p:KingbaseProviderVersion=<version>` for another validation version.
- `tests/Kingbase.EntityFrameworkCore.ToolingConsumer` — standalone `dotnet ef` flow using the
  packed package. Offline script generation uses `KINGBASE_TOOLING_ALLOW_OFFLINE=1`; live
  update/scaffold requires User Secrets ID `Kingbase.EntityFrameworkCore.ToolingConsumer`
  (`ConnectionStrings:Kingbase<Mode>`, `Kingbase:Schema`, `KINGBASE_TOOLING_MODE`) or the
  corresponding `KINGBASE_TOOLING_CONNECTION_STRING`/`KINGBASE_TOOLING_SCHEMA` variables.
- `tests/Kingbase.EntityFrameworkCore.LiveTests` — opt-in live suite. Without
  `KINGBASE_RUN_LIVE_TESTS=1`, tests skip and no secrets are loaded.

## Manual samples

`samples/KingbaseProviderFeatureProbe` and `samples/KingbaseProviderValidation` are standalone
manual probes for rich entity/type scenarios and a real two-step `dotnet ef` migration
add/apply/upgrade/rollback loop. They are outside the default solution and CI; see
[samples/README.md](samples/README.md) for coverage, mode notes and workspace cleanup details.

```powershell
dotnet run --project samples/KingbaseProviderFeatureProbe -c Release -- --list
dotnet run --project samples/KingbaseProviderFeatureProbe -c Release -- --dry-run --mode all
dotnet run --project samples/KingbaseProviderFeatureProbe -c Release -- --mode all
./samples/KingbaseProviderValidation/Run-Migrations.ps1 -Mode All -GenerateOnly
./samples/KingbaseProviderValidation/Run-Migrations.ps1 -Mode All
```

They use the same User Secrets as `LiveTests`, create only uniquely prefixed `kfs_` tables in
the configured schema, verify cleanup and never create or drop a database, schema or user.

## Live configuration

Use User Secrets ID `Kingbase.EntityFrameworkCore.LiveTests` (never commit credentials):

```text
ConnectionStrings:KingbasePostgreSql = Host=...;Port=...;Database=...;Username=...;Password=...;Compatibility Mode=PostgreSql
ConnectionStrings:KingbaseOracle     = ...;Compatibility Mode=Oracle
ConnectionStrings:KingbaseMySql      = ...;Compatibility Mode=MySql
ConnectionStrings:KingbaseSqlServer  = ...;Compatibility Mode=SqlServer
Kingbase:Schema                      = <pre-provisioned authorized schema>
```

Optional per-mode override: `Kingbase:Schema:<Mode>`. Connection strings must include the
matching explicit `Compatibility Mode`. Live tests and samples use uniquely named test-owned
tables and clean up only those tables. The provider and tests never create or drop databases,
schemas or users.

## Release flow

`.github/workflows/ci-cd.yml` verifies pushes and pull requests to `master`/`efcore/**` and
manual dispatches on Windows and Ubuntu: Release build, default solution tests, package
format/source-revision verification and verifier self-tests. Non-tag runs pack a validation
version; a matching stable `v<major>.<minor>.<patch>` tag on `efcore/<major>.0` additionally runs
the isolated `PackageConsumer`, uploads the verified package and hands it to a tag-gated NuGet
Trusted Publishing job (GitHub OIDC). `ToolingConsumer`, live tests and manual samples remain
local opt-in checks. A workflow definition or successful local check does not authorize pushing
a release, creating tags or publishing packages.
