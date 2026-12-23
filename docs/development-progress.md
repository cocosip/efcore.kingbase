# Kingbase EF Core 8 Development Progress

| Field | Value |
| --- | --- |
| Status | `efcore/8.0` in progress: branch retarget and EF8 API adaptations implemented, offline build and tests pass; live/runtime/package/tooling final verification and acceptance remain open |
| Baseline date | 2026-12-23 |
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
3. EF8 active scope is the 41 P0 rows across four modes; 16 P1/P2 items and EF10-only named filters are outside scope. EF8 has no `IMigrationsDatabaseLock`, no seeding callbacks, no precompiled-query hooks and no `EF.Parameter` API.
4. Append evidence rows; no credentials or machine-specific paths in tracked docs.

### At a glance

- [x] `BASELINE-EF8` Branch `efcore/8.0` created from completed EF9 commit `a714538` (`EV-801`).
- [x] `SCOPE-EF8` Active scope confirmed: 41 P0 features across all four modes; P1/P2 and EF10-only features not active EF8 scope (`EV-801`).
- [x] Offline build and tests pass for EF Core 8 (`EV-802`).
- [ ] Full four-mode live acceptance rerun (initial 145/157; 12 failures fixed root-cause and targeted reruns passed; full rerun pending at checkpoint) (`EV-803`).
- [ ] Manual samples re-run for EF Core 8.
- [ ] PackageConsumer and full four-mode ToolingConsumer live flow re-run for EF Core 8.
- [ ] Final branch docs and EF8 acceptance rows.
- [ ] Hosted CI and stable release decision for `efcore/8.0`.

## 2. Branch Setup and Gates

| Done | ID | Item | EF 8 | Notes / evidence |
| --- | --- | --- | --- | --- |
| [x] | SETUP-01 | Self-contained branch `efcore/8.0` exists | [x] EV-801 | Created from `efcore/9.0` commit `a714538`; `efcore/9.0`, `efcore/10.0` and `dev` remain at committed baselines. |
| [x] | SETUP-02 | Branch properties: TFM `net8.0`, `LangVersion` 12.0, EF range `[8.0.0,9.0.0)`, version 8.0.0, driver `KingbaseConnector` 0.2.1 | [x] EV-801 | Updated `Directory.Build.props`/`Directory.Packages.props`, package verifier, PackageConsumer/ToolingConsumer and CI package/tool versions. |
| [x] | SETUP-03 | EF8-local API port: no `IMigrationsDatabaseLock`/lock overrides, no precompiled-query hooks, `ValueGeneratorSelector.Create`, EF8 `MigrationCommandExecutor` signatures, nullable annotation mapping, no `EF.Parameter` test dependency | [x] EV-802 | Removed `KingbaseMigrationDatabaseLock.cs`; adapted tests to EF8 serialized-migration contract and empty-collection behavior. |
| [x] | BR-G1 | Offline baseline | [x] EV-802 | Release build 0 warnings/0 errors; 135 unit + 177 functional + 504 specification = 816 passed, 0 skipped on net8.0. |
| [ ] | BR-G2 | Feature coverage: every EF8 P0 row checked | [ ] | All rows remain unaccepted until final live/sample/package/tooling evidence is recorded. |
| [ ] | BR-G3 | Four-mode live profile gate | [ ] | EV-803 initial 145/157 with 12 failures fixed and targeted 4/4 + 8/8 passes; final full rerun pending. |
| [ ] | BR-G4 | Package acceptance | [ ] | EV-804 preliminary pack/verify passed; PackageConsumer pending. |
| [ ] | BR-G5 | Tooling acceptance | [ ] | EV-805 EF8 migration files regenerated with dotnet-ef 8.0.0 and build passes; full four-mode ToolingConsumer flow pending. |
| [ ] | BR-G6 | Hosted CI Windows + Ubuntu | [ ] | BLOCKED: hosted run not executed; workflow version updated for EF8; no push. |
| [ ] | BR-G7 | Documentation | [ ] | WIP checkpoint progress recorded; full EF8 docs rewrite pending (banner added to branch docs). |
| [ ] | BR-G8 | Release decision/tag/publication | [ ] | Not requested; no push, tag or publish. |

## 3. P0 Work Items on EF Core 8

| Work item | Feature | Deliverable | Depends on | EF 8 | Notes / evidence |
| --- | --- | --- | --- | --- | --- |
| W-CFG-01 | CFG-01 | Provider-owned mode enum, `UseKingbase` string/connection overloads (generic and non-generic), `EnableKingbaseSchemaManagement`, input validation | BASE-02 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-CFG-02 | CFG-02 | Provider identity, relational service registration and `Database.IsKingbase()` | W-CFG-01 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-CFG-03 | CFG-03 | Service-provider/model/compiled-query cache identity including mode and schema-scope rules | W-CFG-01, W-CFG-02 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-CON-01 | CON-01 | Provider-owned connection creation, mode normalization, conflict rejection and configuration preservation | W-CFG-01 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-CON-02 | CON-02 | Supplied connection validation, no-rewrite rule, ownership/disposal and driver-checked server mismatch | W-CON-01 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-CON-03 | CON-03 | Connection lifecycle, failed-open/cancel cleanup, no network I/O during model/script generation, no driver-layer duplication | W-CON-01, W-CON-02 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-SQL-01 | SQL-01 | Identifier quoting, schema qualification, parameter names and schema-scoped DDL identifier rules | W-CFG-01 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-SQL-02 | SQL-02 | Parameter binding, typed NULLs, invariant literal/escaping generation and no secret/value logging through provider | W-SQL-01 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-DIA-01 | DIA-01 | Standard EF diagnostics/logging/interceptors, query-tag emission and no provider-added sensitive data | W-SQL-02, W-CON-03, W-QRY-01 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-MAP-01 | MAP-01 | Boolean/integer mappings and exact range enforcement (including `ulong` as `numeric(20,0)`) | W-SQL-01 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-MAP-02 | MAP-02 | Decimal/floating mappings, precision/scale bounds and no silent rounding | W-SQL-01 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-MAP-03 | MAP-03 | Text/binary/Guid mappings and length/fixed-length/Unicode-as-encoding facet rules | W-SQL-01 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-MAP-04 | MAP-04 | Temporal mappings, Kind/offset rules, precision bounds and interval/date/time round-trips | W-SQL-01 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-MAP-05 | MAP-05 | Nullable/typed NULL behavior, value converters, enum conversions and explicit store-type validation | W-MAP-01..04, W-SQL-02 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-MOD-01 | MOD-01 | Conventions and validation for tables/columns/PK/composite keys/FKs with the P0 actions/unique/check/indexes | W-CFG-02, W-MAP-05 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-MOD-02 | MOD-02 | Relationships, owned types, many-to-many skip navigations and TPH mapping | W-MOD-01 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-MOD-03 | MOD-03 | Defaults, identity, computed columns, comments and explicit concurrency metadata | W-MOD-01 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-QRY-01 | QRY-01 | Primitive query SQL pipeline: projection/filter/logic/arithmetic/conversions/null semantics and global filters | W-MAP-05, W-SQL-02, W-CON-03 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-QRY-02 | QRY-02 | Joins, correlated subqueries, Any/All, grouping/aggregates and set operations | W-QRY-01 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-QRY-03 | QRY-03 | Ordering, Distinct, Skip/Take, offset-only paging and empty pages | W-QRY-01 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-QRY-04 | QRY-04 | Bounded string/math/temporal function translations with semantic verification and explicit final supported overload list | W-QRY-01, W-MAP-04 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-QRY-05 | QRY-05 | Include/ThenInclude, tracking modes, identity resolution/fixup and split queries | W-QRY-01, W-QRY-02 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-QRY-06 | QRY-06 | Raw SQL query/execute APIs, parameterization, composition rules and materialization | W-QRY-01, W-SQL-02 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-QRY-07 | QRY-07 | Primitive collection Contains without native array requirements; reject forced array modes clearly | W-QRY-01, W-MAP-01, W-MAP-03, W-MAP-04 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-UPD-01 | UPD-01 | Inserts, identity/default/computed generated-value readback and chosen readback path | W-MAP-05, W-SQL-02, W-MOD-03, W-CON-03 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-UPD-02 | UPD-02 | Updates/deletes, original-value predicates, concurrency-token handling and affected-row errors | W-SQL-01, W-MAP-05, W-MOD-03 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-UPD-03 | UPD-03 | SaveChanges graph ordering, transaction failure rollback, DbUpdateException inner errors and single-command batch enforcement | W-UPD-01, W-UPD-02, W-TXN-01 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-UPD-04 | UPD-04 | ExecuteUpdate/ExecuteDelete using the branch-specific setter API and single set-based DML | W-SQL-01, W-SQL-02, W-QRY-01 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-TXN-01 | TXN-01 | Local explicit/implicit transactions, commit/rollback/disposal and `UseTransaction` validation | W-CON-03 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-TXN-02 | TXN-02 | Savepoints, partial rollback, isolation-level pass-through and unsupported-level error behavior | W-TXN-01 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-TXN-03 | TXN-03 | Failure/cancellation/unknown-outcome safety, no automatic retry or replay, DDL/migration no-retry | W-CON-03, W-TXN-01, W-UPD-03 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-SCH-01 | SCH-01 | Schema-management opt-in, current-schema probe, scope validation and no database/schema/user DDL | W-CFG-01, W-SQL-01, W-CON-03 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-SCH-02 | SCH-02 | EnsureCreated/CreateTables/GenerateCreateScript/read-only checks and EnsureDeleted rejection | W-SCH-01, W-SCH-03 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-SCH-03 | SCH-03 | DDL/create-script generation for P0 tables, columns, comments, defaults, identity, computed columns, keys, constraints, indexes and seed data | W-SCH-01, W-MAP-05, W-MOD-01, W-MOD-02, W-MOD-03 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-MIG-01 | MIG-01 | Migrations SQL for the design §7.3 operation set, verbatim raw-SQL pass-through, idempotent scripts, down migrations and unsupported-operation errors before execution | W-SCH-03, W-MOD-03 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-MIG-02 | MIG-02 | History repository, migrator flow, EF 9/10 migration lock, EF 8 serialized-migration contract and pending-model protection | W-MIG-01, W-SCH-01, W-TXN-01 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-DES-01 | DES-01 | Public metadata/catalog reverse engineering model for tables, columns, keys, indexes, identity/default/computed facts | W-CFG-01, W-CON-03, W-MAP-05 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-DES-02 | DES-02 | Design-time services, provider configuration code generator and complete scaffold/CLI flow with explicit mode | W-DES-01, W-CFG-01, W-MIG-01 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-MODE-01 | MODE-01 | Oracle compatibility-mode profile: enum, SQL/types/DDL/literals/paging/query/functions, generated values, transactions, migrations, scaffold, live evidence | W-SQL-01, W-MAP-01..05, W-MOD-01..03, W-QRY-01..07, W-UPD-01..04, W-MIG-01..02, W-DES-01..02 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-MODE-02 | MODE-02 | MySQL compatibility-mode profile with the same independent mode gate and live evidence | same as W-MODE-01 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
| W-MODE-03 | MODE-03 | SQL Server compatibility-mode profile with the same independent mode gate and live evidence | same as W-MODE-01 | [ ] | EF8 port implemented/adapted; branch acceptance pending final four-mode live, sample, package and tooling evidence. |
## 4. Evidence Ledger

| EV | Date | Branch | Work item / gate | Revision / package | Environment and scope | Result | Artifact / reference |
| --- | --- | --- | --- | --- | --- | --- | --- |
| EV-801 | 2026-12-23 | `efcore/8.0` | Branch setup and EF8 scope/API audit | Provider 8.0.0; EF Core 8.0.0; KingbaseConnector 0.2.1; .NET SDK 10.0.403; net8.0 | Branched from `efcore/9.0` `a714538`; no server required | Branch `efcore/8.0` created; target `net8.0`, `LangVersion` 12.0, EF range `[8.0.0,9.0.0)`, package/CI/tooling version 8.0.0. Active scope 41 P0 × four modes; EF8 lacks migration lock/precompiled/`EF.Parameter`; removed `KingbaseMigrationDatabaseLock`. | `Directory.Build.props`, `Directory.Packages.props`, `src/Kingbase.EntityFrameworkCore/`, `docs/` |
| EV-802 | 2026-12-23 | `efcore/8.0` | Offline port verification | Provider 8.0.0; EF Core 8.0.0; net8.0; Windows | Offline only; no server/credentials | Release build 0 warnings/0 errors; 135 unit + 177 functional + 504 specification = 816 passed, 0 skipped. Adapted EF8 APIs: history repository lock removal, migration command executor signatures, value generator `Create`, query compilation context without precompiled hooks, math translator explicit `SqlExpression`; tests adjusted for EF8 no `EF.Parameter` and no lock API. Added EF8-owned-model annotation fix selecting the principal property carrying identity metadata among shared-table column mappings. | `artifacts/ef8-build-5.log`, `artifacts/ef8-test-2.log`; `src/Kingbase.EntityFrameworkCore/Metadata/KingbaseAnnotationProvider.cs`, `src/Kingbase.EntityFrameworkCore/Migrations/`, `src/Kingbase.EntityFrameworkCore/ValueGeneration/KingbaseValueGeneratorSelector.cs`, `src/Kingbase.EntityFrameworkCore/Query/KingbaseQueryCompilationContext.cs` |
| EV-803 | 2026-12-23 | `efcore/8.0` | Four-mode live validation (in progress checkpoint) | Provider 8.0.0; EF Core 8.0.0; net8.0; KingbaseES V009R001C010; authorized schema | Live developer instances; User Secrets only; test-owned tables cleaned | Initial full EF8 live run: 145 passed / 157 total, 12 failed. Fix 1: owned/many-to-many tables lost identity DDL under EF8 table sharing; annotation provider now selects the property carrying identity metadata; targeted owned test 4/4 passed. Fix 2: EF8 does not translate empty inline collection `Contains`; tests now assert standard EF8 translation failure; targeted collection tests 8/8 passed. Final full rerun must be completed after this WIP checkpoint. | `artifacts/ef8-live-full-2.log`, `artifacts/ef8-live-owned-targeted2.log`, `artifacts/ef8-live-collections-targeted.log`, `artifacts/ef8-live-full-3.log` |
| EV-804 | 2026-12-23 | `efcore/8.0` | Preliminary package verification | Provider 8.0.0 packed; EF Core 8.0.0; net8.0; Windows | Local package feed; no live server | `verify_package.py` passed (net8.0, 3 dependencies, 4 modes); 11 script self-tests pass. PackageConsumer and final repack after docs pending. | `artifacts/ef8-pack-1.log`, `artifacts/ef8-verify-package-1.log` |
| EV-805 | 2026-12-23 | `efcore/8.0` | Tooling migration regeneration (in progress checkpoint) | Provider 8.0.0; EF Core 8.0.0; dotnet-ef 8.0.0; net8.0; Windows | Offline only | ToolingConsumer `Migrations/20261223091910_Initial*` regenerated with dotnet-ef 8.0.0; project builds 0 warnings/0 errors. Full four-mode live ToolingConsumer flow pending. | `tests/Kingbase.EntityFrameworkCore.ToolingConsumer/Migrations/`, `artifacts/ef8-tooling-build-4.log` |
