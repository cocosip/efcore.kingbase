# Kingbase EF Core 8 Development Progress

| Field | Value |
| --- | --- |
| Status | `efcore/8.0` EF Core 8 P0 port accepted: all 41 P0 rows checked with branch-local evidence; offline, four-mode live, sample, package/consumer and packed four-mode tooling/scaffold flows pass; hosted CI and release publication remain separate gates |
| Baseline date | 2026-12-24 |
| Current branch | `efcore/8.0` (self-contained EF Core 8 branch; `efcore/9.0` and `efcore/10.0` remain at their committed baselines) |
| Based on | [Design](design.md) and [Feature matrix](feature-matrix.md) |
| Purpose | Branch-local work-item checklist, gate checklist and evidence index for EF Core 8 |

This branch copy keeps only the EF Core 8 branch column and EF Core 8 evidence. EF Core 9 and
EF Core 10 acceptance records live on their own branches and are not copied here.

## 1. How to Read and Update This Checklist

| Mark | Meaning |
| --- | --- |
| `[ ]` | Not complete, including code-written but not accepted for this branch. |
| `[x] EV-###` | Complete and accepted on `efcore/8.0` with branch evidence. |
| `N/A` | Not applicable to this branch. |

Rules:
1. A checkbox means accepted for EF Core 8, not merely ported.
2. Never copy EF9/EF10 evidence or mark another branch's cells.
3. EF8 active scope is the 41 P0 rows across four modes; P1/P2 and EF10-only features are not active scope. EF8 has no `IMigrationsDatabaseLock`, no seeding callbacks, no precompiled-query hooks and no `EF.Parameter` API.
4. Keep evidence branch-local; no credentials, complete connection strings or machine-specific paths in tracked docs.

### At a glance

- [x] `BASELINE-EF8` Branch `efcore/8.0` created from `efcore/9.0` commit `a714538` (`EV-801`).
- [x] `SCOPE-EF8` Active scope confirmed: 41 P0 features across all four modes; P1/P2 and EF10-only features not active scope (`EV-801`).
- [x] Offline build and tests pass for EF Core 8 (`EV-802`).
- [x] Full four-mode live suite passes for EF Core 8 (`EV-803`).
- [x] FeatureProbe dry/live/sync and migration validation samples pass for EF Core 8 (`EV-804`).
- [x] Final 8.0.0 package verification, 11 script self-tests and four-mode PackageConsumer pass (`EV-805`).
- [x] Full four-mode packed-package ToolingConsumer migrations/script/update/scaffold/rollback flow passes (`EV-806`).
- [ ] Hosted CI for `efcore/8.0`.
- [ ] EF Core 8 stable release/tag/publication authorization.

## 2. Branch Setup and Gates

| Done | ID | Item | EF 8 | Notes / evidence |
| --- | --- | --- | --- | --- |
| [x] | SETUP-01 | Self-contained branch `efcore/8.0` exists | [x] EV-801 | Created from `efcore/9.0` commit `a714538`; `efcore/9.0`, `efcore/10.0` and `dev` remain at committed baselines. |
| [x] | SETUP-02 | Branch properties: TFM `net8.0`, `LangVersion` 12.0, EF range `[8.0.0,9.0.0)`, version 8.0.0, driver `KingbaseConnector` 0.2.1 | [x] EV-801 | `Directory.Build.props`/`Directory.Packages.props`, package verifier, consumers and CI version updates. |
| [x] | SETUP-03 | EF8 API/local adaptations | [x] EV-801 | Removed absent EF8 migration lock/precompiled-query/`EF.Parameter` APIs; adapted value generator, migration command executor, math translator and owned-model identity annotation selection. |
| [x] | BR-G1 | Offline baseline | [x] EV-802 | Release build 0 warnings/0 errors; 135 unit + 177 functional + 504 specification = 816 passed, 0 skipped on net8.0. |
| [x] | BR-G2 | Feature coverage: every EF8 P0 row checked | [x] EV-803 | All 41 EF8 P0 rows are checked with branch-local evidence EV-801..EV-806; P1/P2 and EF10-only rows remain outside scope. |
| [x] | BR-G3 | Four-mode live profile gate | [x] EV-803 | Full live suite 157 passed, 0 skipped, 0 failed on KingbaseES V009R001C010 in PostgreSql, Oracle, MySql and SqlServer modes; provider 8.0.0; EF Core 8.0.0; .NET SDK 10.0.403 on net8.0 runtime. |
| [x] | BR-G4 | Package acceptance | [x] EV-805 | Final 8.0.0 nupkg verify passed (net8.0, 3 dependencies, 4 modes); 11 script self-tests pass; isolated PackageConsumer passes all four modes. |
| [x] | BR-G5 | Tooling acceptance | [x] EV-806 | Final packed 8.0.0 package and dotnet-ef 8.0.0 temp projects pass build, migrations add, idempotent script, database update, dbcontext scaffold explicit mode, sanitized generated-code compile, database update 0 and cleanup in all four modes (40 PASS). |
| [ ] | BR-G6 | Hosted CI Windows + Ubuntu | [ ] | BLOCKED: hosted run not executed; workflow updated for EF8 package/tool versions. |
| [x] | BR-G7 | Documentation | [x] EV-801 | README, package README, samples README, design EF8 branch notes, feature matrix scope, AGENTS baseline and branch progress updated for EF8. |
| [ ] | BR-G8 | Release decision/tag/publication | [ ] | Not requested; no push, tag or publish. |

## 3. P0 Work Items on EF Core 8

| Work item | Feature | Deliverable | Depends on | EF 8 | Notes / evidence |
| --- | --- | --- | --- | --- | --- |
| W-CFG-01 | CFG-01 | Provider-owned mode enum, `UseKingbase` string/connection overloads (generic and non-generic), `EnableKingbaseSchemaManagement`, input validation | BASE-02 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-CFG-02 | CFG-02 | Provider identity, relational service registration and `Database.IsKingbase()` | W-CFG-01 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-CFG-03 | CFG-03 | Service-provider/model/compiled-query cache identity including mode and schema-scope rules | W-CFG-01, W-CFG-02 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-CON-01 | CON-01 | Provider-owned connection creation, mode normalization, conflict rejection and configuration preservation | W-CFG-01 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-CON-02 | CON-02 | Supplied connection validation, no-rewrite rule, ownership/disposal and driver-checked server mismatch | W-CON-01 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-CON-03 | CON-03 | Connection lifecycle, failed-open/cancel cleanup, no network I/O during model/script generation, no driver-layer duplication | W-CON-01, W-CON-02 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-SQL-01 | SQL-01 | Identifier quoting, schema qualification, parameter names and schema-scoped DDL identifier rules | W-CFG-01 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-SQL-02 | SQL-02 | Parameter binding, typed NULLs, invariant literal/escaping generation and no secret/value logging through provider | W-SQL-01 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-DIA-01 | DIA-01 | Standard EF diagnostics/logging/interceptors, query-tag emission and no provider-added sensitive data | W-SQL-02, W-CON-03, W-QRY-01 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-MAP-01 | MAP-01 | Boolean/integer mappings and exact range enforcement (including `ulong` as `numeric(20,0)`) | W-SQL-01 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-MAP-02 | MAP-02 | Decimal/floating mappings, precision/scale bounds and no silent rounding | W-SQL-01 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-MAP-03 | MAP-03 | Text/binary/Guid mappings and length/fixed-length/Unicode-as-encoding facet rules | W-SQL-01 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-MAP-04 | MAP-04 | Temporal mappings, Kind/offset rules, precision bounds and interval/date/time round-trips | W-SQL-01 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-MAP-05 | MAP-05 | Nullable/typed NULL behavior, value converters, enum conversions and explicit store-type validation | W-MAP-01..04, W-SQL-02 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-MOD-01 | MOD-01 | Conventions and validation for tables/columns/PK/composite keys/FKs with the P0 actions/unique/check/indexes | W-CFG-02, W-MAP-05 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-MOD-02 | MOD-02 | Relationships, owned types, many-to-many skip navigations and TPH mapping | W-MOD-01 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-MOD-03 | MOD-03 | Defaults, identity, computed columns, comments and explicit concurrency metadata | W-MOD-01 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-QRY-01 | QRY-01 | Primitive query SQL pipeline: projection/filter/logic/arithmetic/conversions/null semantics and global filters | W-MAP-05, W-SQL-02, W-CON-03 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-QRY-02 | QRY-02 | Joins, correlated subqueries, Any/All, grouping/aggregates and set operations | W-QRY-01 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-QRY-03 | QRY-03 | Ordering, Distinct, Skip/Take, offset-only paging and empty pages | W-QRY-01 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-QRY-04 | QRY-04 | Bounded string/math/temporal function translations with semantic verification and explicit final supported overload list | W-QRY-01, W-MAP-04 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-QRY-05 | QRY-05 | Include/ThenInclude, tracking modes, identity resolution/fixup and split queries | W-QRY-01, W-QRY-02 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-QRY-06 | QRY-06 | Raw SQL query/execute APIs, parameterization, composition rules and materialization | W-QRY-01, W-SQL-02 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-QRY-07 | QRY-07 | Primitive collection Contains without native array requirements; reject forced array modes clearly | W-QRY-01, W-MAP-01, W-MAP-03, W-MAP-04 | [x] EV-803 | Accepted EV-803/EV-804: non-empty, duplicate, NULL-containing and local collections expand to scalar SQL without native arrays in all four modes; EF8 empty inline collection is covered by asserting its standard translation error (`Empty collections are not supported as inline query roots`); no `EF.Parameter` test dependency remains. |
| W-UPD-01 | UPD-01 | Inserts, identity/default/computed generated-value readback and chosen readback path | W-MAP-05, W-SQL-02, W-MOD-03, W-CON-03 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-UPD-02 | UPD-02 | Updates/deletes, original-value predicates, concurrency-token handling and affected-row errors | W-SQL-01, W-MAP-05, W-MOD-03 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-UPD-03 | UPD-03 | SaveChanges graph ordering, transaction failure rollback, DbUpdateException inner errors and single-command batch enforcement | W-UPD-01, W-UPD-02, W-TXN-01 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-UPD-04 | UPD-04 | ExecuteUpdate/ExecuteDelete using the branch-specific setter API and single set-based DML | W-SQL-01, W-SQL-02, W-QRY-01 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-TXN-01 | TXN-01 | Local explicit/implicit transactions, commit/rollback/disposal and `UseTransaction` validation | W-CON-03 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-TXN-02 | TXN-02 | Savepoints, partial rollback, isolation-level pass-through and unsupported-level error behavior | W-TXN-01 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-TXN-03 | TXN-03 | Failure/cancellation/unknown-outcome safety, no automatic retry or replay, DDL/migration no-retry | W-CON-03, W-TXN-01, W-UPD-03 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-SCH-01 | SCH-01 | Schema-management opt-in, current-schema probe, scope validation and no database/schema/user DDL | W-CFG-01, W-SQL-01, W-CON-03 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-SCH-02 | SCH-02 | EnsureCreated/CreateTables/GenerateCreateScript/read-only checks and EnsureDeleted rejection | W-SCH-01, W-SCH-03 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-SCH-03 | SCH-03 | DDL/create-script generation for P0 tables, columns, comments, defaults, identity, computed columns, keys, constraints, indexes and seed data | W-SCH-01, W-MAP-05, W-MOD-01, W-MOD-02, W-MOD-03 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-MIG-01 | MIG-01 | Migrations SQL for the design §7.3 operation set, verbatim raw-SQL pass-through, idempotent scripts, down migrations and unsupported-operation errors before execution | W-SCH-03, W-MOD-03 | [x] EV-803 | Accepted EV-803: four-mode live suite 157/157; offline EV-802; samples EV-804; package/consumer EV-805. |
| W-MIG-02 | MIG-02 | History repository, migrator flow, EF 9/10 migration lock, EF 8 serialized-migration contract and pending-model protection | W-MIG-01, W-SCH-01, W-TXN-01 | [x] EV-803 | Accepted EV-803/EV-806: EF8 has no `IMigrationsDatabaseLock`; lock class/overrides removed, history scripts and schema guard remain; migrations/script/update/rollback/scaffold pass four modes in ToolingConsumer and migration sample, with serialized-migration limitation documented. |
| W-DES-01 | DES-01 | Public metadata/catalog reverse engineering model for tables, columns, keys, indexes, identity/default/computed facts | W-CFG-01, W-CON-03, W-MAP-05 | [x] EV-803 | Accepted EV-803: four-mode `KingbaseDatabaseModelFactory` live fixture verifies tables, columns, keys, indexes, identity/default/computed metadata and unsupported-type warning/skip; EF8 annotation fix preserves owner identity DDL. |
| W-DES-02 | DES-02 | Design-time services, provider configuration code generator and complete scaffold/CLI flow with explicit mode | W-DES-01, W-CFG-01, W-MIG-01 | [x] EV-803 | Accepted EV-806: final packed 8.0.0 package, dotnet-ef 8.0.0 isolated temp projects pass build, migrations add/script, database update, dbcontext scaffold with explicit `UseKingbase` mode, sanitized generated-code compile, update 0 and cleanup in all four modes. |
| W-MODE-01 | MODE-01 | Oracle compatibility-mode profile: enum, SQL/types/DDL/literals/paging/query/functions, generated values, transactions, migrations, scaffold, live evidence | W-SQL-01, W-MAP-01..05, W-MOD-01..03, W-QRY-01..07, W-UPD-01..04, W-MIG-01..02, W-DES-01..02 | [x] EV-803 | Accepted EV-803: Oracle mode live suite and metadata/scaffold flows pass; known Oracle empty-string/string-transform profile limits documented. |
| W-MODE-02 | MODE-02 | MySQL compatibility-mode profile with the same independent mode gate and live evidence | same as W-MODE-01 | [x] EV-803 | Accepted EV-803: MySQL mode live suite and metadata/scaffold flows pass; timestamp literal/cast profile behavior documented. |
| W-MODE-03 | MODE-03 | SQL Server compatibility-mode profile with the same independent mode gate and live evidence | same as W-MODE-01 | [x] EV-803 | Accepted EV-803: SqlServer mode live suite and metadata/scaffold flows pass; stored computed columns rejected before DDL per profile. |
## 4. Evidence Ledger

| EV | Date | Branch | Work item / gate | Revision / package | Environment and scope | Result | Artifact / reference |
| --- | --- | --- | --- | --- | --- | --- | --- |
| EV-801 | 2026-12-24 | `efcore/8.0` | Branch setup, scope and EF8 API port | Provider 8.0.0; EF Core 8.0.0; KingbaseConnector 0.2.1; .NET SDK 10.0.403; net8.0; Windows | Branch from `efcore/9.0` `a714538`; no server required | Branch `efcore/8.0` self-contained; TFM net8.0, LangVersion 12.0, EF range `[8.0.0,9.0.0)`, package version 8.0.0. Active scope 41 P0 × four modes; 16 P1/P2 promoted only for EF10 not active. Removed EF8-absent migration database lock, precompiled hooks and EF.Parameter test usage; adapted value generator executor/math translator/history/query context; fixed owned/table-sharing identity annotation selection. | `Directory.Build.props`, `Directory.Packages.props`, `AGENTS.md`, `docs/design.md` §8.3, `docs/feature-matrix.md`, `src/Kingbase.EntityFrameworkCore/`, `tests/` |
| EV-802 | 2026-12-24 | `efcore/8.0` | Offline baseline | Provider 8.0.0; EF Core 8.0.0; KingbaseConnector 0.2.1; .NET SDK 10.0.403; net8.0; Windows | Offline only; no server/credentials | Release build 0 warnings/0 errors; 135 unit + 177 functional + 504 specification = 816 passed, 0 skipped. EF8 annotations fix verified; tests adapted to EF8 no-lock/no-EF.Parameter/empty-collection behavior. | `artifacts/ef8-build-5.log`, `artifacts/ef8-test-2.log`; `src/Kingbase.EntityFrameworkCore/`, `tests/Kingbase.EntityFrameworkCore.FunctionalTests/`, `tests/Kingbase.EntityFrameworkCore.LiveTests/` |
| EV-803 | 2026-12-24 | `efcore/8.0` | Four-mode live suite and EF8 API/identity fixes | Provider 8.0.0; EF Core 8.0.0; KingbaseConnector 0.2.1; .NET SDK 10.0.403; Windows; KingbaseES V009R001C010; authorized schema `efcore_live`; TLS enabled | Live developer instances all four modes; User Secrets only; test-owned tables cleaned; no credentials output | Initial EF8 live run 145/157 exposed owned-model identity DDL loss and EF8 empty inline collection behavior (12 failures). Fixed annotation provider to select the mapping carrying identity metadata and adapted tests to EF8 standard translation error; clean-schema full rerun passed 157/157, 0 skipped in PostgreSql, Oracle, MySql and SqlServer. (A prior concurrent/canceled run left two MySQL tables and was cleaned before the passing run.) | `artifacts/ef8-live-full-6.log`, `artifacts/ef8-live-full-2.log`, `artifacts/ef8-live-owned-targeted2.log`, `artifacts/ef8-live-collections-targeted.log` |
| EV-804 | 2026-12-24 | `efcore/8.0` | Manual samples for EF Core 8 | Provider 8.0.0; EF Core 8.0.0; dotnet-ef 8.0.0; KingbaseConnector 0.2.1; .NET SDK 10.0.403; net8.0; Windows; all four live modes | Live developer instances; User Secrets only; `kfs_` test-owned tables cleaned | FeatureProbe build 0/0; dry-run 44/44, live async 44/44 and live `--sync` 44/44 across all modes. Migration validation adapted target-migration calls to EF8 `IMigrator.MigrateAsync` and passed 24 PASS/0 FAIL across four modes (migration generation/add/script/apply/upgrade/rollback/reapply/rollback-zero/cleanup). | `artifacts/ef8-probe-build.log`, `artifacts/ef8-probe-dry.log`, `artifacts/ef8-probe-live.log`, `artifacts/ef8-probe-sync.log`, `artifacts/ef8-sample-migrations-2.log`; `samples/KingbaseProviderValidation/Program.cs` |
| EV-805 | 2026-12-24 | `efcore/8.0` | Final EF8 package and consumer | Provider 8.0.0 final nupkg; EF Core 8.0.0; net8.0; Windows; local package feed + public NuGet | Local package feed; no credentials | Final pack succeeded; `verify_package.py` passed (net8.0, 3 dependencies, 4 modes); 11 script self-tests pass; isolated PackageConsumer passed all four modes in fresh cache. | `artifacts/ef8-pack-final.log`, `artifacts/ef8-verify-package-final.log`, `artifacts/ef8-verify-scripts-final.log`, `artifacts/ef8-package-consumer-final.log` |
| EV-806 | 2026-12-24 | `efcore/8.0` | Final packed four-mode ToolingConsumer flow | Provider 8.0.0 final nupkg; EF Core 8.0.0; dotnet-ef 8.0.0; KingbaseConnector 0.2.1; .NET SDK 10.0.403; net8.0; Windows; live four modes; authorized schema `efcore_live`; TLS enabled | Live developer instances; User Secrets only; generated files sanitized; test-owned tables/history cleaned | Final package restored into fresh isolated temp workspaces per mode; all four modes passed 40 steps: build, migrations add InitialJournal, idempotent migrations script, database update, dbcontext scaffold restricted to ToolingItems, generated UseKingbase explicit mode check, sanitized generated-code compile, database update 0 and history cleanup. | `artifacts/ef8-tooling-all-final.log`, `artifacts/ef8-tooling-<Mode>-{build,add,rebuild,script,update,scaffold,scaffold-build,down,cleanup}.log`, isolated `artifacts/ef8-tooling-<Mode>-<id>/`; `artifacts/run-ef8-tooling-all.ps1` |

## 5. Definition of Done

1. Every EF8 P0 row is checked with `EV-###` branch evidence; P1/P2 rows remain outside EF8 scope unless explicitly promoted.
2. Offline, live four-mode, sample, package/consumer and tooling gates are recorded separately.
3. Hosted CI and release authorization remain separate gates and are never inferred from local test/pack success.
