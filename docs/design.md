# Kingbase Entity Framework Core Provider Design

| Field | Value |
| --- | --- |
| Status | Delivered design for the EF Core 8/9/10 provider lines; all four Kingbase compatibility modes delivered together; `QRY-09` excluded |
| Baseline date | 2026-12-21 |
| Package ID | `Sharp.Kingbase.EntityFrameworkCore` (default prefix `Sharp`, overridable by `KingbasePackagePrefix`) |
| Assembly and root namespace | `Kingbase.EntityFrameworkCore` |
| Public API namespaces | `Kingbase.EntityFrameworkCore` for provider types; `Microsoft.EntityFrameworkCore` for `UseKingbase`/`EnableKingbaseSchemaManagement`/`IsKingbase`; `Kingbase.EntityFrameworkCore.Design` for design-time services |
| Version lines | EF Core 8 on `efcore/8.0`, EF Core 9 on `efcore/9.0`, EF Core 10 on `efcore/10.0` |
| ADO.NET driver | [`KingbaseConnector`](https://www.nuget.org/packages/KingbaseConnector) from [`cocosip/kbconnector-dotnet`](https://github.com/cocosip/kbconnector-dotnet), public APIs only |
| Delivered scope | KingbaseES V9 in PostgreSQL, Oracle, MySQL and SQL Server compatibility modes, one independent package per EF Core major |
| Companion documents | [Feature matrix](feature-matrix.md), [Development progress](development-progress.md) |

This document describes the provider architecture, boundaries and acceptance rules. The
[feature matrix](feature-matrix.md) is the authoritative list of capabilities, stable feature IDs,
priority and acceptance criteria. The [development progress](development-progress.md) document owns
work items, status and evidence. A capability is not supported merely because EF Core or the
driver exposes the underlying API.

## 1. Intent and Scope

### 1.1 Intent

Provide a supported Entity Framework Core relational provider for KingbaseES that runs on the
managed `KingbaseConnector` driver. Applications use ordinary EF Core modeling, LINQ, writes,
transactions, schema creation, migrations and reverse engineering without depending on
`Kdbndp`, `Npgsql` or a wrapped third-party EF provider.

EF Core 8, 9 and 10 are separate product lines. Each line is built, tested, packaged and released
from its own long-lived branch against its own EF Core major version. Sharing a runtime assembly
across EF major lines is not a goal.

### 1.2 First-release scope (P0)

The first stable release targets:

- KingbaseES V9 in **all four concrete compatibility modes** (`PostgreSql`, `Oracle`, `MySql`
  and `SqlServer`), connected through the ordinary direct connection path described by
  `KingbaseConnector`. This user-requested scope amendment supersedes the earlier
  PostgreSQL-only first-release scope: every concrete mode is part of the same provider,
  package and version branch and is delivered together. Modes are never split into separate
  provider projects, branches or packages, and PostgreSQL SQL is never a fallback for another
  mode. Mode-specific behavior is selected explicitly from the configured mode.
- One package per EF Core major: EF Core 8 (`net8.0`), EF Core 9 (`net9.0`) and EF Core 10
  (`net10.0`).
- The P0 features in the [feature matrix](feature-matrix.md), applied to all four modes:
  configuration, connection and mode safety, scalar type mappings, a bounded query surface,
  inserts/updates/deletes, local transactions and savepoints, schema creation, migrations and
  reverse engineering. `MODE-01`, `MODE-02` and `MODE-03` are promoted from P1/P2 to P0; each
  mode's SQL, type, DDL, literal, query, generated-value and live evidence is independent.
- Explicit schema ownership for every DDL operation. The provider never creates or drops a
  database, schema or user.

The public mode enum exposes `PostgreSql`, `Oracle`, `MySql` and `SqlServer` together. `Auto` is
not an EF model/SQL/cache identity. All four modes share the same provider/package tree but use
explicit mode profiles; supporting a mode in the driver is never evidence that the provider
SQL is correct. See [section 9](#9-compatibility-mode-expansion).

EF Core 10 is the implementation baseline. EF Core 9 and EF Core 8 branches are ported and
accepted independently, as described in [section 8](#8-version-lines-ef-core-8-9-and-10).

### 1.3 Non-goals and explicit exclusions

- No protocol, authentication, TLS, pooling, routing or wire-codec work in this repository.
  Those belong to `KingbaseConnector`; proposed driver changes require user authorization and
  are not part of provider work.
- No dependency on or wrapping of `Kdbndp`, `Npgsql.EntityFrameworkCore.PostgreSQL` or another
  EF provider's runtime or source.
- No runtime server-mode discovery. `Auto` is never an EF model, SQL or cache identity.
- No database, schema or user lifecycle: no `CREATE DATABASE`, `DROP DATABASE`,
  `CREATE SCHEMA`, `DROP SCHEMA`, `CREATE USER` or `DROP USER`; `EnsureDeleted` is not supported.
- No distributed or two-phase transaction promise. Automatic retry is limited to the opt-in
  transient-error allowlist; normal execution and DDL/migrations never replay.
- No implicit `xmin`/rowversion mapping, spatial/full-text mappings or silent multi-row SQL
  rewriting.
- No NativeAOT, trimming or precompiled-query support (`QRY-09`); Microsoft documents these EF
  Core features as experimental and they are excluded on all branches. Regular compiled models
  and lazy proxies are supported.
- No promise that arbitrary .NET BCL methods translate to SQL. The supported function surface is
  the bounded list in [section 6.5](#65-function-translation-baseline).
- No guarantee for KingbaseES V8, non-V9 builds or platform profiles that have not passed the
  live gate for that branch.

The P0 baseline originally excluded native arrays/JSON/ranges/composite/domain/enum mappings,
stored-procedure writes, COPY/LOB paths, batching, retry, ambient transactions, sequences/HiLo,
compiled models, reverse-engineering extensions and `HasDbFunction`. These P1/P2 rows are now
delivered on every branch where their EF APIs apply, under the contracts in
[section 13](#13-promoted-feature-implementation-contracts). The authoritative per-branch scope
is the [feature matrix](feature-matrix.md).

Unsupported requests must fail with a documented exception before executing partial DDL or
silently returning wrong results. Server-dependent behavior is marked for confirmation and
closed only by the live acceptance gate.

### 1.4 Acceptance model

The provider separates **implementation status** from **acceptance evidence**:

- Offline evidence: unit, relational/SQL-assertion and script-generation tests, selected
  official specification model-building tests, package-content checks and standalone consumer
  builds.
- Live evidence: executed against a declared KingbaseES profile in the matching compatibility
  mode. Each mode requires its own live profile and evidence.
  Client-side SQL assertions or mocked readers are never counted as live proof.

A P0 feature is accepted only when its acceptance criteria in the feature matrix are evidenced on
the owning EF branch. Each branch records its own evidence. Evidence names the revision, package
versions, client TFM/runtime, OS, server version/mode, TLS profile and test-owned schema without
recording credentials or complete connection strings. Raw logs, packages and TRX files remain in
ignored `artifacts/`.

## 2. Verified Baseline and Constraints

### 2.1 Findings from the reference provider

The inspected reference is [`cocosip/efcore.oceanbase`](https://github.com/cocosip/efcore.oceanbase):
branch `efcore/10.0` at `v10.0.1`, with `efcore/8.0` at `v8.0.1` and `efcore/9.0` at `v9.0.1`.

| Topic | Verified finding | Adopted in this design |
| --- | --- | --- |
| Version delivery | EF 8, 9 and 10 live on separate branches and target `net8.0`, `net9.0` and `net10.0`; each branch has an EF-major-bounded dependency range | Branch-per-EF-major model, no cross-version runtime assembly |
| Project conventions | Central package management, nullable enabled, implicit usings disabled, warnings as errors, deterministic builds, one provider project plus layered test projects | Same engineering conventions, with Kingbase names and package IDs |
| Provider boundary | EF provider consumes only public Connector APIs; protocol, auth, TLS, pooling and wire codecs belong to the driver | Same ownership rule; no driver implementation or reflection in the provider |
| Configuration | Explicit provider mode is separate from the driver enum, participates in service/model caches and is validated against supplied and created connections | Provider-owned mode enum; explicit mode in cache identity; connection ownership validated |
| Schema safety | DDL/migration APIs require an explicit target scope and the provider checks the target before DDL | Explicit `EnableKingbaseSchemaManagement(schema)` opt-in plus pre-DDL target validation |
| Tests and release | Unit, functional, specification, package-consumer and opt-in live layers; CI packs and verifies a package, tags run an isolated consumer and publishing uses Trusted Publishing | Same layer separation and release gates, with Kingbase-specific profiles and package names |
| Complex OceanBase behavior | Provider includes Oracle/MySQL-specific SQL, custom batching, sequence/hi-lo, JSON, stored-procedure and extensive retry/orchestration code | Treated as evidence that EF extension points exist; not copied into the P0 Kingbase scope |

The reference documents separate feature, gap and release inventories. This repository keeps the
same ownership idea with three documents: this design, the shared feature matrix and the
branch-owned progress tracker.

### 2.2 Findings about `KingbaseConnector`

The provider references `KingbaseConnector` directly at the exact version pinned in
`Directory.Packages.props` and uses only its public API. The tested driver accepts unambiguous
MySQL-mode quoted backslashes in its parameter planner; the provider emits MySQL string literals
in `E'...'` form so backslash content does not depend on the session's `NO_BACKSLASH_ESCAPES`
setting.

- Package: `KingbaseConnector`, preview status. Core assets target `netstandard2.0`,
  `netstandard2.1`, `net8.0`, `net9.0` and `net10.0`. An optional
  `KingbaseConnector.DependencyInjection` package exists but is not required by the provider.
- Public ADO.NET surface includes `KingbaseConnection`, `KingbaseCommand`, parameters, readers,
  transactions/savepoints, `KingbaseBatch`/`DbBatch`, `KingbaseFactory` (`DbProviderFactory`),
  `KingbaseDataSource` and `GetSchema` metadata collections.
- All four server compatibility modes use the PG wire protocol. `Compatibility Mode` selects
  server SQL semantics and accepts `Auto`, `PostgreSql`, `Oracle`, `MySql` or `SqlServer`.
  Configuration parsing is strict: unknown keywords or invalid enum values fail instead of
  being ignored.
- An explicit mode is checked by the driver on open; a mismatch with the server fails open.
  `Auto` is configuration policy, never the effective mode of an open session. The inspected
  public connection surface does not expose an `EffectiveCompatibilityMode` property, so this
  design does not rely on one.
- `KingbaseConnection.ConnectionString` returns a redacted string after open; the configured
  compatibility mode remains available for re-parsing by the public
  `KingbaseConnectionStringBuilder`.
- `KingbaseBatch` executes statements sequentially under one timeout without an implicit
  transaction or retry. P0 does not use it for EF modification batches.
- Driver README validation evidence covers one private V9 deployment
  (`V009R001C010` reported in the progress record) on Windows x64 with `net8.0`, `net9.0` and
  `net10.0` in all four modes. Broad release-gate acceptance, other server builds and
  non-Windows live runs remain open in the driver repository. Provider live acceptance is
  therefore independent evidence, not an inheritance from the driver.

### 2.3 Constraints and facts still to confirm

- **Target server profile.** Live acceptance for each compatibility mode requires an authorized
  KingbaseES V9 profile in that mode. The exact installed build, OS and TLS policy are supplied
  by the deployment owner and recorded with the evidence. The driver's private V9 build is not
  automatically the provider's supported environment.
- **Server syntax details.** `RETURNING`, identity syntax, interval precision syntax, computed
  column defaults, current-schema probing, migration-lock mechanisms and DDL type names are
  verified on the declared server profile. The design states required behavior and fallback;
  it does not claim syntax from a mode name alone.
- **Package identity and publication.** `Sharp.Kingbase.EntityFrameworkCore` is a proposed
  default package ID. A 404 from the NuGet flat-container endpoint at the baseline date shows
  only that the ID was not present; it does not reserve the ID. The NuGet owner/Trusted
  Publishing policy requires confirmation before release.
- **Upstream EF lifecycle.** EF Core 8 and 9 are past Microsoft's upstream support window at this
  baseline date. They remain explicit compatibility lines for this project; provider support is
  not a claim of upstream support.
- **EF patch-level differences.** EF Core internal pipeline signatures and patch-level behavior
  are version-local. Each branch pins its tested patch set and rechecks the differences listed
  in [section 8.2](#82-version-local-api-differences).

## 3. Approaches and Decisions

### 3.1 Version delivery

| Option | Shape | Trade-off | Decision |
| --- | --- | --- | --- |
| A. Multi-target one provider package | `net8.0;net9.0;net10.0` assets in one project with conditional EF references | EF relational internals, dependency graphs and test suites differ; one build can mix incompatible compile assets; conflicts with independent branch release | Rejected |
| B. Branch per EF major | `efcore/8.0`, `efcore/9.0`, `efcore/10.0` each own a complete tree, target one TFM, one EF major range and one package major | Small documentation/porting overhead and deliberate backports | **Chosen** |
| C. Wrap an existing Npgsql/Kdbndp provider | Reuse provider or source with a new connection factory | Violates the `KingbaseConnector` requirement, retains wrong package/type/option contracts and unverified Kingbase semantics | Rejected |

### 3.2 Mode and configuration

The provider exposes its own explicit `KingbaseCompatibilityMode` instead of accepting the
driver's `Auto`-capable enum in EF configuration:

- Model conventions, SQL generation, migrations and scaffold output need a fixed SQL profile
  without contacting a server, so runtime discovery cannot define EF behavior.
- Provider-created connections normalize omitted/`Auto` mode to the provider mode. Supplied
  connections are never rewritten and must already carry the same explicit mode. The driver
  performs the final configured-mode versus server-mode check on open.
- Only modes with their own SQL, mapping, DDL and live acceptance are exposed by a branch's
  public enum. Broad `Auto` or future-mode values never fall back to PostgreSQL behavior.

### 3.3 Writes, batching and schema safety

- **Batching:** the default is one modification command per batch. EF's transaction and ordering
  remain authoritative. `EnableKingbaseBatching(maxBatchSize)` is an explicit opt-in for
  2..1000 commands per batch (`UPD-05`); out-of-range values are rejected rather than clamped,
  and the batch preserves generated-value readback, concurrency checks and failure rollback.
- **Generated values:** generated keys and computed values use `INSERT ... RETURNING` on the
  single connection/transaction; tracked updates/deletes emit `RETURNING 1` for affected-row
  checks in all four modes, while non-tracked migration data commands stay plain. A
  same-connection, same-transaction follow-up read is the documented fallback only if the
  declared server profile cannot execute the required shape. A global `lastval()` assumption is
  not allowed.
- **DDL ownership:** every DDL path requires an explicit schema opt-in, fully qualifies DDL
  objects in that schema, rejects model objects outside it and verifies the session target
  before executing DDL. No database/schema/user management is added as a convenience.
- **Failure policy:** default execution never retries or replays SQL. Opt-in
  `EnableKingbaseRetryOnFailure(...)` retries only SQLSTATE `40001`/`40P01` within configured
  bounds; cancellation, connection loss, other SQLSTATEs, timeouts, DDL/migrations and unknown
  commit outcomes are never retried.

### 3.4 Decision register

| ID | Decision | Status |
| --- | --- | --- |
| D1 | Branch per EF Core major; no cross-version runtime package | Proposed |
| D2 | Provider-owned explicit mode enum; `Auto` is never accepted by EF configuration; all four concrete modes (`PostgreSql`, `Oracle`, `MySql`, `SqlServer`) are exposed and delivered together in P0 | Selected (user scope amendment) |
| D3 | Consume `KingbaseConnector` through public APIs only; direct exact dependency pinned in `Directory.Packages.props` | Selected |
| D4 | First stable line is EF Core 10; EF 9 and EF 8 are ported and accepted on their own branches | Proposed |
| D5 | P0 targets all four compatibility modes together in one provider tree/package; each mode has its own SQL/type/DDL profile and live evidence and never falls back to PostgreSQL behavior | Selected (user scope amendment) |
| D6 | One modification command per batch by default; opt-in batching (`UPD-05`) accepts 2..1000 and rejects values outside that range | Selected |
| D7 | DDL requires explicit schema opt-in; no database/schema/user DDL; `EnsureDeleted` unsupported | Proposed |
| D8 | No default automatic retries; opt-in retry (`TXN-04`) uses a SQLSTATE allowlist and no retry for DDL/migrations/unknown outcomes; ambient `TransactionScope` is single-resource only | Selected |
| D9 | Delivery order EF Core 10 -> EF Core 9 -> EF Core 8, with early EF 9/8 thin spikes after the EF 10 vertical slice; business priority may reorder branches as described in section 8.4 | Proposed |
| D10 | Default package ID `Sharp.Kingbase.EntityFrameworkCore`, assembly/root namespace `Kingbase.EntityFrameworkCore`, overridable package prefix via `KingbasePackagePrefix` | Selected default |

## 4. Repository Architecture and Engineering Conventions

### 4.1 Target repository layout

```text
.github/workflows/ci-cd.yml
Directory.Build.props
Directory.Packages.props
Kingbase.EntityFrameworkCore.slnx
README.md
docs/
  design.md
  feature-matrix.md
  development-progress.md
src/
  Kingbase.EntityFrameworkCore/
    KingbaseCompatibilityMode.cs
    KingbaseDbContextOptionsBuilderExtensions.cs
    Internal/
    Metadata/
      Conventions/
    Storage/
    Query/
    Update/
    Migrations/
    Design/
tests/
  Kingbase.EntityFrameworkCore.UnitTests/
  Kingbase.EntityFrameworkCore.FunctionalTests/
  Kingbase.EntityFrameworkCore.SpecificationTests/
  Kingbase.EntityFrameworkCore.PackageConsumer/   # standalone, local nupkg only
  Kingbase.EntityFrameworkCore.ToolingConsumer/   # standalone, dotnet ef CLI
  Kingbase.EntityFrameworkCore.LiveTests/        # standalone, opt-in
  TestUtilities/
samples/
  KingbaseProviderFeatureProbe/                   # manual flow probe, outside solution/CI
  KingbaseProviderValidation/                    # manual dotnet ef migration validation
  Shared/
```

`LiveTests`, `PackageConsumer`, `ToolingConsumer` and `samples/*` are intentionally outside the
default solution (samples are also outside CI) so an ordinary solution run never requires
database credentials, a real server or a previous pack. `TestUtilities` is test-only and must
not flow into the provider package.

### 4.2 Layer responsibilities

| Layer | Owns | Must not own |
| --- | --- | --- |
| Kingbase EF Provider | Options and service registration, conventions/metadata, type mappings, LINQ translation and SQL generation, materialization integration, write/readback SQL, transactions orchestration, DDL/migrations, reverse engineering | Protocol, authentication, TLS, pooling, routing, wire codecs, credentials storage |
| `KingbaseConnector` | Connections/sessions, pooling, TLS and authentication, parameter binding, readers, native local transactions/savepoints, public schema metadata, driver error details | EF model semantics, EF SQL generation, application schema ownership policy |
| KingbaseES server | SQL dialect for the configured mode, type system, constraints, DDL behavior, generated values, locking, transaction semantics and server errors | Client ownership, application model policy |

A missing driver method or metadata field does not prove the server lacks the capability. Record
an EF gap, a driver-API limitation or a server limitation separately. A driver change is a
proposal, not a local workaround inside the provider.

### 4.3 Provider source map

The exact file set follows implemented behavior; this map fixes ownership and expected entry
points:

| Area | Expected entry points under `src/Kingbase.EntityFrameworkCore/` |
| --- | --- |
| Public configuration, identity and options validation | `KingbaseCompatibilityMode.cs`, `KingbaseDbContextOptionsBuilderExtensions.cs`, `Internal/KingbaseOptionsExtension.cs` |
| Model cache and service registration | `Internal/KingbaseOptionsExtension.cs`, `Internal/KingbaseModelCacheKeyFactory.cs` |
| Connections, mode normalization, type mappings and SQL helpers | `Storage/KingbaseRelationalConnection.cs`, `Storage/KingbaseTypeMappingSource.cs`, `Storage/KingbaseModeTypeMappings.cs`, `Storage/KingbaseSqlGenerationHelper.cs` |
| Model conventions and annotations | `Metadata/Conventions/KingbaseConventionSetBuilder.cs`, `Metadata/KingbaseAnnotationProvider.cs`, `Metadata/KingbaseModelValidator.cs` |
| Query translation and SQL shape | `Query/KingbaseQuerySqlGenerator.cs`, `Query/KingbaseQueryCompilationContext.cs`, `Query/KingbaseMethodCallTranslatorProvider.cs`, `Query/KingbaseMemberTranslatorProvider.cs`, `Query/KingbaseDbFunctionsTranslator.cs` and the string/math/temporal translators |
| Inserts/updates/deletes and generated values | `Update/KingbaseUpdateSqlGenerator.cs`, `Update/KingbaseModificationCommandBatchFactory.cs`, `Update/KingbaseModificationCommandBatch.cs`, `Storage/KingbaseRelationalCommand.cs` |
| Schema DDL, history and model differences | `Migrations/KingbaseMigrationsSqlGenerator.cs`, `Migrations/KingbaseHistoryRepository.cs`, `Migrations/KingbaseMigrationCommandExecutor.cs`, `Storage/KingbaseDatabaseCreator.cs` |
| Reverse engineering and generated configuration | `Design/KingbaseDatabaseModelFactory.cs`, `Design/KingbaseProviderConfigurationCodeGenerator.cs`, `Design/KingbaseDesignTimeServices.cs` |

Only override services that need provider SQL or semantics. Reuse EF's relational base for
ownership, materialization, tracking, behaviors and execution when its contract matches. Mode
differences stay explicit in mode-specific code; shared code requires the same SQL, ownership
and error contract across compared modes.

### 4.4 Project, package and code conventions

Identity is fixed before the first project file is created:

| Item | Value |
| --- | --- |
| NuGet package ID | `Sharp.Kingbase.EntityFrameworkCore` |
| Package-prefix override | `KingbasePackagePrefix` build property, default `Sharp`; the project computes `PackageId=$(KingbasePackagePrefix).Kingbase.EntityFrameworkCore`. Overriding the prefix for a private feed does not change assembly names or namespaces. |
| Provider assembly | `Kingbase.EntityFrameworkCore` |
| Root namespace / runtime public namespace | `Kingbase.EntityFrameworkCore` (for example `Kingbase.EntityFrameworkCore.KingbaseCompatibilityMode`) |
| Options-builder extension namespace | `Microsoft.EntityFrameworkCore` (normal EF provider discovery; `UseKingbase`, `EnableKingbaseSchemaManagement`, `Database.IsKingbase`) |
| Design-time namespace | `Kingbase.EntityFrameworkCore.Design` (public EF design-time service entry points) |
| Internal namespaces | `Kingbase.EntityFrameworkCore.Internal`, `.Storage`, `.Query`, `.Update`, `.Migrations`; not part of the public contract |
| Test assemblies | `Kingbase.EntityFrameworkCore.UnitTests`, `.FunctionalTests`, `.SpecificationTests`, `.PackageConsumer`, `.ToolingConsumer`, `.LiveTests`; `TestUtilities` is shared test-only source |
| Driver types | Remain in the external `KingbaseConnector` namespace/assembly; the provider does not re-declare them |

Consumer usage therefore looks like:

```csharp
using Kingbase.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

var options = new DbContextOptionsBuilder<AppDbContext>()
    .UseKingbase(connectionString, KingbaseCompatibilityMode.PostgreSql)
    .EnableKingbaseSchemaManagement("app")
    .Options;
```

If consumer code imports both `KingbaseConnector` and `Kingbase.EntityFrameworkCore`, the two
`KingbaseCompatibilityMode` enum types are distinct; qualify or alias them rather than assuming
one converts to the other.

- EF Core 10 branch: TFM `net10.0`, `LangVersion` `latest`. EF Core 9 branch: `net9.0`, `13.0`.
  EF Core 8 branch: `net8.0`, `12.0`.
  EF Core 8 branch: `net8.0`, `12.0`. All set `Nullable=enable`, `ImplicitUsings=disable`,
  `TreatWarningsAsErrors=true`, `Deterministic=true` and a branch-local `Version`.
- The build SDK is independent of the target TFM. All branches use the `.slnx` solution format;
  `global.json` selects the Microsoft.Testing.Platform test runner and pins no `.NET 10`
  version. Unit, functional and live test projects use the official `xunit.v3` package;
  `SpecificationTests` has no direct `xunit` reference: because the EF Core specification-test
  package is compiled against xUnit v2, it consumes that package's transitive xUnit v2 test
  types through the official `xunit.runner.visualstudio` adapter and runs through
  `dotnet vstest`. Any installed .NET 10 SDK can build;
  the newer SDK can target
  `net8.0`, `net9.0` and `net10.0`, while `.NET 8` SDK tooling cannot read `.slnx`. EF 8 and
  EF 9 branches keep their matching TFM, EF package range and test runtime (`net8.0`/`net9.0`);
  CI installs the .NET 8, 9 and 10 SDK/runtime toolchains and builds with an installed .NET 10 SDK. Do not
  assume "`net8.0` TFM" means "build with the .NET 8 SDK".
- Central Package Management is enabled. The provider package uses bounded dependencies:
  - EF 8: `Microsoft.EntityFrameworkCore` and `.Relational` `[8.0.0,9.0.0)`, TFM `net8.0`.
  - EF 9: `[9.0.0,10.0.0)`, TFM `net9.0`.
  - EF 10: `[10.0.0,11.0.0)`, TFM `net10.0`.
  - All lines: `KingbaseConnector` direct exact reference (no version range) at the version
    pinned in `Directory.Packages.props`.
- `Microsoft.EntityFrameworkCore.Design` is a compile-time/design-time dependency with
  `PrivateAssets=all`; it must not become a runtime dependency of the package. Consumers that
  run `dotnet ef` add the matching Design package themselves, as the package guide states.
- The provider project uses the package/namespace identity table above, XML documentation
  generation and a packed README. The package must contain only the branch's matching TFM
  provider asset and its declared dependencies.
- Prefer deleting and reusing before adding code. No generic dialect interface for one mode, no
  speculative compatibility layers, and no helper dependency when EF or the BCL already
  supplies the behavior.
- Provider code calls public `KingbaseConnector` APIs only. No `InternalsVisibleTo`, driver
  internal reflection, `PrivateAssets` bypass or copied driver protocol/type registry logic.
  EF internal APIs are version-local; use them only where the EF extension point is internal or
  protected, suppress the corresponding warning with a justification, and re-review on each
  branch.
- Public APIs are nullable-annotated and documented. Invalid inputs fail with a specific
  argument or not-supported exception. Warnings and suppressions require an explanation and a
  removal condition.
- No credentials, complete connection strings, machine-specific absolute paths or User Secrets
  values in tracked files, documentation or evidence.

### 4.5 Branch, CI/CD and release model

- Develop EF Core 8 work on `efcore/8.0`; do not merge into `master` or other version branches
  every round. `efcore/10.0` and `efcore/9.0` remain their maintenance/release branches and
  `master` remains the stable snapshot. Merge into `master` only when explicitly directed.
- Each `efcore/<major>.0` branch is self-contained and owns its provider, tests, docs, workflow
  and version. There is no cross-branch `ProjectReference`, linked provider source or shared
  compiled artifact that references EF internals.
- Fixes and behavior are implemented on the owning branch first and ported deliberately to
  other active branches. Ports carry their own tests; an EF 10 pass is not evidence for EF 9 or
  EF 8.
- `.github/workflows/ci-cd.yml` mirrors the `efcore.oceanbase` release workflow: pushes and pull
  requests to `master`/`efcore/**`, manual dispatches and version tags trigger verification;
  `dev` is excluded. Branch/PR runs target Windows and Ubuntu; tag runs target Windows only.
- A stable release tag has the form `v<major>.<minor>.<patch>`, matches the branch's `Version`,
  and points to a commit on the corresponding `efcore/<major>.0` branch. The tag run executes
  the Windows verification and isolated package consumer in addition to the package checks.
- A tag-gated `publish` job consumes the verified artifact through NuGet Trusted Publishing
  (GitHub OIDC) only when the package ID/owner policy is configured and an explicit release
  decision is recorded. Push, tag and publish operations are never implied by local test or
  pack success; see §10.4 for the pipeline details.

### 4.6 Documentation ownership

- This design owns architecture, boundaries, decisions and the definition of acceptance gates.
- [Feature matrix](feature-matrix.md) owns stable capability IDs, tiers, mode scope and
  acceptance criteria. It is not a status report.
- [Development progress](development-progress.md) owns work items, dependencies, status and
  evidence. Each version branch maintains its own status and evidence; `master` receives a merge
  only when explicitly directed. Never copy another branch's pass record as acceptance.
- A contract change updates the design or feature matrix first, then the progress mapping.
  Per-feature temporary reports and daily logs are not added; raw evidence goes to ignored
  `artifacts/`.

## 5. Public API, Connections and Services

### 5.1 Public API surface

Target API shape (namespace and names fixed; exact overload XML documentation arrives with
implementation):

```csharp
using Kingbase.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

var options = new DbContextOptionsBuilder<AppDbContext>()
    .UseKingbase(connectionString, KingbaseCompatibilityMode.PostgreSql)
    .EnableKingbaseSchemaManagement("app")
    .Options;
```

| Member | Contract |
| --- | --- |
| `KingbaseCompatibilityMode` | Provider-owned enum with `PostgreSql`, `Oracle`, `MySql` and `SqlServer`. All four members are part of the same provider tree/package; each has its own SQL/type/DDL profile and live evidence. `Auto` is excluded. |
| `UseKingbase(DbContextOptionsBuilder, string?, KingbaseCompatibilityMode)` | Configures a connection string and explicit mode; non-generic and generic overloads. |
| `UseKingbase(DbContextOptionsBuilder, DbConnection, KingbaseCompatibilityMode)` | Configures a caller-supplied `KingbaseConnection`; non-generic and generic overloads. |
| `EnableKingbaseSchemaManagement(DbContextOptionsBuilder, string schema)` | Opts into provider-managed DDL in the named schema; non-generic and generic overloads. |
| `Database.IsKingbase()` | Returns true only when the context is configured with this provider's options extension. |

`KingbaseCompatibilityMode` is owned by `Kingbase.EntityFrameworkCore`, not a type-forward or
alias of `KingbaseConnector.KingbaseCompatibilityMode`. Consumer files that import both
namespaces must qualify the enum or use a using alias; the provider's public API has no
implicit conversion to or from the driver enum.

No provider-specific callback builder is added until there is a provider-specific option that
needs it. Standard relational options such as migrations assembly and history table name remain
available through EF Core's own builder extensions. Unsupported modes are not present in the
enum; undefined enum casts and invalid arguments fail before any connection or service use.

`UseKingbase` configuration performs no network I/O. Connection-string syntax/values are checked
by the public driver builder when the provider creates a connection, before open. The
provider does not alter caller-supplied connection objects other than consuming them through
EF's normal ownership contract.

### 5.2 Mode and connection ownership

| Input | Mode rule | Ownership/lifetime |
| --- | --- | --- |
| Connection string | Parse with `KingbaseConnectionStringBuilder`. Omitted or `Auto` is normalized to the explicit provider mode. Same explicit mode is accepted. A conflicting explicit mode fails before any connection is created. All other settings, including TLS, pooling, routing and credentials, are preserved. | The provider creates a `KingbaseConnection` through the public driver API for each EF connection lease and disposes it when EF's lease ends. |
| Supplied `KingbaseConnection` | Never rewrite the string or mode. The configured mode must be explicit and equal the provider mode; omitted/`Auto` or a conflict fails before open. A server mismatch is detected by the driver's explicit-mode check on open and surfaces without fallback. | Follows EF's `contextOwnsConnection` contract: caller-supplied is caller-owned by default; explicitly owned supplied connections are disposed by the context. The provider never disposes a connection it does not own. |
| Other `DbConnection` implementation | Rejected at configuration. No wrapper or downcast path exists. | Not owned or opened. |

`Auto` is never used to choose a model, compiled query, SQL generator or migration behavior.
The provider does not issue SQL to discover or change the server mode. It checks the configured
mode locally; the driver checks the server and reports mismatches on open.

Lifecycle rules:

- Building options, models, compiled models, migration C# files or SQL scripts does not open
  an implicit connection. Only an executing database operation opens a connection.
- Sync and async open/close, cancellation tokens and disposal follow EF's relational connection
  contracts. Driver exceptions are preserved as inner errors or translated by EF's standard
  exception semantics; the provider does not swallow failures or leak connection strings.
- Pooling, TLS, keepalive, routing, failover and credential providers are driver concerns.
  Provider tests verify that configuration is not rewritten and that no provider code opens
  sockets or stores pools.
- Failed opens and failed commands leave ownership state consistent. Cleanup failures do not
  replace the primary failure; connection reuse/retirement follows the driver contract.

### 5.3 Service registration and cache identity

`KingbaseOptionsExtension` derives from `RelationalOptionsExtension` and carries provider mode
and schema scope. Service registration uses EF's relational services builder and `TryAdd`
semantics so application/test overrides are preserved.

| Service area | Provider responsibility |
| --- | --- |
| Provider identity | `IDatabaseProvider` and `IDatabaseFacade` detection through the options extension |
| Extension identity and lifetime | Options extension info/debug output; mode changes affect service-provider and debug identity |
| Metadata | Convention set builder, relational annotation provider and validation where Kingbase semantics differ |
| Storage/query | Relational connection, type mapping source, SQL generation helper, SQL generators and translator providers where EF defaults are insufficient |
| Writes | Update SQL generation and a batch factory enforcing the default single-command contract while supporting explicit opt-in batching |
| Migrations/design | DDL generator, history repository, database creator, EF 9/10 migration lock, design-time services/model factory/configuration code generator |
| Transactions | EF's relational transaction pipeline is reused unless a proven driver/semantics mismatch requires a provider override |

Identity and cache rules:

- Service-provider identity includes the provider mode and schema scope (DDL services capture
  the scope) in addition to the base relational options.
- Model cache key preserves EF's base context-type and design-time identity and adds the
  provider mode. Schema scope is a runtime DDL option and does not reshape the query model, so
  it need not invalidate a model that remains valid for both scopes.
- Compiled-query cache identity includes mode whenever translated SQL can differ. Compiled
  models must be generated and consumed with the same provider major and mode and matching
  proxy/model options; a mode mismatch fails clearly before SQL executes.
- No mutable static provider caches, ambient service locators or credentials in cache keys.

### 5.4 Schema-management opt-in

`EnableKingbaseSchemaManagement(schema)` records one target schema for all provider-executed
DDL. The schema must be a non-empty valid identifier without NUL. Without the opt-in,
`EnsureCreated`, `CreateTables`, `Migrate`, `GenerateCreateScript` and any other provider DDL
path that executes or emits schema DDL fail before executing DDL. Runtime queries and DML do
not require the opt-in.

Before executing DDL, the provider verifies:

1. the session's current schema equals the configured schema;
2. every object the operation will create, alter or drop resolves to that schema; an entity
   with no explicit schema is treated as the configured scope, while an explicit different
   schema is rejected;
3. the migration history table resolves to the same schema.

The exact current-schema probe is a mode-specific catalog query through the public driver
command API. The schema comparison is done in managed code after a read-only query; the target
schema is never interpolated into the probe. DDL identifiers are quoted by the SQL generation
helper. Failure of the probe or mismatch aborts before any DDL command.

See [section 7](#7-schema-lifecycle-migrations-and-reverse-engineering) for the DDL contract.

## 6. Runtime Behavior Contracts

### 6.1 Model conventions and metadata

The provider uses EF Core's relational model, standard conventions and the provider convention
set only for differences that affect KingbaseES PostgreSQL-mode storage or SQL. P0 covers:

- tables, columns, primary and composite keys, foreign keys, unique constraints, check
  constraints and ordinary/composite indexes. Foreign-key database actions supported in P0 are
  `CASCADE`, `RESTRICT`, `NO ACTION` and `SET NULL`; `SET DEFAULT` and other unsupported actions
  are rejected during model validation/DDL generation rather than downgraded silently;
- one-to-many, one-to-one and many-to-many relationships (including skip navigations), owned
  types and TPH inheritance;
- `HasDefaultValue`/`HasDefaultValueSql`, identity/generated integer keys, stored computed
  columns, explicit non-nullability, comments and application-managed concurrency tokens.

The model validator rejects unsupported model shapes/facets before SQL generation. Examples
include a fixed-length or maximum-length facet that the selected store type cannot enforce,
an unknown explicit store type, an implicit rowversion without a supported representation and
object schemas outside the configured DDL scope during DDL. Silent truncation or ignoring a
configured facet is not acceptable.

TPT, TPC, entity splitting, keyless/query-only mappings, native server types and sequence-backed
generators were outside the initial P0 baseline and are delivered as promoted features
(`MOD-04`, `MOD-05`, `ADV-01`, `ADV-04`; see section 13). Implicit `xmin` row versions and
trigger execution remain unsupported.

### 6.2 Type mappings and facets

The following is the P0 PostgreSQL-mode baseline. It is not a portable type table: Oracle,
MySQL and SQL Server modes each have their own mode profile covering default store types,
parameter/literal forms, facets, DDL declarations and reader behavior. Shared code is allowed
only where the SQL, ownership and error contract are identical. Every mode profile is a design
contract to verify on its declared KingbaseES V9 profile; no server-specific syntax claim is
accepted without that verification.

| CLR type(s) | Default store type | Facet and behavior contract |
| --- | --- | --- |
| `bool` | `boolean` | Nullable via `bool?`; no implicit numeric coercion |
| `sbyte`, `byte`, `short` | `smallint` | Range checked against target and CLR bounds |
| `ushort`, `int` | `integer` | Range checked against target and CLR bounds |
| `uint`, `long` | `bigint` | Range checked against target and CLR bounds |
| `ulong` | `numeric(20,0)` | Exact integer range; never cast through a narrower signed type |
| `decimal` | `numeric` | Optional precision/scale: 1 <= precision <= 38 and 0 <= scale <= precision; exact value, no implicit rounding; out-of-profile precision/scale rejected |
| `float` | `real` | Server/PG float semantics; NaN/Infinity tests required if accepted by the declared profile |
| `double` | `double precision` | Same semantic verification as `float` |
| `string` | `text` | Maximum length selects `character varying(n)`; fixed length requires a length and selects `character(n)`; both sides use UTF-8-capable server encoding. The Unicode facet does not select a separate ASCII storage type and is not treated as data validation. Fixed-length padding behavior is tested. |
| `byte[]` | `bytea` | Exact bytes; maximum length/fixed length cannot be enforced by `bytea` and are rejected in P0 |
| `Guid` | `uuid` | Exact GUID round-trip and key/index use; length/numeric facets rejected |
| `DateOnly` | `date` | Calendar round-trip; no time zone conversion |
| `TimeOnly` | `time without time zone` | Fractional seconds precision 0-6; value outside time-of-day rejected client-side |
| `DateTime` | `timestamp without time zone` | Wall-clock value. Only `DateTimeKind.Unspecified` is accepted for this mapping; UTC/local values must be converted explicitly by the application. Readback returns Unspecified. Precision 0-6. |
| `DateTimeOffset` | `timestamp with time zone` | Represents an instant: inputs are normalized to UTC, readback has zero offset. Fractional seconds precision 0-6. No local-time interpretation. |
| `TimeSpan` | `interval` | Exact duration round-trip; fractional seconds precision 0-6 if the declared server accepts interval precision syntax, otherwise explicit precision is rejected and recorded as a limit. Negative durations supported. |

Additional rules:

- Nullable value types use the same store mapping with nullable metadata; SQL NULL is distinct
  from default/zero.
- An enum maps through EF's underlying integer type by default, or through an explicit
  string/numeric value converter. Native enum mappings require an explicit `UseKingbaseEnum`
  configuration and a pre-provisioned server type (`ADV-04`).
- Value converters compose with the provider mapping of the converted-to CLR type. A converter
  does not bypass parameter typing, NULL or range checks.
- Explicit store type names are accepted only when they resolve to a supported baseline mapping
  or an explicitly configured promoted native mapping. Unknown or incompatible store types are
  rejected in model validation rather than sent as text or guessed from a name.
- `json`/`jsonb`, one-dimensional arrays, ranges, native enums and composite/domain types are
  delivered as promoted mappings with their own contracts (`ADV-04`, section 13). Geometric,
  full-text and other unlisted native types remain unsupported.
- Parameter and literal generation for all these mappings must set an explicit type for NULL
  values and preserve exact decimal, temporal and byte representations.

### 6.3 Identifiers, parameters and literals

- Identifiers are quoted with double quotes; embedded double quotes are doubled. Schema
  qualification is `"schema"."object"`. NUL is rejected. Names are never silently truncated;
  server length limits surface as server errors.
- Provider-generated parameter names follow EF's `@pN` convention. `KingbaseParameter` binding
  uses the public parameter APIs; the driver accepts optional `@`/`:` prefixes. Tests inspect
  generated SQL and bound parameter names together, not just the SQL text.
- Values in LINQ/DML/raw parameterized APIs are bound as parameters, not interpolated into
  SQL. `FromSqlRaw` and `ExecuteSqlRaw` are explicit raw-SQL escape hatches whose strings are
  the caller's responsibility.
- Literals needed for migrations/defaults/DML use the mapping's invariant-culture literal
  generation: exact decimals, booleans, UUIDs, dates/timestamps, binary and strings with
  quotes, backslashes, newlines and non-ASCII text. Generated literals must not depend on a
  mutable session setting; the required server/session assumption is verified on live
  conformance tests or the unsupported setting is rejected.
- PostgreSQL and MySQL modes generate string literals in `E'...'` escape-string form (single
  quotes doubled, backslashes doubled), so literal backslashes are independent of
  `standard_conforming_strings` / `NO_BACKSLASH_ESCAPES`; other modes quote plain standard
  literals with doubled quotes. Live evidence records the tested driver build per branch.
- Parameter and type mapping for NULL sets the driver type/`DataTypeName` where `DbType` alone
  cannot identify the store type. Untyped null parameters are not sent.
- Sensitive values are not added to provider logs, exception messages or cache keys. EF's own
  sensitive-data logging switch remains the application's choice.

### 6.4 Query translation scope

The provider extends EF Core's relational query pipeline and generates SQL through a
Kingbase-aware query SQL generator. It reuses EF relational translation where the emitted SQL
and semantics match, and adds translators where they do not.

P0 query contract:

- Projection, filtering, boolean logic, arithmetic/comparison, nullable values, `CASE`,
  `COALESCE`, primitive conversions, `Any`/`All`, subqueries, inner/left/cross joins, grouping
  and aggregates, set operations, ordering, `Distinct`, `Skip`/`Take`, offset-only paging,
  empty pages and the function baseline in [section 6.5](#65-function-translation-baseline).
- `Include`/`ThenInclude` for tracked and no-tracking queries, relationship fixup, identity
  resolution and `AsSplitQuery` with the same result shape as EF's relational contract.
- Raw SQL APIs: `FromSqlRaw`, `FromSqlInterpolated`, `SqlQueryRaw`, `SqlQuery`,
  `ExecuteSqlRaw` and `ExecuteSqlInterpolated` (name availability is verified per EF branch).
  Composition over `FromSql` is supported only when the EF version's composability rules are
  met.
- Global query filters (one per entity on EF 8/9) and `IgnoreQueryFilters`. EF 10 adds named
  filters and selective disabling (`QRY-08`, delivered on the EF Core 10 branch only).
- Null comparisons follow EF's null-semantics pipeline unless a verified Kingbase difference
  requires explicit compensation. SQL `= NULL` is never treated as matching.
- Only EF-permitted top-level client projection is client-evaluated. A method or shape that
  cannot be translated throws EF's standard translation exception; no hidden client-side query
  loop or table scan is introduced.

Primitive collection parameters are version-specific:

- P0 supports `Contains` over local primitive collections without requiring native array
  mappings. Each branch selects and verifies the supported EF collection-translation behavior
  so generated SQL uses constants/scalar `IN` parameters as intended for that version.
- If an explicit option or API (for example a forced single-parameter collection mode on EF 9/10)
  would require an array-typed parameter, the provider rejects it clearly. Native array mappings
  are a separate explicit feature (`ADV-04`, delivered in section 13); collection `Contains`
  remains scalar/`IN`-based.
- Empty, duplicate and NULL-containing collections get dedicated SQL and live tests.

### 6.5 Function translation baseline

The provider translates only the following methods/overloads, and only where the generated SQL
matches .NET semantics for every tested input (especially NULL, precision/rounding and
culture). Each advertised overload has SQL-shape and live semantic evidence; an unlisted
overload or a shape whose semantics cannot be reproduced fails with EF's standard translation
error.

| Area | Supported methods/operators |
| --- | --- |
| Strings | `Length`, `Contains(string)`, `StartsWith(string)`, `EndsWith(string)`, `ToUpper()`, `ToLower()`, `Trim()`, `TrimStart()`, `TrimEnd()`, `Substring(int)` / `Substring(int, int)`, `Replace(string, string)`, `IndexOf(string)`, `string.IsNullOrEmpty(string)`, `EF.Functions.Like` |
| Math | `Math.Abs`, `Ceiling`, `Floor`, `Truncate`, `Pow`, `Sqrt`, and single-argument `Math.Round(decimal)` / `decimal.Round(decimal)` with midpoint-to-even handling; other `Round` overloads are not advertised |
| Date/time | `Year`, `Month`, `Day`, `Hour`, `Minute`, `Second` for mapped `DateTime`/`DateTimeOffset`/`DateOnly`/`TimeOnly`; `AddYears`/`AddMonths` for `DateTime`/`DateTimeOffset`/`DateOnly`; `AddDays` for `DateTime`/`DateTimeOffset`/`DateOnly`; `AddHours`/`AddMinutes` for `DateTime`/`DateTimeOffset`/`TimeOnly`; `AddSeconds` for `DateTime`/`DateTimeOffset` |

Details:

- Only listed overloads are candidates. Culture-sensitive or comparison-option overloads are
  supported only when the generated server expression is proven equivalent on the declared
  profile; otherwise they fail translation.
- String matching uses the server's collation/case semantics. The provider does not emulate
  .NET culture or ordinal comparison in memory. LIKE wildcard escaping is generated and tested.
- KingbaseES V9 Oracle compatibility mode collapses every empty string expression to NULL.
  The provider therefore leaves `Trim`, `TrimStart`, `TrimEnd`, `Replace` and both `Substring`
  overloads untranslated in Oracle mode (they can produce `""` in .NET but would silently
  become NULL in server SQL). SQL predicates using them raise EF's standard translation error;
  EF's permitted top-level client projection is not a server translation. The Oracle advertised
  list is `Length`, `Contains`, `StartsWith`, `EndsWith`, `ToUpper`, `ToLower`,
  `IndexOf(string)`, `string.IsNullOrEmpty` and `EF.Functions.Like`.
- KingbaseES V9 SQL Server compatibility mode ignores trailing spaces in string equality and
  `LEN` trims them, while SQL predicates must follow .NET string semantics. The provider uses
  `CHAR_LENGTH` (which counts trailing spaces in this mode) for length, suffix and
  `IsNullOrEmpty`, and guards generated string equality/inequality with a `CHAR_LENGTH`
  comparison so inputs such as `"a"` and `"a "` remain distinct. Live tests cover these
  comparisons and string functions.
- Rounding must account for .NET midpoint modes and the difference between floating-point and
  numeric server operations. A method whose .NET rounding contract cannot be reproduced is not
  advertised.
- Date/time additions are tested for month-end, leap years, fractional seconds, negative
  durations and overflow. `DateTime.Kind`/UTC rules from section 6.2 apply to parameters and
  materialized results.
- Provider `EF.Functions` extensions are `KingbaseLeft`, `KingbaseSplitPart` and
  `KingbaseConcatWs` (delivered with `HasDbFunction` under `ADV-07`); other extensions are not
  provided.
- Binary SQL literals use each mode's hex syntax (`decode(...,'hex')`, `hextoraw(...)`, `X'...'`,
  `0x...`). Non-finite `float`/`double` SQL literals (defaults/seed data) are emitted only in
  `PostgreSql` mode; the other modes reject them before SQL.

### 6.6 Writes, generated values and concurrency

- `SaveChanges` uses EF's modification-command and execution pipeline. Each command runs on the
  EF-owned connection and current transaction in EF's dependency order.
- Inserts support explicit keys, integer identity keys, default-only inserts, defaults and
  stored computed columns. Generated keys/defaults/computed values are read back through the
  same command/connection/transaction, preferably `INSERT ... RETURNING`. If the declared
  server build requires the documented fallback, it uses a follow-up read on the same
  connection and transaction, never a new connection or a global `lastval()` assumption.
- Stored computed-column DDL is not supported by the declared KingbaseES V9 SQL Server
  compatibility profile (AS/PERSISTED and GENERATED forms fail with SQLSTATE 42601). In
  `SqlServer` mode the provider rejects computed columns before any DDL in model validation,
  script generation and `EnsureCreated`; it does not emulate them with client-side maintenance
  or triggers. Other modes execute stored computed columns live.
- Updates and deletes use original values in predicates. A concurrency token is part of the
  `WHERE` predicate; zero affected rows or a concurrency mismatch produces EF's standard
  `DbUpdateConcurrencyException`. Supported tokens are explicitly configured application
  columns; implicit `xmin`/rowversion mapping is not supported. All four modes support tracked
  update/delete `RETURNING 1`; non-tracked migration data commands stay plain so idempotent
  `DO` blocks execute.
- Relationship ordering, key propagation, orphan deletes and graph fixup follow EF's base
  contracts. Failures preserve the driver exception as the inner error, populate EF entries
  where applicable and roll back when EF owns the transaction. A single-command save may not
  open a transaction, matching EF semantics.
- The default is one modification command per batch. `EnableKingbaseBatching(maxBatchSize)`
  opts into 2..1000 commands per batch (`UPD-05`) and rejects out-of-range values; batches
  preserve readback, concurrency checks and rollback on failure. No multi-row `INSERT`
  rewriting into a single statement is performed.
- `ExecuteUpdate`/`ExecuteDelete` use the setter API available on the branch (expression-tree
  setters on EF 8/9, lambda/action construction on EF 10, subject to official API verification).
  They execute one set-based DML statement, return the affected count and do not track or
  implicitly wrap the call in a transaction. Unsupported join/collection shapes fail with the
  standard translation error.

### 6.7 Transactions, savepoints, cancellation and retry

- Local explicit and implicit transactions use the driver's native transactions through EF's
  relational transaction pipeline. `BeginTransaction`, `Commit`, `Rollback`, disposal and
  `UseTransaction` follow EF's contracts; an uncommitted disposed transaction rolls back.
- `UseTransaction` accepts a driver `KingbaseTransaction` belonging to the same connection.
  Disposed, foreign, wrong-connection or otherwise invalid transactions fail before execution.
- Savepoints (`Save`, `RollbackTo`, `Release` as exposed by the driver and EF) are supported.
  EF nested transaction/savepoint behavior is verified with partial rollback followed by
  continued work.
- Isolation levels are passed to the driver; the declared profile records which levels are
  accepted. An unsupported level surfaces an error and is never silently upgraded.
- Cancellation tokens flow to open/execute/commit/rollback paths that accept them. On
  cancellation or an unknown-outcome failure, the provider does not replay SQL, and reports
  the driver's outcome rather than claiming commit/rollback success. Cleanup preserves the
  primary failure; connection reuse or retirement follows the driver's state.
- Default execution does not retry. `EnableKingbaseRetryOnFailure(maxRetryCount, maxRetryDelay)`
  opts into retries (`TXN-04`) for SQLSTATE `40001`/`40P01` only, within configured
  attempts/delay; cancellation, connection loss (`08006`), other SQLSTATEs, timeouts, unknown
  commit outcomes and DDL/migrations/locking never retry.
- Single-resource ambient `TransactionScope` enlistment is delivered through the driver
  (`TXN-05`). Distributed transactions and two-phase commit are outside the provider design.

### 6.8 Diagnostics, logging and interceptors

- The provider uses EF Core's standard relational command execution, logging and diagnostics
  pipeline. It does not register a replacement logger or execute application commands outside
  that pipeline in a way that skips EF interceptors.
- EF 8/9/10 command, connection, transaction, SaveChanges and materialization interceptors (where
  the branch exposes them) receive the standard notifications. An interceptor may inspect,
  suppress or modify a command/change according to EF's contract; provider tests cover at least
  one command interceptor, one SaveChanges interceptor and error logging. Interceptor failure or
  cancellation must not corrupt connection/transaction ownership.
- Command logs contain provider-generated SQL, parameters and query tags according to EF's
  logging configuration. `SensitiveDataLoggingEnabled` remains the application's switch; the
  provider adds no connection-string, password or secret value to its log messages, exception
  text or diagnostic tags. Driver-generated messages remain subject to the driver's own
  redaction behavior.
- `TagWith` on LINQ queries is emitted as SQL comments/tags by the SQL generator and preserved in
  logs/tests. It does not change SQL semantics. Raw SQL error logs preserve EF's parameter
  handling and never cause the provider to re-execute or rewrite caller SQL.
- Provider-specific `ActivitySource`, `EventSource`, `Meter` or custom diagnostics events are not
  added in P0 (`DIA-01`); the driver's diagnostics and EF's `DiagnosticSource` events are
  consumed through their existing public contracts by applications. A future provider-specific
  event surface requires a separate design decision.

## 7. Schema Lifecycle, Migrations and Reverse Engineering

### 7.1 Schema ownership and DDL safety

DDL means any operation that creates, alters, renames or drops a table/index/constraint/sequence
object or emits schema DDL from the model. Provider DDL is limited to the opted-in schema:

- The provider emits no `CREATE/DROP DATABASE`, `CREATE/DROP SCHEMA` or user/role management.
- `EnsureDeleted` is rejected with `NotSupportedException` before any DDL. Dropping a database
  or schema is not a provider feature. Removing tables through a migration's `Down` or
  dropping provider-owned objects requires the same schema guard.
- Model objects with an explicit schema different from the opt-in scope cause DDL APIs to fail
  before the first command. Unqualified entities are placed in the opt-in schema for DDL.
- The current-schema probe and model-scope validation complete before any mutating command.
  Unsupported migration operations fail while generating commands, before execution starts.
- DDL uses the mode's type mappings, identifier/literal rules, comments, defaults, identity,
  computed-column and constraint SQL. Undefined behavior is a failing test, not a best guess.

### 7.2 `EnsureCreated`, `CreateTables`, scripts and existence checks

- `EnsureCreated`, `CreateTables` and `GenerateCreateScript` require the schema opt-in and
  operate only on the mapped model within that scope. `EnsureCreated` creates mapped tables
  and inserts `HasData` rows according to EF's contract; it does not create a migrations
  history table. If the database is absent or the opted-in schema does not already exist,
  DDL execution fails before the first table command; it never creates the database or schema
  as a side effect.
- `GenerateCreateScript` is deterministic for the same model/options and does not open a
  connection for ordinary model DDL. It uses the same generator and guards as execution.
- `EnsureDeleted` throws `NotSupportedException` and executes no DDL. `CanConnect` and
  existence checks are read-only; they do not create objects, and they do not turn a permission
  or network failure into a successful "schema missing" result. Only the provider's supported
  database-existence interpretation is claimed and tested.
- The provider's database creator does not provision the target database or schema. Operators provide an
  authorized database and schema before live schema tests or deployment.

### 7.3 Migrations SQL, history and execution

- `IMigrationsSqlGenerator` implements SQL for the supported operation set:
  - tables: `CreateTable`, `DropTable`, `RenameTable`;
  - columns: `AddColumn`, `DropColumn`, `RenameColumn` and `AlterColumn` for store type/facets
    covered by section 6.2, nullability, default set/drop and column comments. Identity or
    computed-column changes are accepted only when EF expresses them with operations in this
    supported set and the resulting SQL is tested; otherwise generation rejects them;
  - keys/constraints: `AddPrimaryKey`, `DropPrimaryKey`, `AddForeignKeyConstraint`,
    `DropForeignKeyConstraint`, `AddUniqueConstraint`, `DropUniqueConstraint`,
    `AddCheckConstraint`, `DropCheckConstraint`;
  - indexes: `CreateIndex`, `DropIndex`, `RenameIndex` for the supported ordinary/composite/unique
    index set;
  - data: `InsertData`, `UpdateData`, `DeleteData` for `HasData`, using mapping-owned literals;
  - user-authored raw SQL (`migrationBuilder.Sql(...)` / `SqlOperation`) emitted verbatim.

  Any other EF migration operation fails with `NotSupportedException` during command
  generation before the migration executor can run a partial set of DDL commands. This
  applies to schema-creation operations, unsupported sequence/identity alterations and any
  operation for which the generator lacks tested SQL.
- **Raw SQL is an explicit escape hatch.** `migrationBuilder.Sql(...)` text is emitted verbatim
  and is not parsed or validated for target schema scope by the provider. The schema guard
  protects provider-generated operations; a migration author who writes raw DDL is responsible
  for targeting the authorized schema. Tests assert verbatim pass-through and document this
  boundary so the guard is not falsely described as inspecting arbitrary SQL.
- Migration scripts target only the schema scope. Idempotent scripts (if selected through EF's
  script options) guard history/objects with the same semantics as live migration; generated
  SQL and live application use the same generator. Down migrations restore the prior tested
  schema shape, not a partial approximation.
- `IHistoryRepository` uses `__EFMigrationsHistory` in the schema scope, or an EF-configured
  history table name in the same schema. A history-table schema different from the scope is
  rejected. History rows are written only after the corresponding migration commands succeed.
- `Migrate`/`MigrateAsync` use EF's migrator over provider commands. They validate scope and
  model state, run pending migrations in order and leave a consistent history on success or
  failure. EF 9/10 pending-model-changes protection stays enabled and is tested; EF 8 has no
  such universal check.
- On EF 9/10 the provider implements `IMigrationsDatabaseLock` using a session-scoped server
  lock acquired on the migration connection through public SQL. Only one provider migrator
  may hold it; a competing migrator waits or fails without overlapping DDL, and the lock is
  released on success, rollback, failure or connection close/cancellation. If the declared
  profile cannot supply the lock primitive, migrations fail rather than run unlocked.
- EF 8 has no `IMigrationsDatabaseLock`. Concurrent migration execution is unsupported on
  that line; deployments must serialize migrators externally. This limitation is documented
  and tested only as the documented single-runner contract.
- Migrations and DDL are not automatically retried (`TXN-03`).
- Migration bundles (`dotnet ef migrations bundle` and standalone bundle execution) are
  delivered (`MIG-04`): each branch generates and executes bundles with the packed provider in
  all four modes. EF Core 8 bundle generation requires a separate startup project (the EF 8
  design-time host locks the target assembly); EF Core 10 generates and applies bundles directly.

### 7.4 Seeding and migration lock boundary

`HasData` is applied through the migration data operations or `EnsureCreated`. Runtime seeding
callbacks (`UseSeeding`/`UseAsyncSeeding`) are delivered on EF 9/10 (`MIG-03`); EF Core 8 has
no equivalent API (`N/A`). EF 9/10 pending-model protection remains enabled.

### 7.5 Reverse engineering and design-time tooling

- `IDatabaseModelFactory` reads public `KingbaseConnection.GetSchema` collections and/or
  read-only catalog queries executed through public `KingbaseCommand` APIs. It must not use
  reflection over driver internals, internal type registries or provider-specific private
  fields.
- Reverse engineering maps tables, columns, primary keys, foreign keys, unique constraints,
  ordinary indexes, identity/serial generation and observable default/computed metadata.
  Unsupported column types are reported through EF's scaffolding operation reporter and
  skipped or explicitly represented; no guessed CLR type is produced. Advanced reverse
  engineering (`ADV-03`) also reads views as keyless `DatabaseView`, sequences and
  representable filtered/descending indexes, records check constraints and non-default FK
  `ON UPDATE` metadata with warnings, and skips expression indexes with a warning rather than
  guessing. Native type mappings are delivered under `ADV-04`.
- `dotnet ef dbcontext scaffold` requires the scaffold connection string to carry an explicit
  `Compatibility Mode=PostgreSql|Oracle|MySql|SqlServer`. Missing or `Auto` mode fails with an
  actionable message because scaffold output and runtime code generation need a fixed mode.
  Generated code calls `UseKingbase(..., KingbaseCompatibilityMode.X)` for the configured mode;
  it does not silently select a mode.
- Design-time services (`IDesignTimeServices`) register the database model factory, provider
  configuration code generator and any TypeScript/C# templates needed by the branch. The
  provider's Design package reference is compile-time only; users install the matching
  `Microsoft.EntityFrameworkCore.Design` package for migrations/scaffolding.
- Tooling acceptance runs real `dotnet ef migrations add`, `dotnet ef migrations script`,
  `dotnet ef database update` and `dotnet ef dbcontext scaffold` through the standalone
  ToolingConsumer using the packed provider package.

## 8. Version Lines: EF Core 8, 9 and 10

### 8.1 Branch matrix

| EF major | Branch | TFM | `LangVersion` | EF dependency range | Provider dependency | First version |
| --- | --- | --- | --- | --- | --- | --- |
| 8 | `efcore/8.0` | `net8.0` | `12.0` | `[8.0.0,9.0.0)` | Direct exact pin in `Directory.Packages.props` | `8.0.0` |
| 9 | `efcore/9.0` | `net9.0` | `13.0` | `[9.0.0,10.0.0)` | Direct exact pin in `Directory.Packages.props` | `9.0.0` |
| 10 | `efcore/10.0` | `net10.0` | `latest` | `[10.0.0,11.0.0)` | Direct exact pin in `Directory.Packages.props` | `10.0.0` |

The first package version matches the EF major and starts at `.0.0`; fixes advance the provider
patch/minor within that major. Package assets contain only the branch's matching TFM. No
provider package has a `netstandard` or multi-EF asset.

The build SDK is not part of the package contract: all branches build with an installed .NET 10
SDK (`.slnx` support; `global.json` selects Microsoft.Testing.Platform without pinning an SDK version), while tests execute on the branch's target runtime (`net8.0` for EF 8,
`net9.0` for EF 9, `net10.0` for EF 10). Installing only the oldest SDK on an older branch is
not a supported build setup.

### 8.2 Version-local API differences

The following differences were observed in the reference provider and must be revalidated
against each target EF major's official APIs and the selected patch before porting:

| Area | EF Core 8 | EF Core 9 | EF Core 10 |
| --- | --- | --- | --- |
| Query filters | One global filter per entity; `IgnoreQueryFilters` disables it | Same base query-filter behavior as EF 8; named filters `QRY-08` are N/A | Named filters with selective/all disabling and current-context parameter refresh (`QRY-08`, delivered on EF 10 only) |
| Primitive collection parameters | Version-specific parameter dictionary/translation APIs; test the selected 8.x patch | `EF.Constant`/`EF.Parameter` and collection translation modes; verify signatures | EF 10 parameter-processing/caching pipeline and collection options; do not assume EF 9 signatures |
| Bulk DML setters | Expression-tree setters | Expression-tree setters | Lambda/action setters (`ExecuteUpdate`/`ExecuteDelete` construction differs) |
| Seeding and migration locks | No `UseSeeding`/`UseAsyncSeeding` and no `IMigrationsDatabaseLock`; serialized-migration/`HasData` contract (`MIG-03` N/A) | Seeding callbacks and `IMigrationsDatabaseLock` delivered | Same interfaces as 9; delivered |
| Compiled queries / AOT | Out of scope; explicitly not supported | Experimental in EF; explicitly not delivered (`QRY-09` excluded) | Experimental in EF; explicitly not delivered (`QRY-09` excluded) |
| EF internals | Version-local; no shared source across branches | Version-local; independent registration and translator signatures | Version-local; independent registration and translator signatures |

All three version lines are delivered on their own branches. Each branch's acceptance uses its
own complete test/evidence set; a port preserves applicable behavior and explicit limitations
instead of copying code or evidence between branches.

### 8.3 Porting workflow

1. Create the version branch from the approved baseline and set the branch's TFM,
   `LangVersion`, package version and bounded EF dependency range.
2. Adapt options/service registration, query and update SQL generators, migrations, design
   services and test projects to that major's real extension points.
3. Run that branch's unit/functional/specification/package/tooling/live gates as applicable.
   Record port-specific deviations and test selections on the branch.
4. Update only that branch's feature/progress evidence. A fix from another branch is cherry-
   picked or reimplemented deliberately with its own regression test.

**EF Core 8 branch scope and observed port differences (2026-12-24).** The `efcore/8.0`
branch is self-contained with TFM `net8.0`, `LangVersion` `12.0`, EF dependency range
`[8.0.0,9.0.0)` and package version `8.0.1`; its active delivery scope is the 41 P0 rows plus
the 13 branch-applicable promoted P1/P2 rows across all four modes (`QRY-08` and `MIG-03` are
N/A on EF8 because those APIs are absent; `QRY-09` native AOT and precompiled queries are
explicitly excluded on all branches as experimental by user decision 2026-12-24). EF Core
8-specific port observations and the P1/P2 audit results:

- Named query filters (`HasQueryFilter(name, ...)`, `IgnoreQueryFilters(names)`) are EF 10
  APIs and are not available; EF 8 uses the single-filter contract (QRY-08 is EF 10-only).
- EF 8 has no precompiled-query hooks. NativeAOT/trimming and precompiled queries remain
  experimental in EF Core and are explicitly not supported on all branches; `QRY-09` is
  excluded, no sample is shipped and the EF9/EF10 precompiled context/factory overrides do
  not exist here.
- EF 8 has no `IMigrationsDatabaseLock`, `LockReleaseBehavior`, `MigrationExecutionState` or
  migration command lock path. `KingbaseMigrationDatabaseLock` and the history lock overrides
  are removed; EF 8 migrations require external serialization and EF 8 has no pending-model
  protection. EF 8 `ValueGeneratorSelector` exposes `Create(IProperty, ITypeBase)` rather than
  `TryCreate`, and `MigrationCommandExecutor` exposes the two-argument `ExecuteNonQuery`/
  `ExecuteNonQueryAsync` methods.
- EF 8 `HistoryRepository` has no `LockReleaseBehavior` or database-lock APIs; the provider
  keeps schema-guarded history scripts, idempotent history guards and explicit history names.
- EF 8 does not expose `EF.Parameter`. Library collection `Contains` expands non-empty,
  duplicate, NULL-containing and local collections to scalar SQL without native arrays; an
  empty inline collection is rejected by EF 8 with its standard translation error rather than
  emitting native array SQL. The provider's `KingbaseAnnotationProvider` selects the mapping
  property carrying the identity annotation rather than the first shared-table mapping so
  owned/table-sharing models still emit identity DDL.
- EF 8 `RelationalCommand`/`GetColumnType` and math translator expression typing are adapted
  locally (explicit `SqlExpression` common type) and EF8 tests execute on the `net8.0` runtime;
  expression trees reject optional-argument helper calls, so tests use explicit constructors.
- EF 8 promoted P1/P2 audit: `MOD-04`, `MOD-05`, `UPD-05`, `TXN-04`, `TXN-05`, `MIG-04`,
  `ADV-01`, `ADV-02` (proxies + compiled models), `ADV-03`, `ADV-04`, `ADV-05`, `ADV-06` and
  `ADV-07` compile against EF8 without new provider source overrides and pass branch-local
  functional/live/manual evidence in all four modes. `MIG-03` (`UseSeeding`/`UseAsyncSeeding`)
  and `QRY-08` (named filters) are N/A because their APIs do not exist on EF8. `QRY-09`
  (NativeAOT/trimming and precompiled queries) is explicitly not supported on all branches as
  experimental by user decision 2026-12-24; EF8 also has no such hooks or sample. EF8 compiled models are generated with
  `dotnet ef dbcontext optimize` and reject mode mismatch before connection; migration bundles
  use a separate startup project with `dotnet ef migrations bundle` because EF 8.0.0 CLI's
  design-time host loads the target startup assembly (documented tooling limitation, not a
  provider change).

### 8.4 Delivery order and rationale

The delivery order is **EF Core 10 (`net10.0`) -> EF Core 9 (`net9.0`) -> EF Core 8
(`net8.0`)**; all three lines are now delivered on their own branches.

- EF Core 10 is the current baseline line and uses the newest SDK/tooling and extension points.
  Building it first avoids making the lead implementation depend on APIs that Microsoft has
  already retired in the newest line and gives the project a current, actively targetable
  package first.
- EF Core 9 is ported next because its relational APIs, seeding/locking hooks and bulk-DML
  shape are closer to EF Core 10. EF Core 8 is ported last and carries the largest set of
  deliberate API/behavior adaptations (no migration lock or seeding callbacks, older
  collection/update APIs).
- "Port" means reimplementing the same feature contract against that branch's real APIs and
  gathering branch-specific evidence. It does not mean deleting EF 10 features until the code
  compiles on 9/8, and it does not permit sharing compiled EF 10 artifacts.
- After the EF 10 vertical slice (M1), thin EF 9 and EF 8 vertical-slice spikes should run
  early to expose extension-point differences while the EF 10 baseline is still easy to
  change. These spikes do not count as branch acceptance; M4 still requires each older
  branch's full P0 evidence.
- If business priority shifts the first deployment to EF Core 8 or 9, the dependency order can
  be changed by updating decision D9: run that branch's port immediately after the EF 10
  vertical slice and release it first. The feature IDs, branch policy and per-branch
  acceptance gates do not change. Do not start that branch by copying EF 10 status or
  evidence.

## 9. Compatibility-Mode Support (all modes in the same provider)

### 9.1 Mode gate

All four concrete modes are exposed in the public enum and are developed together in the same
provider tree/package. A mode's P0 acceptance is complete only after all items below are complete
for that mode:

1. Driver public APIs and the declared server profile support the mode without private access,
   protocol work or bypasses.
2. The mode's SQL/type/DDL/null/identifier-literal/error behavior is designed and its mapping
   table is verified on the declared profile.
3. Every P0 feature row has a mode-specific applicability decision and acceptance evidence;
   mode-specific unsupported capabilities fail clearly rather than using PostgreSQL fallbacks.
4. A dedicated live profile and test schema ownership are available; client, EF, provider,
   driver and server build identities are recorded.
5. Package, README, feature matrix and branch progress are updated before release.

Mode support is never inferred from the driver, from another mode, or from another EF branch's
evidence. Implementations may land incrementally, but the first release requires all four mode
gates; an unfinished mode must reject unsupported requests clearly rather than falling back to
PostgreSQL behavior.

### 9.2 Oracle, MySQL and SQL Server modes

- **Oracle mode (P0, `MODE-01`):** evaluate Oracle-style quoting/case, type names and mappings
  on Kingbase (for example numeric/text/temporal types), NULL/empty-string semantics,
  pagination, generated-value readback, sequences/identity, DDL/migration locking and
  function translations. These are verification items, not assumed capabilities. The declared
  V9 Oracle-mode profile represents empty strings as NULL (a required text column rejects an
  empty value with SQLSTATE 23502, and `TRIM('   ')`/`SUBSTR('abc',1,0)` return NULL), so
  string-returning transforms that can produce an empty result are not advertised in Oracle
  mode and fail translation in SQL predicates instead of returning NULL.
- **MySQL mode (P0, `MODE-02`):** requires the same independent gate and is scheduled with the
  rest of P0 in the same provider tree.
- **SQL Server mode (P0, `MODE-03`):** requires the same independent gate. On the declared V9
  profile, string equality/ordering ignores trailing spaces and `LEN` trims them; the provider
  compensates with `CHAR_LENGTH`-based length and equality SQL as described in §6.5. Stored
  computed-column DDL is unavailable on the declared server profile (probed `AS`, `PERSISTED`,
  `STORED`, `VIRTUAL` and `GENERATED ... AS` forms all fail with SQLSTATE 42601); computed
  columns are rejected before DDL rather than emulated or inherited from another mode.
- All modes use `KingbaseConnector`'s PG-wire transport, but protocol equality is not SQL
  dialect equivalence. Provider SQL generation and validation must still be mode-specific.

## 10. Testing and Acceptance Strategy

### 10.1 Test layers

| Layer | Project | Purpose and evidence boundary |
| --- | --- | --- |
| Unit | `Kingbase.EntityFrameworkCore.UnitTests` | Options validation, mode normalization, cache identity, type mappings, literal/parameter generation, SQL fragment/DDL assertions and negative model validation; no server required |
| Functional relational | `Kingbase.EntityFrameworkCore.FunctionalTests` | Model building, query SQL shape, update command shape, migration command generation, script generation, service-graph execution and reader materialization with controlled test commands; offline tests prove shape, not server behavior |
| Official specification | `Kingbase.EntityFrameworkCore.SpecificationTests` | Selected official `Microsoft.EntityFrameworkCore.Relational.Specification.Tests` families matched to the branch EF version; record selected classes and justified skips. Offline model-building tests do not establish runtime support. |
| Package consumer | `Kingbase.EntityFrameworkCore.PackageConsumer` | Standalone project restores the packed provider nupkg from a local feed plus public NuGet dependencies only, verifies package metadata/assets and runs an offline smoke check of options, query SQL and create-script shape. No provider `ProjectReference`, database connection or CRUD. |
| Tooling consumer | `Kingbase.EntityFrameworkCore.ToolingConsumer` | Standalone project runs `dotnet ef migrations add/script/database update` and `dbcontext scaffold` against the packed provider package. |
| Live | `Kingbase.EntityFrameworkCore.LiveTests` | Opt-in, real KingbaseES V9 server tests across all four explicit compatibility modes for capabilities whose semantics depend on the server. Not in the default solution. |
| Manual samples | `samples/KingbaseProviderFeatureProbe`, `samples/KingbaseProviderValidation` | Standalone manual end-to-end probes with rich entity/types scenarios and real `dotnet ef` migration generation/apply/rollback flows. Not in the default solution or CI; verify current branch flows and are not a substitute for feature/live/package/tooling gates. |

### 10.2 Live database acceptance

- Live tests are enabled only by an explicit environment switch (`KINGBASE_RUN_LIVE_TESTS=1` on
  the implementation) and load connection strings from .NET User Secrets ID
  `Kingbase.EntityFrameworkCore.LiveTests`, keys `ConnectionStrings:Kingbase<Mode>` for the four
  P0 mode profiles. Connection strings include the matching explicit `Compatibility Mode=<Mode>`;
  credentials and full strings never appear in tracked files or logs.
- Each run records an environment fingerprint: branch/revision, provider/EF/driver versions,
  client TFM/runtime, OS, server version/build, compatibility mode, TLS profile and the
  authorized database/schema scope. Missing infrastructure is recorded as unverified, never
  as a pass.
- Tests operate only on objects they create inside a pre-provisioned schema authorized for
  that run. They use unique test-owned names and clean up only those objects. The provider and
  its tests do not create or drop databases/schemas/users as a test convenience.
- The live baseline covers: options and ownership including supplied connection modes;
  every MAP type/facet and NULL boundary; query constructs/functions/null semantics;
  insert/update/delete, generated-value readback, concurrency and rollback; transactions,
  savepoints and isolation; schema guard, EnsureCreated/CreateTables/CreateScript;
  migrations up/down/idempotent application and lock behavior; scaffold model/CLI; and the
  chosen package/tooling consumer smoke tests.
- The driver must be the exact `KingbaseConnector` version pinned in
  `Directory.Packages.props` (direct reference, not a range). If a driver defect blocks a
  test, record it with the failing public API and server evidence; do not work around it
  through private driver APIs or a different driver.

### 10.3 Package and tooling consumers

- `PackageConsumer` restores from `artifacts/release` (or the candidate feed) with the expected
  package version and publishes only the local feed for the provider package; all other
  dependencies come from public NuGet. It asserts package ID/version, only the branch TFM asset,
  dependency ranges (EF and driver), the `Microsoft.Extensions.Caching.Memory` `8.0.1` security
  floor, README presence and absence of unexpected internal files.
  It then executes a minimal provider flow and reports failures via a non-zero exit code.
- The non-tag CI branch run may use validation package versions; the stable-tag gate runs the
  consumer against the exact candidate version. A successful pack alone is not consumer proof.
- The tooling consumer runs from a clean isolated working directory with the matching EF design
  tooling, uses only the packed provider and public dependencies, and compiles the generated
  context/migration code.

### 10.4 CI/CD verification

- `.github/workflows/ci-cd.yml` follows the `efcore.oceanbase` CI/CD model: pushes and pull
  requests to `master`/`efcore/**` plus `workflow_dispatch` trigger verification; the `dev`
  branch is excluded and only a matching stable tag publishes.
- Every verify job installs the .NET 8/9/10 toolchains (with .NET 10 SDK for `.slnx`) and
  Python 3.12, pins `KingbasePackagePrefix=Sharp` and `NuGetAuditMode=all`, and runs Release
  solution tests serially. Non-tag runs resolve the manifest `Version` and pack a validation
  version `<Version>-ci.<run_number>.<run_attempt>`; tag runs use the stable manifest version.
  Every run verifies package id/version/TFM/dependencies/README and the 40-character git source
  revision recorded in nuspec metadata, and runs the Python verifier self-tests.
- A stable release tag must be `v<major>.<minor>.<patch>`, match the manifest version, and
  point to a commit that is an ancestor of `origin/efcore/<major>.0`. `eng/verify_release.py`
  enforces the tag/version/branch/ancestry contract; `eng/verify_package.py --version ...
  --source-revision ...` enforces package identity and provenance. The Windows-only tag verify
  run also restores and executes the isolated `PackageConsumer` against the candidate package
  in `artifacts/release` with an isolated restore cache, then uploads the verified `.nupkg` as
  the `nuget-package` artifact. `ToolingConsumer` remains a separate local tooling gate.
- The tag-gated `publish` job runs on Ubuntu after `verify`, downloads the single verified
  artifact, obtains a short-lived key through `NuGet/login@v1` (OIDC) and pushes to NuGet.org.
  The NuGet Trusted Publishing policy must authorize repository `cocosip/efcore.kingbase`,
  workflow `ci-cd.yml`, owner `virtual` and package `Sharp.Kingbase.EntityFrameworkCore`.
  Local build/test/pack success neither executes hosted CI nor authorizes push, tag or publish.
- Live tests, live tooling and manual samples stay opt-in outside ordinary CI; they require
  authorized database credentials/environment and are recorded separately in the
  [progress tracker](development-progress.md). P0 branch runs must not depend on live servers or
  credentials. Any workflow status is evidence only for the OS/TFM/commit it ran on.

## 11. Delivery Sequence and Risks

### 11.1 Milestones

The detailed work breakdown, dependencies, status and evidence live in the
[development progress](development-progress.md) document.

| Milestone | Outcome | Exit condition |
| --- | --- | --- |
| M0 | Design and feature baseline | This design, feature matrix and initial progress plan reviewed; proposed decisions/prerequisites resolved |
| M1 | EF 10 scaffold and vertical slice | On `efcore/10.0`: Release build, options/connection basic flow and a live PostgreSQL-mode CRUD/readback smoke pass with offline SQL assertions |
| M2 | EF 10 P0 implementation and offline verification | Every P0 feature implemented for EF 10 with its required offline unit/relational/SQL/script/specification evidence and documented limits; live-required acceptance remains pending where applicable |
| M3 | EF 10 live, tooling, package and CI acceptance | Every declared EF 10 feature acceptance criterion (41 P0 + 15 applicable promoted P1/P2; `QRY-09` excluded), including the live four-mode suite, plus PackageConsumer, ToolingConsumer and hosted CI gates pass on the declared profiles |
| M4 | EF 9 and EF 8 independent delivery | Each branch has its own complete tree, ported P0 features, tests, package/tooling/live evidence and documented version differences |
| M5 | Release readiness | All P0 gates pass per branch, feature/progress docs are consistent, package/version/tag checks pass and explicit release authorization is recorded |

All three version lines are delivered and published. On `efcore/8.0` the active delivery scope
is the 41 P0 rows plus the 13 branch-applicable promoted P1/P2 rows; `QRY-08` and `MIG-03` are
N/A on EF8 (APIs absent), and `QRY-09` is excluded on all branches as experimental. Their
implementation contracts are in §12-§13 and branch-local evidence is in the
[progress ledger](development-progress.md).

### 11.2 Risks and mitigations

| Risk | Impact | Mitigation / trigger |
| --- | --- | --- |
| Kingbase server SQL/semantics differ from assumptions | Wrong SQL, DDL or results | Treat baseline mappings/functions as unverified until declared-profile live tests; fail clearly and update design/matrix when evidence differs; no reuse of PG assumptions in other modes |
| `KingbaseConnector` is preview and may change | Public API/behavior drift | Direct exact dependency pinned in `Directory.Packages.props`, package-consumer restore test, driver issue/API gap recorded as proposal; do not access internals |
| EF internal APIs vary by major/patch | Porting breakage or missing features | Independent branches, branch-owned tests, pin tested patch set, revalidate differences against official APIs, justified suppressions only |
| Concurrent migration/lock support | Corruption/duplicate DDL | EF 9/10 server-session lock with failure-not-unlocked test; EF 8 serialized runner documented and enforced as a limitation |
| Live environment or package ownership unavailable | Acceptance/publication cannot be evidenced | Track as open prerequisites; no pass claim or publish without environment/authorization; use offline work meanwhile |
| Scope changes without evidence | Unverified claims or mode fallback | Stable feature IDs and per-branch scope in the feature matrix; new work requires an explicit scope change and branch-local acceptance evidence |
| Schema guard blocks legitimate multi-schema models | Rejected DDL with clear message | Opt-in scope is deliberately single-schema; multi-schema DDL requires a separate reviewed design change, not a guard bypass |
| Credential exposure through logs/evidence | Security incident | Use User Secrets/config outside repo, redacted allowlists, no complete connection strings in docs/logs; review evidence before recording |

### 11.3 Delivery decisions

- **Compatibility modes:** all four concrete modes (`PostgreSql`, `Oracle`, `MySql`,
  `SqlServer`) ship together in the same provider tree and package, each with its own SQL,
  type, DDL and live evidence profile. Never split a mode into a separate project, branch or
  package, and never use one mode as a silent fallback for another.
- **Packages:** `Sharp.Kingbase.EntityFrameworkCore` `10.0.1`, `9.0.1` and `8.0.1` are published
  on NuGet under the `Sharp` prefix; `KingbasePackagePrefix` remains available for private feeds.
- **Branches:** `efcore/10.0`, `efcore/9.0` and `efcore/8.0` are self-contained delivered
  lines; `master` remains the stable snapshot. Push, tag and publish operations require
  explicit authorization and are recorded in the progress ledger.

## Appendix A. References

Reference provider:

- [`efcore.oceanbase` version support and branch policy](https://github.com/cocosip/efcore.oceanbase/blob/efcore/10.0/docs/efcore/version-support-matrix.md)
- [`efcore.oceanbase` provider architecture](https://github.com/cocosip/efcore.oceanbase/blob/efcore/10.0/docs/provider-architecture.md)
- [`efcore.oceanbase` repository guidelines](https://github.com/cocosip/efcore.oceanbase/blob/efcore/10.0/docs/repository-guidelines.md)
- [`efcore.oceanbase` EF 10 feature matrix](https://github.com/cocosip/efcore.oceanbase/blob/efcore/10.0/docs/efcore/efcore-10-feature-matrix.md)
- [`efcore.oceanbase` CI/CD workflow](https://github.com/cocosip/efcore.oceanbase/blob/efcore/10.0/.github/workflows/ci-cd.yml)

Driver:

- [`kbconnector-dotnet` README](https://github.com/cocosip/kbconnector-dotnet/blob/master/README.md)
- [Connection strings and Compatibility Mode](https://github.com/cocosip/kbconnector-dotnet/blob/master/docs/connection-strings.md)
- [Driver design, including EF Core boundaries](https://github.com/cocosip/kbconnector-dotnet/blob/master/docs/kbconnector-design.md)
- [Driver feature guide](https://github.com/cocosip/kbconnector-dotnet/blob/master/docs/feature-guide.md)
- [Driver development progress and evidence boundaries](https://github.com/cocosip/kbconnector-dotnet/blob/master/docs/kbconnector-development-progress.md)
- NuGet package index: `https://api.nuget.org/v3-flatcontainer/kingbaseconnector/index.json`.

EF Core official guidance:

- [Writing a database provider](https://learn.microsoft.com/ef/core/providers/writing-a-provider)
- [EF Core breaking changes](https://learn.microsoft.com/ef/core/what-is-new/breaking-changes)
- [Testing EF Core providers](https://learn.microsoft.com/ef/core/testing/)
- [Relational specification tests package](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.Relational.Specification.Tests)
- Per-version [EF Core 8 what's new](https://learn.microsoft.com/ef/core/what-is-new/ef-core-8.0/whatsnew),
  [EF Core 9 what's new](https://learn.microsoft.com/ef/core/what-is-new/ef-core-9.0/whatsnew) and
  [EF Core 10 what's new](https://learn.microsoft.com/ef/core/what-is-new/ef-core-10.0/whatsnew)

## 12. Active P1/P2 Promotion (branch-applicable scope)

> EF Core 8 branch note: this promotion is active on `efcore/8.0` for the 13 applicable rows
> (41 P0 + 13 P1/P2); `QRY-08` and `MIG-03` are N/A on EF8, and `QRY-09` (experimental
> NativeAOT/trimming and precompiled queries) is explicitly excluded on all branches.

Every P1/P2 row is active on each branch where its EF APIs apply (EF Core 10: all 15 applicable
rows; EF Core 9: 14 rows; EF Core 8: 13 rows). The declared mode limitations recorded in §9
remain profile limits: SQL Server stored computed columns are rejected before DDL, Oracle
empty-string semantics leave empty-producing string transforms untranslated, SQL Server
trailing-space comparisons are compensated with `CHAR_LENGTH`, and non-finite floating literals
are PostgreSQL-only.

Design rules for the promoted features:

- Reuse the branch's EF Core relational/public extension points for TPT/TPC/entity splitting,
  keyless and query-only mappings, named filters (EF 10), seeding callbacks (EF 9/10), compiled
  models/proxies and migration bundles; add provider SQL/DDL only where the mode dialect
  differs, with clear pre-execution rejection for unsupported server/profile shapes.
- Retry and ambient transactions are explicit opt-ins. Retry uses bounded attempts/delay and an
  explicit KingbaseES SQLSTATE allowlist; cancellation, unknown commit outcomes, migrations/DDL
  and non-allowlisted failures never retry. Ambient support is single-resource only; distributed
  transactions remain unsupported.
- Modification batching is opt-in and preserves generated-value readback, concurrency checks,
  failure rollback and single-command default behavior.
- Sequences, advanced reverse engineering, native type families, stored-procedure writes, COPY/LOB
  paths and UDF/TVF mappings each require their own public contract and live evidence per mode.
  No family is advertised from another mode's evidence; unsupported server/profile families fail
  clearly before execution rather than guessing or silently degrading.
- Manual samples remain outside the default solution and CI; feature acceptance still requires
  unit/functional/specification tests plus live tests on all four modes.

## 13. Promoted Feature Implementation Contracts

> EF Core 8 branch note: retained for parity reference from the EF Core 10 baseline; applicable
> P1/P2 rows are active on the EF 8 branch and accepted in its progress ledger, while `QRY-08`
> and `MIG-03` are N/A on EF8 (APIs absent) and `QRY-09` is explicitly excluded on all
> branches as experimental.

- **MOD-04/MOD-05/QRY-08:** TPT, TPC, entity splitting, keyless view/query-only mappings and
  EF 10 named filters use EF relational metadata/conventions. Keyless and view entities are
  read-only for `SaveChanges`, excluded from joined-table write batching, and provider DDL never
  creates view internals. Live coverage includes named-filter disabling/dynamic values, TPT/TPC,
  entity splitting and keyless views in all modes.
- **UPD-05:** `EnableKingbaseBatching(maxBatchSize)` is opt-in (2..1000); default remains one
  modification command per batch. The batch preserves affected-row/read-back and rollback on a
  failing batch. `MaxBatchSize <= 0` or `> 1000` is rejected.
- **TXN-04:** `EnableKingbaseRetryOnFailure(maxRetryCount, maxRetryDelay)` is opt-in. Only
  SQLSTATE `40001`/`40P01` are retryable; cancellation, connection loss (`08006`), other
  SQLSTATEs, timeout exceptions and migration/DDL commands are never replayed. Unknown commit
  outcomes are never replayed.
- **TXN-05:** Ambient `TransactionScope` is honored through the driver's single-resource
  enlistment/transaction pipeline. Distributed/two-phase transactions remain unsupported.
- **ADV-01:** `UseKingbaseHiLo` creates a model sequence convention and sequence-backed
  non-temporary generator. Sequence migration operations are schema-scoped; raw migration SQL
  and unsupported schema scopes use the schema guard. `nextval('"schema"."sequence"')` is used
  on all four modes.
- **QRY-09 (explicitly excluded):** NativeAOT/trimming and precompiled queries are
  experimental in EF Core. By user decision on 2026-12-24 they are not supported or delivered
  on EF Core 8/9/10. No provider precompiled-query hooks, publish profile or NativeAOT sample
  is accepted or shipped; regular compiled models (without NativeAOT) remain supported by
  ADV-02. This row is excluded scope, not a pending deliverable.
- **ADV-02:** Lazy proxies are opt-in via `UseLazyLoadingProxies()` on non-sealed entities with
  virtual navigations; live loading/collection probes pass all modes. Compiled-model mode
  validation is performed when the compiled model is supplied in `CoreOptionsExtension.Model`
  and when a relational command targets a context model whose type mappings were generated
  for another Kingbase compatibility mode. The command-time check runs before command
  creation/opening/execution, so an auto-discovered compiled model generated for one mode
  fails clearly before commands execute.
- **ADV-03:** Reverse engineering reads views as `DatabaseView` (keyless), reports and skips
  expression indexes rather than guessing, preserves representable filtered/descending indexes,
  records check constraints and non-default FK `ON UPDATE` as metadata annotations with
  warnings, and reads sequences. Provider DDL does not create views, enum, composite or domain
  types.
- **ADV-04:** Explicit native mappings: `json`/`jsonb` for `string`; range types for
  `KingbaseRange`; one-dimensional baseline primitive arrays via `.HasColumnType("integer[]")` etc.;
  `UseKingbaseEnum`, `UseKingbaseComposite` and `UseKingbaseDomain`. Enum/composite types
  require a supplied `KingbaseConnection` from a `KingbaseDataSource` whose public
  `TypeMappings` registry maps the exact schema-qualified server type. Domain mappings use the
  underlying baseline provider type. Arrays use the driver catalog type name (`_int4` etc.) for
  typed parameters; SQL Server-mode DDL emits that catalog name because server syntax rejects
  `integer[]` there. JSON mappings are excluded from SQL Server trailing-space `CHAR_LENGTH`
  rewriting. Enum/composite SQL literals are rejected; use parameters. Provider does not
  create/drop native types/domains; they are pre-provisioned schema objects.
- **ADV-05:** Input-only stored-procedure insert/update/delete mappings keep the text `CALL`
  path with input parameters and EF transaction ownership. When output parameters,
  input-output parameters, return values, result columns or non-input directions are mapped,
  the provider relational command rewrites the marked EF call to
  `DbCommand.CommandType = StoredProcedure` with the routine name and stored-procedure parameter
  names, and EF propagates result columns and output parameters. Live four-mode coverage
  includes input-only insert/update/delete plus output-parameter (`p_total`) and result-column
  (`p_note`) round-trips. Known server limits: SQL Server-mode `CALL` `INOUT` procedures return
  no row; MySQL-mode SQL-language OUT functions are rejected with SQLSTATE 42P13 while
  PL/pgSQL OUT routines work. `ReturnValue` mapping is not separately tested.
- **ADV-06:** Public `KingbaseBulkExtensions` methods run binary/text COPY and large-object
  streaming through the EF context's connection and transaction. Caller-supplied COPY commands
  are raw SQL escape hatches. EF opens/closes only a connection it opened, preserves caller
  state, passes cancellation, cancels incomplete COPY import, and does not swallow primary
  errors. Large objects require an explicit healthy local `DbContext` transaction; the lease
  owns the driver stream and EF connection lease until disposal.
- **ADV-07:** `HasDbFunction` scalar/table-valued function mappings and provider
  `EF.Functions.KingbaseLeft`, `KingbaseSplitPart`, `KingbaseConcatWs` translate to functions
  and reject out-of-query evaluation. Provider DDL never creates user-defined functions.
