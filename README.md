# Kingbase EF Core Provider

[![CI/CD](https://github.com/cocosip/efcore.kingbase/actions/workflows/ci-cd.yml/badge.svg?branch=efcore/10.0)](https://github.com/cocosip/efcore.kingbase/actions/workflows/ci-cd.yml)
[![NuGet](https://img.shields.io/nuget/v/Sharp.Kingbase.EntityFrameworkCore.svg)](https://www.nuget.org/packages/Sharp.Kingbase.EntityFrameworkCore/)
[![NuGet Downloads](https://img.shields.io/nuget/dt/Sharp.Kingbase.EntityFrameworkCore.svg)](https://www.nuget.org/packages/Sharp.Kingbase.EntityFrameworkCore/)
[![License](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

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

## Packages

| Package | Version | Downloads | Purpose |
| --- | --- | --- | --- |
| `Sharp.Kingbase.EntityFrameworkCore` | [![NuGet](https://img.shields.io/badge/nuget-v10.0.0-orange.svg)](https://www.nuget.org/packages/Sharp.Kingbase.EntityFrameworkCore/10.0.0) | [![NuGet Downloads](https://img.shields.io/nuget/dt/Sharp.Kingbase.EntityFrameworkCore.svg)](https://www.nuget.org/packages/Sharp.Kingbase.EntityFrameworkCore/) | EF Core 10 provider for KingbaseES V9 (`net10.0`) across PostgreSQL, Oracle, MySQL and SQL Server compatibility modes. |

The header NuGet version badge tracks the latest stable release of the package across all
version branches; this branch was released as `10.0.0`. The download badge reports total NuGet downloads.

## Current state

The provider tree, type profiles, query/update/migration SQL generation, schema guard, design-time
services and offline test suites are implemented on `efcore/10.0`. The EF Core 10 declared scope
delivers 56 features (41 P0 + 15 branch-applicable promoted P1/P2); `QRY-09` (NativeAOT/trimming
and precompiled queries) is explicitly excluded because Microsoft documents EF NativeAOT and
precompiled-query support as experimental and the user decision excludes AOT on all branches.
Accepted features are verified on the declared KingbaseES V009R001C010 profiles in all four
compatibility modes (EV-090..EV-106). Release tag
[`v10.0.0`](https://github.com/cocosip/efcore.kingbase/releases/tag/v10.0.0) was cut from
`fb7e78f`; branch push [run 51535656836](https://github.com/cocosip/efcore.kingbase/actions/runs/51535656836)
passed Windows and Ubuntu, and tag [run 51536341606](https://github.com/cocosip/efcore.kingbase/actions/runs/51536341606)
passed Windows Release verification with the exact-version isolated `PackageConsumer`, artifact
upload and Ubuntu NuGet Trusted Publishing. `Sharp.Kingbase.EntityFrameworkCore` `10.0.0` is
published on [NuGet](https://www.nuget.org/packages/Sharp.Kingbase.EntityFrameworkCore/10.0.0).
Local verification on clean release tree `090ee16`: Release
build 0 warnings/0 errors; 839/839 offline tests passed; 245/245 full live tests passed with 0
skipped on `KingbaseConnector` `0.2.1` (EV-104, EV-105); manual sample rerun passed FeatureProbe
dry-run/live async/live sync 44/44 each and migration validation 24 PASS/0 FAIL in all modes
(EV-105). Mode-specific applicability is recorded in the
matrix, design and progress ledger: Oracle rejects empty-producing string transforms because the
server represents empty strings as NULL, SQL Server compensates for trailing-space comparisons
and rejects stored computed columns before DDL, and the promoted feature limits are in `docs/design.md`
§12-§13 and the package README. A mode is never claimed complete from another mode's evidence.

EF Core 10 is developed on `efcore/10.0`; local `dev` tracks the same delivery head. EF Core 9
and EF Core 8 are delivered on their own self-contained `efcore/9.0` and `efcore/8.0` branches
with branch-local evidence. `master` remains the stable snapshot and receives merges only when
explicitly directed. EF Core 11 work will start on a separate branch; `efcore/10.0` will then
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
relational specification suites (839 offline tests total: 137 unit + 194 functional + 508
relational specification, 0 skipped). Test layers keep offline SQL/contract checks separate
from live evidence:

- `tests/Kingbase.EntityFrameworkCore.PackageConsumer` is a standalone local-nupkg-only consumer
  (no provider `ProjectReference`); restore it from the local feed after packing:
  `dotnet run --project tests/Kingbase.EntityFrameworkCore.PackageConsumer/Kingbase.EntityFrameworkCore.PackageConsumer.csproj -c Release`.
  Pass `-p:KingbaseProviderVersion=<version>` to restore/run a validation package version.
- `tests/Kingbase.EntityFrameworkCore.ToolingConsumer` is a standalone `dotnet ef` consumer using
  the packed package. It requires live configuration for database update/scaffold; migrations
  add/script can be exercised offline with `KINGBASE_TOOLING_ALLOW_OFFLINE=1`. Its checked-in
  `Initial` migration was generated in `PostgreSql` mode; generate a mode-specific migration
  before applying migrations to another compatibility mode. It also accepts
  `-p:KingbaseProviderVersion=<version>`.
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

Final manual sample rerun on the release candidate (`EV-105`): FeatureProbe
`--list` reports 11 scenarios; `--dry-run --mode all`, `--mode all` and `--mode all --sync`
each passed 44/44; the two-step migration validation sample passed 24 PASS/0 FAIL across all
modes and cleaned test-owned tables. They create only uniquely prefixed `kfs_` tables in the
configured schema, verify cleanup and never create or drop a database, schema or user. See
[samples/README.md](samples/README.md) for scenario/type coverage, mode-applicability notes
and workspace output details.

The broader EF Core relational `ModelBuilderTest` suites are not included yet: their shared
fixtures exercise P1 primitive/owned collection storage that P0 intentionally rejects.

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
step. The NuGet Trusted Publishing policy must authorize repository
`cocosip/efcore.kingbase`, workflow `ci-cd.yml`, owner `virtual` and package
`Sharp.Kingbase.EntityFrameworkCore`. Local checks alone do not authorize a push, tag or
publication; the hosted release of `v10.0.0` was explicitly authorized and observed through the
tag-gated consumer and publish jobs (`EV-106`).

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

Permanently out of scope: driver-layer work, creating or dropping databases/schemas/users,
implicit `xmin`/rowversion, and custom diagnostics sources. The P1/P2 features (retries,
ambient transactions, native arrays/JSON/ranges, COPY/LOB streaming, batching, TPT/TPC, entity
splitting, keyless/query-only mappings, sequences, compiled models/lazy proxies,
stored-procedure writes and `HasDbFunction`) were promoted to active EF Core 10.0.0 scope on
2026-12-23; their opt-ins/boundaries are below and in `docs/design.md` §13. Native enum/composite
mappings require pre-provisioned types and a supplied driver connection with matching public
`TypeMappings`; the provider never creates or drops native types, views or user-defined functions.

Do not push, create a release tag, trigger the publication job or publish packages without
explicit authorization; the workflow definition alone does not authorize a release operation.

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
PL/pgSQL works; compiled-model mode mismatch fails clearly before commands execute. NativeAOT,
trimming and precompiled queries (`QRY-09`) are experimental in EF Core and explicitly not
supported or shipped. Detailed contracts are in `docs/design.md` §13.
