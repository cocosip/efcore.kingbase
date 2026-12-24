# Kingbase EF Core Provider — EF Core 8 Branch

[![CI/CD](https://github.com/cocosip/efcore.kingbase/actions/workflows/ci-cd.yml/badge.svg?branch=efcore/8.0)](https://github.com/cocosip/efcore.kingbase/actions/workflows/ci-cd.yml)
[![NuGet](https://img.shields.io/nuget/v/Sharp.Kingbase.EntityFrameworkCore.svg)](https://www.nuget.org/packages/Sharp.Kingbase.EntityFrameworkCore/)
[![NuGet Downloads](https://img.shields.io/nuget/dt/Sharp.Kingbase.EntityFrameworkCore.svg)](https://www.nuget.org/packages/Sharp.Kingbase.EntityFrameworkCore/)
[![License](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

This repository branch (`efcore/8.0`) develops the EF Core 8 provider for KingbaseES V9 using
the public API of the managed `KingbaseConnector` ADO.NET driver. All four concrete
compatibility modes are delivered together in one provider tree and package:

`PostgreSql`, `Oracle`, `MySql`, `SqlServer`.

The design, feature contract and evidence ledger are the project's source of truth:

- [Design](docs/design.md)
- [Feature matrix](docs/feature-matrix.md)
- [Development progress and evidence](docs/development-progress.md)
- [Provider package README](src/Kingbase.EntityFrameworkCore/README.md)

## Packages

| Package | Version | Downloads | Purpose |
| --- | --- | --- | --- |
| `Sharp.Kingbase.EntityFrameworkCore` | [![NuGet](https://img.shields.io/badge/nuget-v8.0.0-orange.svg)](https://www.nuget.org/packages/Sharp.Kingbase.EntityFrameworkCore/8.0.0) | [![NuGet Downloads](https://img.shields.io/nuget/dt/Sharp.Kingbase.EntityFrameworkCore.svg)](https://www.nuget.org/packages/Sharp.Kingbase.EntityFrameworkCore/) | EF Core 8 provider for KingbaseES V9 (`net8.0`) across PostgreSQL, Oracle, MySQL and SQL Server compatibility modes. |

The header NuGet version badge tracks the latest stable release of the package across all
version branches; this branch was released as `8.0.0`. The download badge reports total NuGet downloads.

## Current state

`efcore/8.0` is a self-contained EF Core 8 branch targeting `net8.0`, `LangVersion` `12.0`,
package version `8.0.0` and EF Core dependency range `[8.0.0,9.0.0)`. Its active scope is the
**41 P0 features plus the 13 branch-applicable promoted P1/P2 features** across all four
compatibility modes. `QRY-08` (EF10 named query filters) and `MIG-03` (EF9/10 runtime seeding
callbacks) are N/A on EF8 because their EF APIs do not exist. `QRY-09` (NativeAOT/trimming
and precompiled queries) is explicitly not supported: Microsoft documents that support as
experimental and the user decision excludes AOT on all branches. The other 13 promoted
features (TPT/TPC/splitting, keyless
mappings, batching, retry, ambient transactions, migration bundles, sequences/HiLo, compiled
models/proxies, advanced reverse engineering, native types, stored procedures, COPY/LOB and
`HasDbFunction`) are active and tested on EF8.

Release tag [`v8.0.0`](https://github.com/cocosip/efcore.kingbase/releases/tag/v8.0.0) was cut from
`8044cb2`; branch push [run 51535656436](https://github.com/cocosip/efcore.kingbase/actions/runs/51535656436)
passed Windows and Ubuntu, and tag [run 51536341608](https://github.com/cocosip/efcore.kingbase/actions/runs/51536341608)
passed Windows Release verification with the exact-version isolated `PackageConsumer`, artifact
upload and Ubuntu NuGet Trusted Publishing. `Sharp.Kingbase.EntityFrameworkCore` `8.0.0` is
published on [NuGet](https://www.nuget.org/packages/Sharp.Kingbase.EntityFrameworkCore/8.0.0).

Verified on this branch (branch-local evidence `EV-801`..`EV-816`, full accepted checklist in
[development-progress.md](docs/development-progress.md)):

- Release build 0 warnings / 0 errors; offline 138 unit + 181 functional + 504 relational
  specification = **823 passed**, 0 skipped on `net8.0`.
- Full opt-in live suite **229 passed**, 0 skipped on KingbaseES V009R001C010 across
  `PostgreSql`, `Oracle`, `MySql` and `SqlServer` modes with provider 8.0.0, EF Core 8.0.0,
  `KingbaseConnector` 0.2.1, .NET SDK 10.0.403.
- Promoted P1/P2 coverage on EF8: 13 branch-applicable features accepted (live promoted suite
  72/72), EF8 compiled models optimized/mismatch-rejected/live-CRUD verified and migration
  bundles generated/applied/reapplied/rolled back to zero in all four modes; `QRY-08` and
  `MIG-03` are N/A because their EF APIs do not exist on EF Core 8, and `QRY-09` is explicitly
  excluded on all branches as experimental (no sample or provider precompiled-query hooks).
- Manual samples: feature probe dry-run, live async and live sync 44/44 across all modes;
  two-step `dotnet ef` migration validation add/script/apply/upgrade/rollback/reapply/
  rollback-to-zero/cleanup passed all four modes with `dotnet-ef` 8.0.0.
- Fresh 8.0.0 package verified (`net8.0`, 4 dependencies, 4 modes) with matching source revision;
  13 script self-tests and
  isolated `PackageConsumer` passed all four modes; isolated packed-package `ToolingConsumer`
  temp projects passed build, `migrations add`, idempotent `migrations script`, `database
  update`, `dbcontext scaffold` with explicit `UseKingbase` mode, sanitized generated-code
  compile, `database update 0` and schema cleanup in all four modes. EF 8 migration bundles
  require a separate startup project during `dotnet ef migrations bundle` generation. The fourth
  dependency is the `Microsoft.Extensions.Caching.Memory` `8.0.1` security floor; the final
  audit-remediated tree passes clean `NuGetAuditMode=all` restore, all samples, compiled models,
  migration bundles and live tests (`EV-815`).

EF Core 8 port differences and mode limits are recorded in [docs/design.md](docs/design.md)
§8.3 and in the package README: EF Core 8 has no migration database lock, no seeding callbacks
and no `EF.Parameter` API; NativeAOT/trimming and precompiled queries are experimental in EF
Core and explicitly not supported on all branches. Empty inline collections are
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
  with `-c Release`; pass `-p:KingbaseProviderVersion=<version>` for a validation version.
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
EF Core 10 named query filters (`QRY-08`), EF 9/10 runtime seeding callbacks (`MIG-03`), and
NativeAOT/trimming and precompiled queries (`QRY-09`, experimental in EF Core and explicitly
not supported on all branches). The 13 branch-applicable promoted
P1/P2 features are active and recorded in the branch progress ledger.

## Release status

`.github/workflows/ci-cd.yml` follows the `efcore.oceanbase` CI/CD release model: pushes and
pull requests to `master`/`efcore/**` and manual dispatches run Windows + Ubuntu verification;
non-tag runs pack a validation version `<Version>-ci.<run_number>.<run_attempt>`; only a
matching stable `v<major>.<minor>.<patch>` tag whose commit belongs to `efcore/<major>.0`
runs the tag-only Windows check plus the isolated PackageConsumer, uploads the verified package,
and hands it to the tag-gated `publish` job for NuGet Trusted Publishing (GitHub OIDC, no
stored API key). Verification runs Release solution tests, package content/TFM/dependency/README
and git source-revision checks, and verifier self-tests. `eng/verify_package.py` checks the
package contract; `eng/verify_release.py` validates stable tag, manifest version, branch and
commit ancestry. ToolingConsumer remains a separate local acceptance check, not a hosted CI
step. The NuGet Trusted Publishing policy must authorize repository `cocosip/efcore.kingbase`,
workflow `ci-cd.yml`, owner `virtual` and package `Sharp.Kingbase.EntityFrameworkCore`.
Local checks alone do not authorize a push, tag or publication; the hosted release of `v8.0.0`
was explicitly authorized and observed through the tag-gated consumer and publish jobs (`EV-816`); see
[development-progress.md](docs/development-progress.md).
