# Kingbase EF Core 9 Development Progress

| Field | Value |
| --- | --- |
| Status | `efcore/9.0` branch created and EF Core 9 P0 port implemented; offline, four-mode live, sample and package/consumer checks pass; full four-mode packed tooling/scaffold live gate remains open |
| Baseline date | 2026-12-23 |
| Current branch | `efcore/9.0` (self-contained EF Core 9 branch; `efcore/10.0` remains the EF Core 10 maintenance/release branch, `master` remains the stable snapshot) |
| Based on | [Design](design.md) and [Feature matrix](feature-matrix.md) |
| Purpose | Branch-local work-item checklist, gate checklist and evidence index for EF Core 9 |

This branch copy keeps only the EF Core 9 branch column and EF Core 9 evidence. EF Core 10
acceptance records live on `efcore/10.0` and are not copied here.

## 1. How to Read and Update This Checklist

| Mark | Meaning |
| --- | --- |
| `[ ]` | Not complete, including code-written but not accepted for this branch. |
| `[x] EV-###` | Complete and accepted on `efcore/9.0` with the referenced branch evidence row. |
| `N/A` | Not applicable to this branch. |

Rules:

1. A checkbox means accepted for EF Core 9, not merely ported. Offline checks alone do not
   replace live evidence.
2. Never copy EF Core 10 evidence or mark another branch's cells.
3. P1/P2 features promoted for EF Core 10.0.0 are not active EF Core 9 scope. EF9 active scope
   is the 41 P0 rows and all four compatibility modes. Promoting any P1/P2 item on EF9 requires
   updating the feature matrix and this branch's progress first.
4. Keep evidence rows branch-local and append new rows for new runs; never erase old rows.
5. No credentials, complete connection strings or machine-specific paths in tracked docs.

### At a glance

- [x] `BASELINE-EF9` Branch `efcore/9.0` created from the committed EF Core 10 baseline `264f025` (`EV-901`).
- [x] `SCOPE-EF9` Active EF Core 9 scope confirmed: 41 P0 features across all four modes; EF10-only P1/P2 promotion not carried (`EV-901`).
- [x] Offline build and tests pass for EF Core 9 (`EV-902`).
- [x] Full four-mode live suite passes for EF Core 9 (`EV-903`).
- [x] Manual feature probe and migration validation samples pass for EF Core 9 (`EV-904`).
- [x] Package verification and PackageConsumer pass for EF Core 9; ToolingConsumer offline and PostgreSQL-mode live update/down pass (`EV-905`).
- [ ] Full four-mode packed-package ToolingConsumer scaffold/update live gate.
- [ ] Hosted CI for `efcore/9.0`.
- [ ] EF Core 9 stable release/tag/publication authorization.

## 2. Branch Setup and Gates

| Done | ID | Item | EF 9 | Notes / evidence |
| --- | --- | --- | --- | --- |
| [x] | SETUP-01 | Self-contained branch `efcore/9.0` exists with no cross-branch references | [x] EV-901 | Created from `efcore/10.0` commit `264f025`; tree owns provider, tests, docs, CI and version 9.0.0. |
| [x] | SETUP-02 | Branch properties: TFM `net9.0`, `LangVersion` `13.0`, EF range `[9.0.0,10.0.0)`, version `9.0.0`, driver `KingbaseConnector` `0.2.1` | [x] EV-901 | Updated `Directory.Build.props`, `Directory.Packages.props`, package verifier/consumer projects; no cross-branch references. |
| [x] | SETUP-03 | Scope confirmed for EF Core 9 | [x] EV-901 | Active scope is 41 P0 rows across all four modes; promoted EF10 P1/P2 features and EF10 named filters are not EF9 acceptance. |
| [x] | BR-G1 | Offline baseline | [x] EV-902 | Release build 0 warnings/0 errors; 135 unit + 182 functional + 508 specification = 825 passed, 0 skipped. |
| [ ] | BR-G2 | Feature coverage: every EF9 P0 row checked | [ ] | 39 of 41 rows accepted; DES-01/DES-02 full packed tooling/scaffold live gate pending. |
| [x] | BR-G3 | Four-mode live profile gate | [x] EV-903 | Full live suite 161 passed, 0 skipped on KingbaseES V009R001C010 in PostgreSql, Oracle, MySql and SqlServer modes; provider 9.0.0; EF Core 9.0.0; .NET SDK 10.0.403 on net9.0 runtime. |
| [x] | BR-G4 | Package acceptance | [x] EV-905 | Fresh 9.0.0 nupkg verified (net9.0, 3 dependencies, 4 modes); 11 script self-tests pass; isolated PackageConsumer passes all four modes. |
| [ ] | BR-G5 | Tooling acceptance | [ ] | `EV-905`: ToolingConsumer offline build and idempotent script pass; packed live database update/down passes in PostgreSQL mode only. Four-mode packed migrations/scaffold run remains pending. |
| [ ] | BR-G6 | Hosted CI Windows + Ubuntu | [ ] | BLOCKED: hosted run not executed; workflow updated for EF9 package/tool versions and validates locally. |
| [x] | BR-G7 | Documentation | [x] EV-901 | Branch README, package README, design port notes and branch progress updated for EF9 scope. |
| [ ] | BR-G8 | Release decision/tag/publication | [ ] | Not requested yet; no push, tag or publish. |

## 3. P0 Work Items on EF Core 9

| Work item | Feature | Deliverable | Depends on | EF 9 | Notes / evidence |
| --- | --- | --- | --- | --- | --- |
| W-CFG-01 | CFG-01 | Provider-owned mode enum, `UseKingbase` string/connection overloads (generic and non-generic), `EnableKingbaseSchemaManagement`, input validation | BASE-02 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-CFG-02 | CFG-02 | Provider identity, relational service registration and `Database.IsKingbase()` | W-CFG-01 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-CFG-03 | CFG-03 | Service-provider/model/compiled-query cache identity including mode and schema-scope rules | W-CFG-01, W-CFG-02 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-CON-01 | CON-01 | Provider-owned connection creation, mode normalization, conflict rejection and configuration preservation | W-CFG-01 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-CON-02 | CON-02 | Supplied connection validation, no-rewrite rule, ownership/disposal and driver-checked server mismatch | W-CON-01 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-CON-03 | CON-03 | Connection lifecycle, failed-open/cancel cleanup, no network I/O during model/script generation, no driver-layer duplication | W-CON-01, W-CON-02 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-SQL-01 | SQL-01 | Identifier quoting, schema qualification, parameter names and schema-scoped DDL identifier rules | W-CFG-01 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-SQL-02 | SQL-02 | Parameter binding, typed NULLs, invariant literal/escaping generation and no secret/value logging through provider | W-SQL-01 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-DIA-01 | DIA-01 | Standard EF diagnostics/logging/interceptors, query-tag emission and no provider-added sensitive data | W-SQL-02, W-CON-03, W-QRY-01 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-MAP-01 | MAP-01 | Boolean/integer mappings and exact range enforcement (including `ulong` as `numeric(20,0)`) | W-SQL-01 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-MAP-02 | MAP-02 | Decimal/floating mappings, precision/scale bounds and no silent rounding | W-SQL-01 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-MAP-03 | MAP-03 | Text/binary/Guid mappings and length/fixed-length/Unicode-as-encoding facet rules | W-SQL-01 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-MAP-04 | MAP-04 | Temporal mappings, Kind/offset rules, precision bounds and interval/date/time round-trips | W-SQL-01 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-MAP-05 | MAP-05 | Nullable/typed NULL behavior, value converters, enum conversions and explicit store-type validation | W-MAP-01..04, W-SQL-02 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-MOD-01 | MOD-01 | Conventions and validation for tables/columns/PK/composite keys/FKs with the P0 actions/unique/check/indexes | W-CFG-02, W-MAP-05 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-MOD-02 | MOD-02 | Relationships, owned types, many-to-many skip navigations and TPH mapping | W-MOD-01 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-MOD-03 | MOD-03 | Defaults, identity, computed columns, comments and explicit concurrency metadata | W-MOD-01 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-QRY-01 | QRY-01 | Primitive query SQL pipeline: projection/filter/logic/arithmetic/conversions/null semantics and global filters | W-MAP-05, W-SQL-02, W-CON-03 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-QRY-02 | QRY-02 | Joins, correlated subqueries, Any/All, grouping/aggregates and set operations | W-QRY-01 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-QRY-03 | QRY-03 | Ordering, Distinct, Skip/Take, offset-only paging and empty pages | W-QRY-01 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-QRY-04 | QRY-04 | Bounded string/math/temporal function translations with semantic verification and explicit final supported overload list | W-QRY-01, W-MAP-04 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-QRY-05 | QRY-05 | Include/ThenInclude, tracking modes, identity resolution/fixup and split queries | W-QRY-01, W-QRY-02 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-QRY-06 | QRY-06 | Raw SQL query/execute APIs, parameterization, composition rules and materialization | W-QRY-01, W-SQL-02 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-QRY-07 | QRY-07 | Primitive collection Contains without native array requirements; reject forced array modes clearly | W-QRY-01, W-MAP-01, W-MAP-03, W-MAP-04 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-UPD-01 | UPD-01 | Inserts, identity/default/computed generated-value readback and chosen readback path | W-MAP-05, W-SQL-02, W-MOD-03, W-CON-03 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-UPD-02 | UPD-02 | Updates/deletes, original-value predicates, concurrency-token handling and affected-row errors | W-SQL-01, W-MAP-05, W-MOD-03 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-UPD-03 | UPD-03 | SaveChanges graph ordering, transaction failure rollback, DbUpdateException inner errors and single-command batch enforcement | W-UPD-01, W-UPD-02, W-TXN-01 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-UPD-04 | UPD-04 | ExecuteUpdate/ExecuteDelete using the branch-specific setter API and single set-based DML | W-SQL-01, W-SQL-02, W-QRY-01 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-TXN-01 | TXN-01 | Local explicit/implicit transactions, commit/rollback/disposal and `UseTransaction` validation | W-CON-03 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-TXN-02 | TXN-02 | Savepoints, partial rollback, isolation-level pass-through and unsupported-level error behavior | W-TXN-01 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-TXN-03 | TXN-03 | Failure/cancellation/unknown-outcome safety, no automatic retry or replay, DDL/migration no-retry | W-CON-03, W-TXN-01, W-UPD-03 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-SCH-01 | SCH-01 | Schema-management opt-in, current-schema probe, scope validation and no database/schema/user DDL | W-CFG-01, W-SQL-01, W-CON-03 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-SCH-02 | SCH-02 | EnsureCreated/CreateTables/GenerateCreateScript/read-only checks and EnsureDeleted rejection | W-SCH-01, W-SCH-03 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-SCH-03 | SCH-03 | DDL/create-script generation for P0 tables, columns, comments, defaults, identity, computed columns, keys, constraints, indexes and seed data | W-SCH-01, W-MAP-05, W-MOD-01, W-MOD-02, W-MOD-03 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-MIG-01 | MIG-01 | Migrations SQL for the design §7.3 operation set, verbatim raw-SQL pass-through, idempotent scripts, down migrations and unsupported-operation errors before execution | W-SCH-03, W-MOD-03 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-MIG-02 | MIG-02 | History repository, migrator flow, EF 9/10 migration lock, EF 8 serialized-migration contract and pending-model protection | W-MIG-01, W-SCH-01, W-TXN-01 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-DES-01 | DES-01 | Public metadata/catalog reverse engineering model for tables, columns, keys, indexes, identity/default/computed facts | W-CFG-01, W-CON-03, W-MAP-05 | [ ] | EF9 baseline ported and compiled (EV-901/EV-902); packed ToolingConsumer live update/down passed in PostgreSQL mode and offline script generation passed, but the full four-mode packed tooling/scaffold live flow is still pending acceptance (EV-905). |
| W-DES-02 | DES-02 | Design-time services, provider configuration code generator and complete scaffold/CLI flow with explicit mode | W-DES-01, W-CFG-01, W-MIG-01 | [ ] | EF9 baseline ported and compiled (EV-901/EV-902); packed ToolingConsumer live update/down passed in PostgreSQL mode and offline script generation passed, but the full four-mode packed tooling/scaffold live flow is still pending acceptance (EV-905). |
| W-MODE-01 | MODE-01 | Oracle compatibility-mode profile: enum, SQL/types/DDL/literals/paging/query/functions, generated values, transactions, migrations, scaffold, live evidence | W-SQL-01, W-MAP-01..05, W-MOD-01..03, W-QRY-01..07, W-UPD-01..04, W-MIG-01..02, W-DES-01..02 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-MODE-02 | MODE-02 | MySQL compatibility-mode profile with the same independent mode gate and live evidence | same as W-MODE-01 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |
| W-MODE-03 | MODE-03 | SQL Server compatibility-mode profile with the same independent mode gate and live evidence | same as W-MODE-01 | [x] EV-903 | EF9 port complete: offline EV-902, four-mode live EV-903; package/consumer EV-905. Sample/CLI evidence EV-904 covers P0 feature probe and two-step migration flow. |

## 4. Evidence Ledger

| EV | Date | Branch | Work item / gate | Revision / package | Environment and scope | Result | Artifact / reference |
| --- | --- | --- | --- | --- | --- | --- | --- |
| EV-901 | 2026-12-23 | `efcore/9.0` | Branch setup, scope confirmation and EF9 port baseline | Provider 9.0.0; EF Core 9.0.0; KingbaseConnector 0.2.1; .NET SDK 10.0.403; net9.0 | Branched from `efcore/10.0` `264f025`; no server required for scope/setup | Branch created as self-contained `efcore/9.0`; TFM `net9.0`, `LangVersion` 13.0, EF range `[9.0.0,10.0.0)`, version 9.0.0. Active scope confirmed: 41 P0 rows across all four modes; EF10 promoted P1/P2 features are not active EF9 scope and EF10-only named filters are unavailable. Ported version-local APIs: precompiled-query factory/context signature, `RelationalCommand` 3-argument constructor/log path, nullable `GetColumnType`; removed EF10-only promoted tests/sample from branch scope. No push/tag/publish. | `Directory.Build.props`, `Directory.Packages.props`, `src/Kingbase.EntityFrameworkCore/Query/KingbaseQueryCompilationContext.cs`, `src/Kingbase.EntityFrameworkCore/Storage/KingbaseRelationalCommand.cs`, `src/Kingbase.EntityFrameworkCore/Migrations/KingbaseMigrationsSqlGenerator.cs`, `docs/` |
| EV-902 | 2026-12-23 | `efcore/9.0` | Offline baseline and EF9 adaptations | Provider 9.0.0; EF Core 9.0.0; KingbaseConnector 0.2.1; .NET SDK 10.0.403; net9.0; Windows | Offline only; no server/credentials | Release build 0 warnings/0 errors; 135 unit + 182 functional + 508 specification = 825 passed, 0 skipped. Adapted tests for EF9 parameter naming (`@__city_0`), EF9 expression-tree optional-argument restriction and EF9 inlined temporal collection literals. Added MySQL timestamp literal fix (`CAST('...' AS timestamp(6) without time zone)` required by server multi-element IN syntax) with unit/functional assertions. | `artifacts/ef9-build-8.log`, `artifacts/ef9-test-5.log`; `docs/design.md` §8.3; `tests/Kingbase.EntityFrameworkCore.FunctionalTests/PrimitiveCollectionTests.cs`, `tests/Kingbase.EntityFrameworkCore.UnitTests/TypeLiteralAndParameterTests.cs`, `tests/Kingbase.EntityFrameworkCore.FunctionalTests/GraphModelTests.cs`, `tests/Kingbase.EntityFrameworkCore.LiveTests/LiveProviderTests.cs` |
| EV-903 | 2026-12-23 | `efcore/9.0` | Four-mode live suite for EF Core 9 P0 | Provider 9.0.0; EF Core 9.0.0; KingbaseConnector 0.2.1; .NET SDK 10.0.403; Windows; KingbaseES V009R001C010; authorized schema `efcore_live`; TLS enabled | Live developer instances; User Secrets only; no credentials output | Full opt-in live suite 161 passed, 0 skipped in PostgreSql, Oracle, MySql and SqlServer. First run exposed MySQL-mode SQLSTATE 42846 for inlined DateTime collection literals; live probes confirmed the precise-store-type CAST syntax and targeted plus full rerun passed. | `artifacts/ef9-live-full.log`, `artifacts/ef9-live-targeted2.log`, `artifacts/ef9-mysql-literal-probe.log`, `artifacts/ef9-mysql-table-probe2.log` |
| EV-904 | 2026-12-23 | `efcore/9.0` | Manual samples and real dotnet-ef flow for EF Core 9 | Provider 9.0.0; EF Core 9.0.0; dotnet-ef 9.0.0; KingbaseConnector 0.2.1; .NET SDK 10.0.403; net9.0; Windows | Live four-mode developer instances; User Secrets only; test-owned tables cleaned | `KingbaseProviderFeatureProbe`: dry-run 44/44 and live async 44/44 across all modes. `KingbaseProviderValidation`: real two-step migration add/script/apply/upgrade/rollback/reapply/rollback-to-zero/cleanup passed all four modes using dotnet-ef 9.0.0. | `artifacts/ef9-probe-dry.log`, `artifacts/ef9-probe-live.log`, `artifacts/ef9-sample-migrations.log` |
| EV-905 | 2026-12-23 | `efcore/9.0` | Package, consumer, tooling and scope hygiene | Provider 9.0.0 packed; EF Core 9.0.0; dotnet-ef 9.0.0; KingbaseConnector 0.2.1; .NET SDK 10.0.403; net9.0; Windows | Local package feed plus public NuGet; live PostgreSQL-mode tooling update/down and cleanup | Pack + `verify_package.py` passed (net9.0, 3 dependencies, 4 modes); 11 script self-tests pass; isolated PackageConsumer passes all four modes; ToolingConsumer offline build and idempotent script pass; `database update`/`database update 0` live in PostgreSQL mode passed and test-owned table/history cleaned. Final pack/verify/consumer/tooling rerun after doc updates passed. Full four-mode packed tooling/scaffold run remains pending. | `artifacts/ef9-pack.log`, `artifacts/ef9-verify-package.log`, `artifacts/ef9-verify-scripts.log`, `artifacts/ef9-package-consumer.log`, `artifacts/ef9-tooling-build.log`, `artifacts/ef9-tooling-script.sql`, `artifacts/ef9-tooling-live-pg-update.log`, `artifacts/ef9-tooling-live-pg-down.log`, `artifacts/ef9-final-build.log`, `artifacts/ef9-final-test.log`, `artifacts/ef9-final-pack.log`, `artifacts/ef9-final-verify-package.log`, `artifacts/ef9-final-verify-scripts.log`, `artifacts/ef9-final-package-consumer.log`, `artifacts/ef9-final-tooling-build.log`, `artifacts/ef9-final-tooling-script.sql` |

## 5. Definition of Done

1. Every EF9 P0 row is checked with `EV-###` branch evidence; P1/P2 rows remain outside EF9 scope
   unless explicitly promoted in the feature matrix and this progress file.
2. Offline, live four-mode, sample, package/consumer and tooling gates are recorded separately.
3. Hosted CI and release authorization remain separate gates and are never inferred from local
   test/pack success.
