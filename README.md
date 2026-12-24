# Kingbase EF Core Provider — EF Core 8 Branch

This repository branch (`efcore/8.0`) develops the EF Core 8 provider for KingbaseES V9 using
the public API of the managed `KingbaseConnector` ADO.NET driver. All four concrete
compatibility modes are delivered together in one provider tree and package:

`PostgreSql`, `Oracle`, `MySql`, `SqlServer`.

The design, feature contract and evidence ledger are the project's source of truth:

- [Design](docs/design.md)
- [Feature matrix](docs/feature-matrix.md)
- [Development progress and evidence](docs/development-progress.md)
- [Provider package README](src/Kingbase.EntityFrameworkCore/README.md)

## Current state

`efcore/8.0` is a self-contained EF Core 8 branch targeting `net8.0`, `LangVersion` `12.0`,
package version `8.0.0` and EF Core dependency range `[8.0.0,9.0.0)`. Its active scope is the
**41 P0 features** across all four compatibility modes. The 16 P1/P2 features promoted for
EF Core 10.0.0 are not active EF Core 8 scope; EF Core 10 named query filters are unavailable
in EF Core 8. Promoted P1/P2 tests and the EF Core 10 NativeAOT sample are not carried on this
branch.

Verified on this branch (branch-local evidence `EV-801`..`EV-806`, full accepted checklist in
[development-progress.md](docs/development-progress.md)):

- Release build 0 warnings / 0 errors; offline 135 unit + 177 functional + 504 relational
  specification = **816 passed**, 0 skipped on `net8.0`.
- Full opt-in live suite **157 passed**, 0 skipped on KingbaseES V009R001C010 across
  `PostgreSql`, `Oracle`, `MySql` and `SqlServer` modes with provider 8.0.0, EF Core 8.0.0,
  `KingbaseConnector` 0.2.1, .NET SDK 10.0.403.
- Manual samples: feature probe dry-run, live async and live sync 44/44 across all modes;
  two-step `dotnet ef` migration validation add/script/apply/upgrade/rollback/reapply/
  rollback-to-zero/cleanup passed all four modes with `dotnet-ef` 8.0.0.
- Fresh 8.0.0 package verified (`net8.0`, 3 dependencies, 4 modes); 11 script self-tests and
  isolated `PackageConsumer` passed all four modes; isolated packed-package `ToolingConsumer`
  temp projects passed build, `migrations add`, idempotent `migrations script`, `database
  update`, `dbcontext scaffold` with explicit `UseKingbase` mode, sanitized generated-code
  compile, `database update 0` and schema cleanup in all four modes.

EF Core 8 port differences and mode limits are recorded in [docs/design.md](docs/design.md)
§8.3 and in the package README: EF Core 8 has no migration database lock, no seeding callbacks,
no precompiled-query provider hooks and no `EF.Parameter` API; empty inline collections are
rejected by EF Core 8's standard translation error rather than emitting native array SQL;
Oracle represents empty strings as NULL and SQL Server mode rejects stored computed-column DDL
before DDL.

## Branch model

- `efcore/8.0` is the EF Core 8 branch; `efcore/9.0` and `efcore/10.0` remain their
  maintenance/release branches and `master` remains the stable snapshot.
- Each version branch is self-contained; no cross-branch references or shared compiled
  provider artifacts are allowed. Evidence is branch-local and never copied from EF Core 9/10.

## Build and test (offline)

Prerequisite: an installed .NET 10 SDK (no `global.json` version pin; the file may be absent)
and a .NET 8 runtime for executing `net8.0` tests.

```powershell
dotnet restore Kingbase.EntityFrameworkCore.slnx
dotnet build Kingbase.EntityFrameworkCore.slnx -c Release
dotnet test Kingbase.EntityFrameworkCore.slnx -c Release --no-build
dotnet pack src/Kingbase.EntityFrameworkCore/Kingbase.EntityFrameworkCore.csproj -c Release -o artifacts/release
python eng/verify_package.py artifacts/release/Sharp.Kingbase.EntityFrameworkCore.8.0.0.nupkg
python -m unittest discover -s eng -p "test_*.py" -v
```

The default solution contains the provider, unit, functional and selected EF Core 8 relational
specification suites. Standalone projects stay outside it:

- `tests/Kingbase.EntityFrameworkCore.PackageConsumer` is a local-nupkg-only consumer (no
  provider `ProjectReference`): restore it from `artifacts/release` after packing and run it
  with `-c Release`.
- `tests/Kingbase.EntityFrameworkCore.ToolingConsumer` is a standalone `dotnet ef` consumer
  using the packed package (checked-in `Initial` migration regenerated with `dotnet-ef` 8.0.0).
  Offline script generation uses `KINGBASE_TOOLING_ALLOW_OFFLINE=1`; live update/scaffold
  requires configured User Secrets.
- `tests/Kingbase.EntityFrameworkCore.LiveTests` is opt-in; without
  `KINGBASE_RUN_LIVE_TESTS=1`, tests skip and no secrets are loaded. Build it separately before
  running because it is outside the default solution.

## Manual samples (outside the solution and CI)

`samples/KingbaseProviderFeatureProbe` and `samples/KingbaseProviderValidation` are standalone
manual flow probes for the EF Core 8 branch. They are not in `Kingbase.EntityFrameworkCore.slnx`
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

## EF Core 8 scope and limits

Active P0 scope covers the four-mode configuration/connection safety, mode-specific
SQL/type/literal/parameter baseline, relational model/query/update pipeline, local
transactions/savepoints, schema-scoped DDL/`EnsureCreated`/create scripts, migrations/history
with the EF Core 8 external-serialization contract, reverse engineering and tooling. Known
profile limits: Oracle rejects empty-producing string transforms because the server represents
empty strings as NULL; SQL Server rejects stored computed columns before DDL; non-finite
floating literals are PostgreSQL-only; empty inline primitive collections are not translated by
EF Core 8 and fail with its standard translation error.

Out of scope on this branch: driver-layer work, creating or dropping databases/schemas/users,
EF Core 10 named query filters, and the 16 P1/P2 features promoted only for EF Core 10.0.0
(retries, ambient transactions, batching, native arrays/JSON/ranges, COPY/LOB, sequences,
compiled models/proxies, stored-procedure write mappings and `HasDbFunction`), unless the
feature matrix/progress is explicitly updated to promote an item on EF Core 8.

## Release status

No push, tag or package publication is performed by local build/test/pack success. Hosted CI
and the stable release decision remain open; see [development-progress.md](docs/development-progress.md).
