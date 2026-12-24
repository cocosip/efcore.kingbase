# Kingbase EF Core Provider — EF Core 9 Branch

This repository branch (`efcore/9.0`) develops the EF Core 9 provider for KingbaseES V9 using
the public API of the managed `KingbaseConnector` ADO.NET driver. All four concrete
compatibility modes are delivered together in one provider tree and package:

`PostgreSql`, `Oracle`, `MySql`, `SqlServer`.

The design, feature contract and evidence ledger are the project's source of truth:

- [Design](docs/design.md)
- [Feature matrix](docs/feature-matrix.md)
- [Development progress and evidence](docs/development-progress.md)
- [Provider package README](src/Kingbase.EntityFrameworkCore/README.md)

## Current state

`efcore/9.0` is a self-contained EF Core 9 branch targeting `net9.0`, `LangVersion` `13.0`,
package version `9.0.0` and EF Core dependency range `[9.0.0,10.0.0)`. Its active scope is the
**41 P0 features plus 15 branch-applicable promoted P1/P2 features** across all four
compatibility modes. `QRY-08` (EF Core 10 named query filters) is N/A on EF Core 9 because
the named-filter overloads do not exist; the other 15 promoted features are active and
branch-locally tested, including EF9 runtime seeding callbacks, EF9 precompiled queries and
the bounded NativeAOT sample.

Verified on this branch (branch-local evidence `EV-901`..`EV-913`; all 41 P0 + 15 applicable
promoted rows accepted, `QRY-08` N/A):

- Release build 0 warnings / 0 errors; offline 135 unit + 190 functional + 508 relational
  specification = **833 passed**, 0 skipped on `net9.0`.
- Isolated full opt-in live suite **245 passed**, 0 skipped (165 P0 + 80 promoted) on
  KingbaseES V009R001C010 across
  `PostgreSql`, `Oracle`, `MySql` and `SqlServer` modes with provider 9.0.0, EF Core 9.0.0,
  `KingbaseConnector` 0.2.1, .NET SDK 10.0.403.
- EF9 promoted coverage: TPT/TPC/entity splitting, keyless SQL/view mappings, opt-in batching,
  retry, ambient transactions, runtime seeding callbacks, sequences/HiLo, lazy proxies,
  advanced reverse engineering, native types, stored-procedure writes, COPY/LOB and
  `HasDbFunction` pass live in all four modes. EF9 compiled models use `dotnet ef dbcontext
  optimize` and carry the `Kingbase:CompatibilityMode` annotation used for safe mismatch
  rejection; migration bundles apply/reapply/rollback to zero in all four modes.
- Bounded experimental EF9 NativeAOT profile (`samples/KingbaseNativeAotValidation`): per-mode
  publish with EF9 Design/Tasks 9.0.23 and a .NET 9 SDK host produced precompiled-query
  executables that matched regular JIT query/write results in all four modes and rejected
  mismatched compiled-model options. NativeAOT/MSBuild integration remains experimental;
  publishing requires a .NET 9 SDK because EF9 Tools' MSBuild locator fails under an
  SDK-10-only host.
- Manual samples: feature probe dry-run and live 44/44 across all modes; two-step `dotnet ef`
  migration validation add/script/apply/upgrade/rollback/reapply/rollback-to-zero/cleanup
  passed all four modes with `dotnet-ef` 9.0.0.
- Fresh 9.0.0 package verified (`net9.0`, 3 dependencies, 4 modes); 11 script self-tests and
  isolated `PackageConsumer` passed all four modes; isolated packed-package `ToolingConsumer`
  temp projects passed build, `migrations add`, idempotent `migrations script`, `database
  update`, `dbcontext scaffold` with explicit `UseKingbase` mode, sanitized generated-code
  compile, `database update 0` and schema cleanup in all four modes.

EF Core 9 port differences and mode limits are recorded in [docs/design.md](docs/design.md)
§8.3 and in the package README: EF Core 9 has no named-query-filter overloads; its precompiled
query internal signature differs; EF9 metadata-only compiled models require model-annotation
mode validation rather than eager type-mapping access; `RelationalCommand`/`GetColumnType`
signatures differ; migration-bundle generation requires a separate startup project; EF 9 can
inline temporal collection constants and MySQL mode requires the precise timestamp store-type
cast in equality/IN lists; Oracle represents empty strings as NULL and SQL Server mode rejects
stored computed-column DDL before DDL.

## Branch model

- `efcore/9.0` is the EF Core 9 branch; `efcore/10.0` remains the EF Core 10 maintenance/release
  branch and `master` remains the stable snapshot.
- EF Core 8 work will start on a separate `efcore/8.0` branch; no cross-branch references or
  shared compiled provider artifacts are allowed. Evidence is branch-local and never copied
  from EF Core 10.

## Build and test (offline)

Prerequisite: an installed .NET 10 SDK (no `global.json` version pin; the file may be absent)
and a .NET 9 runtime for executing `net9.0` tests.

```powershell
dotnet restore Kingbase.EntityFrameworkCore.slnx
dotnet build Kingbase.EntityFrameworkCore.slnx -c Release
dotnet test Kingbase.EntityFrameworkCore.slnx -c Release --no-build
dotnet pack src/Kingbase.EntityFrameworkCore/Kingbase.EntityFrameworkCore.csproj -c Release -o artifacts/release
python eng/verify_package.py artifacts/release/Sharp.Kingbase.EntityFrameworkCore.9.0.0.nupkg
python -m unittest discover -s eng -p "test_*.py" -v
```

The default solution contains the provider, unit, functional and selected EF Core 9 relational
specification suites. Standalone projects stay outside it:

- `tests/Kingbase.EntityFrameworkCore.PackageConsumer` is a local-nupkg-only consumer (no
  provider `ProjectReference`): restore it from `artifacts/release` after packing and run it
  with `-c Release`.
- `tests/Kingbase.EntityFrameworkCore.ToolingConsumer` is a standalone `dotnet ef` consumer
  using the packed package (checked-in `Initial` migration regenerated with `dotnet-ef` 9.0.0).
  Offline script generation uses `KINGBASE_TOOLING_ALLOW_OFFLINE=1`; live update/scaffold
  requires configured User Secrets.
- `tests/Kingbase.EntityFrameworkCore.LiveTests` is opt-in; without
  `KINGBASE_RUN_LIVE_TESTS=1`, tests skip and no secrets are loaded. Build it separately before
  running because it is outside the default solution.

## Manual samples (outside the solution and CI)

`samples/KingbaseProviderFeatureProbe` and `samples/KingbaseProviderValidation` are standalone
manual flow probes for the EF Core 9 branch. They are not in `Kingbase.EntityFrameworkCore.slnx`
or CI; run them locally against authorized databases using the same User Secrets as `LiveTests`:

```powershell
dotnet run --project samples/KingbaseProviderFeatureProbe -c Release -- --list
dotnet run --project samples/KingbaseProviderFeatureProbe -c Release -- --dry-run --mode all
dotnet run --project samples/KingbaseProviderFeatureProbe -c Release -- --mode all
./samples/KingbaseProviderValidation/Run-Migrations.ps1 -Mode All -GenerateOnly
./samples/KingbaseProviderValidation/Run-Migrations.ps1 -Mode All
```

They create only uniquely prefixed `kfs_` tables in the configured schema, verify cleanup and
never create or drop a database, schema or user. See [samples/README.md](samples/README.md)
for scenario/type coverage and mode-applicability notes.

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
authorized schema and clean up only those tables.

## EF Core 9 scope and limits

Active scope covers the four-mode configuration/connection safety, mode-specific
SQL/type/literal/parameter baseline, relational model/query/update pipeline, local
transactions/savepoints, schema-scoped DDL/`EnsureCreated`/create scripts, migrations/history/
EF Core 9 migration lock, reverse engineering and tooling. Promoted scope adds TPT/TPC/entity
splitting, keyless mappings, batching, retry, ambient transactions, seeding callbacks,
migration bundles, sequences/HiLo, proxies, compiled models/precompiled NativeAOT, advanced
reverse engineering, native types, stored-procedure writes, COPY/LOB and `HasDbFunction`.
Known profile limits: EF9 NativeAOT/MSBuild is experimental and its sample requires a .NET 9
SDK; EF9 compiled models use the compatibility-mode model annotation; migration bundles
require a separate startup project in the EF9.0.0 design host; Oracle rejects empty-producing
string transforms because the server represents empty strings as NULL; SQL Server compensates
for trailing-space comparisons and rejects stored computed columns before DDL; non-finite
floating literals are PostgreSQL-only; MySQL mode uses the precise timestamp cast for EF 9
inlined temporal collection constants.

Out of scope on this branch: driver-layer work, creating or dropping databases/schemas/users,
EF Core 10 named query filters (`QRY-08`), and distributed/two-phase transactions or other
feature contracts not listed in the branch matrix.

## Release status

No push, tag or package publication is performed by local build/test/pack success. Hosted CI
and the stable release decision remain open; see [development-progress.md](docs/development-progress.md).
