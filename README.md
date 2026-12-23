# Kingbase EF Core Provider

This repository develops the EF Core provider for KingbaseES V9 using the public API of the
managed `KingbaseConnector` ADO.NET driver. The first delivery target is EF Core 10 (`net10.0`)
on branch `efcore/10.0`, with all four concrete compatibility modes delivered together in one
provider tree and package:

`PostgreSql`, `Oracle`, `MySql`, `SqlServer`.

The design, feature contract and evidence ledger are the project's source of truth:

- [Design](docs/design.md)
- [Feature matrix](docs/feature-matrix.md)
- [Development progress and evidence](docs/development-progress.md)
- [Provider package README](src/Kingbase.EntityFrameworkCore/README.md)

## Current state

The provider tree, type profiles, query/update/migration SQL generation, schema guard, design-time
services and offline test suites are implemented on `efcore/10.0`. Offline checks and dedicated
live runs against developer KingbaseES V009R001C010 instances in all four compatibility modes are
recorded in the progress ledger (EV-088: all 41 P0 feature rows accepted; 818 offline and 163
full live tests passed, 0 skipped on `KingbaseConnector` `0.2.1`). Mode-specific applicability is
recorded in the matrix, design and progress ledger: Oracle rejects empty-producing string
transforms because the server represents empty strings as NULL, and SQL Server compensates for
trailing-space comparisons while rejecting stored computed columns before DDL. A mode is never
claimed complete from another mode's evidence.

While EF Core 10 is the only active version, `master` and `efcore/10.0` are kept synchronized
with the same tree. EF Core 11 work will start on a separate branch; `efcore/10.0` will then
remain the maintenance and release branch for 10.0. Future version branches are not assets of
the 10.0 package.

## Build and test (offline)

Prerequisite: an installed .NET 10 SDK (no `global.json` version pin; the file may be absent).

```powershell
dotnet restore Kingbase.EntityFrameworkCore.slnx
dotnet build Kingbase.EntityFrameworkCore.slnx -c Release
dotnet test Kingbase.EntityFrameworkCore.slnx -c Release --no-build
dotnet pack src/Kingbase.EntityFrameworkCore/Kingbase.EntityFrameworkCore.csproj -c Release -o artifacts/release
python eng/verify_package.py artifacts/release/Sharp.Kingbase.EntityFrameworkCore.10.0.0.nupkg
python -m unittest discover -s eng -p "test_*.py" -v
```

The default solution contains the provider, unit tests, functional tests and selected EF Core
relational specification suites (508 tests run offline across the four modes). Test layers keep
offline SQL/contract checks separate from live evidence:

- `tests/Kingbase.EntityFrameworkCore.PackageConsumer` is a standalone local-nupkg-only consumer
  (no provider `ProjectReference`); restore it from the local feed after packing:
  `dotnet run --project tests/Kingbase.EntityFrameworkCore.PackageConsumer/Kingbase.EntityFrameworkCore.PackageConsumer.csproj -c Release`.
- `tests/Kingbase.EntityFrameworkCore.ToolingConsumer` is a standalone `dotnet ef` consumer using
  the packed package. It requires live configuration for database update/scaffold; migrations
  add/script can be exercised offline with `KINGBASE_TOOLING_ALLOW_OFFLINE=1`. Its checked-in
  `Initial` migration was generated in `PostgreSql` mode; generate a mode-specific migration
  before applying migrations to another compatibility mode.
- `tests/Kingbase.EntityFrameworkCore.LiveTests` is opt-in. Without
  `KINGBASE_RUN_LIVE_TESTS=1`, tests skip and no secrets are loaded.

## Manual samples (outside the solution and CI)

`samples/KingbaseProviderFeatureProbe` and `samples/KingbaseProviderValidation` are standalone
manual flow probes with rich entity/type scenarios and a real two-step `dotnet ef` migration
apply/rollback loop. They are intentionally not in `Kingbase.EntityFrameworkCore.slnx` or CI;
run them locally against authorized databases using the same User Secrets as `LiveTests`:

```powershell
dotnet run --project samples/KingbaseProviderFeatureProbe -c Release -- --list
dotnet run --project samples/KingbaseProviderFeatureProbe -c Release -- --dry-run --mode all
dotnet run --project samples/KingbaseProviderFeatureProbe -c Release -- --mode all
./samples/KingbaseProviderValidation/Run-Migrations.ps1 -Mode All -GenerateOnly
./samples/KingbaseProviderValidation/Run-Migrations.ps1 -Mode All
```

They create only uniquely prefixed `kfs_` tables in the configured schema, verify cleanup and
never create or drop a database, schema or user. See [samples/README.md](samples/README.md) for
scenario/type coverage, mode-applicability notes and workspace output details.

The broader EF Core relational `ModelBuilderTest` suites are not included yet: their shared
fixtures exercise P1 primitive/owned collection storage that P0 intentionally rejects.

`.github/workflows/ci-cd.yml` defines Windows + Ubuntu offline jobs and a separate release-tag
verification job. `eng/verify_package.py` checks exact package contents/TFM/dependencies/README;
`eng/verify_release.py` validates stable tag, version, branch and commit ancestry. Script
self-tests include negative cases. The workflow does not publish packages.

## Live configuration

Use User Secrets for `Kingbase.EntityFrameworkCore.LiveTests` (never commit credentials):

```text
ConnectionStrings:KingbasePostgreSql = Host=...;Port=...;Database=...;Username=...;Password=...;Compatibility Mode=PostgreSql
ConnectionStrings:KingbaseOracle     = ...;Compatibility Mode=Oracle
ConnectionStrings:KingbaseMySql      = ...;Compatibility Mode=MySql
ConnectionStrings:KingbaseSqlServer  = ...;Compatibility Mode=SqlServer
Kingbase:Schema                      = <pre-provisioned authorized schema>
```

Per-mode schema override is `Kingbase:Schema:<Mode>`. The provider and tests never create or
drop databases, schemas or users. Live tests use uniquely named test-owned tables in the
authorized schema and clean up only those tables. Tooling uses the corresponding
`ConnectionStrings:Kingbase<Mode>` keys (User Secrets ID `Kingbase.EntityFrameworkCore.ToolingConsumer`)
or `KINGBASE_TOOLING_CONNECTION_STRING`, with `KINGBASE_TOOLING_MODE` selecting the explicit mode.

## P0 scope summary

In scope: the four-mode configuration/connection safety, mode-specific SQL/type/literal/parameter
baseline, relational model/query/update pipeline, local transactions/savepoints, schema-scoped
DDL/`EnsureCreated`/create scripts, migrations/history/lock, and reverse engineering/tooling.

Out of scope in P0 unless formally promoted in the feature matrix: driver-layer work, creating
or dropping databases/schemas/users, automatic retries or ambient transactions, native arrays/
JSON/ranges/spatial/full-text/COPY/LOB streaming, multi-command batching, TPT/TPC, entity
splitting, keyless/query-only mappings, sequences, compiled models/lazy proxies, implicit
`xmin`/rowversion, stored-procedure writes, `HasDbFunction` and custom diagnostics sources.

Do not push, tag, publish packages or enable hosted CI/publishing without explicit authorization.

## Promoted EF Core 10 APIs and limits (2026-12-23)

Public opt-ins: `EnableKingbaseBatching(maxBatchSize)`,
`EnableKingbaseRetryOnFailure(maxRetryCount, maxRetryDelay)`, `UseKingbaseHiLo(...)`,
`UseKingbaseEnum(...)`, `UseKingbaseComposite(...)`, `UseKingbaseDomain(...)`,
`KingbaseCopyImportAsync`, `KingbaseCopyExportAsync`, `KingbaseTextCopyImportAsync`,
`KingbaseTextCopyExportAsync`, `CreateKingbaseLargeObjectAsync`,
`OpenKingbaseLargeObjectAsync`, `UnlinkKingbaseLargeObjectAsync`, and
`KingbaseDbFunctionsExtensions` (`KingbaseLeft`, `KingbaseSplitPart`, `KingbaseConcatWs`).

Boundaries: retry allowlist is SQLSTATE `40001`/`40P01` only and never retries DDL/migrations;
COPY commands are caller-supplied raw SQL; LOB streaming requires an explicit local EF
transaction and lease disposal; enum/composite native mappings require a supplied
`KingbaseConnection` from a `KingbaseDataSource` with the matching public `TypeMappings`
registry; SQL Server-mode arrays use `_int4`-style DDL and CLR array parameters;
stored-procedure mappings with non-input parameters or result columns use the provider's
`CommandType.StoredProcedure` command path (input-only mappings keep text `CALL`); SQL Server
CALL INOUT returns no row and MySQL SQL-language OUT functions are server-rejected while
PL/pgSQL works; NativeAOT/precompiled queries are an experimental fixed-location compiled-model
profile, with dynamic queries remaining JIT-only; compiled-model mode mismatch fails clearly
at command creation before SQL executes. Detailed contracts are in `docs/design.md` §13.
