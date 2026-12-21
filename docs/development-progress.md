# Kingbase EF Core Development Progress

| Field | Value |
| --- | --- |
| Status | EF Core 10 implementation in progress; user scope amendment requires all four compatibility modes together in the same provider tree |
| Baseline date | 2026-12-21 |
| Current branch | `master` (documentation baseline only) |
| Based on | [Design](design.md) and [Feature matrix](feature-matrix.md) |
| Purpose | Living work-item checklist, gate checklist and evidence index |

This document is the single editable progress record. **Update existing rows in place. Do not
create a new progress report, daily log or completion list for each development batch.**
Checkboxes are the source of truth; there are no separate percentages or duplicated counters.

## 1. How to Read and Update This Checklist

| Mark | Meaning |
| --- | --- |
| `[ ]` | Not complete. This includes "in progress", "code written but tests pending" and "offline passed but live pending". |
| `[x] EV-###` | Complete and accepted on that branch; the referenced evidence-ledger row exists and proves the full acceptance criteria. |
| `N/A` | The row does not apply to that EF branch; the reason is stated in the row or design. |

Rules:

1. **Checkbox = accepted, not merely coded.** A feature work item may be ticked only after all
   acceptance criteria for its feature ID in the [feature matrix](feature-matrix.md) are met for
   that branch. Coding or an optimistic test alone stays `[ ]`.
2. **One row forever.** Find the existing work item row, update its branch cell and Notes
   column. Never append a second completion row for the same work item. Add an `EV-###` row to
   the evidence ledger before or with a tick.
3. **Evidence reference is mandatory.** Replace `[ ]` with `[x] EV-###`; explain partial work,
   blockers or superseded evidence in Notes. When an accepted item is re-run after a relevant
   change, append a new evidence row and update the reference in the same cell; do not erase
   the old evidence row.
4. **Blocked work is not ticked.** Keep `[ ]` and start Notes with `BLOCKED: cause; owner`.
   Keep "in progress" work unticked and describe the next missing gate in Notes.
5. **Gates roll up.** Tick a milestone or release gate only when its stated condition is fully
   met. A branch feature cell covers implementation, offline tests and live tests required by
   that feature's acceptance criteria on that branch; branch-level suites, package, tooling
   and CI are separately gated below.
6. **Do not duplicate status.** The feature matrix owns scope and acceptance text; this file
   owns the checkboxes and evidence references. The design owns behavior decisions.
7. **Branch ownership.** This `master` copy is the initial plan. When a version branch is cut,
   copy this file onto that branch, keep only its own branch column for version-branch work
   plus the shared baseline items/evidence, and remove other branches' work evidence. Maintain
   that copy as the live record for that branch. Do not mark another branch's cells or copy
   its live evidence as this branch's acceptance.
8. **No credentials or machine-specific paths.** Evidence uses repository-relative artifact
   paths and safe allowlisted configuration descriptions. Never record passwords, connection
   strings or User Secrets values.

### At a glance (edit these boxes in place)

- [x] `DOC-01` Design baseline written: [design.md](design.md) (`EV-001`).
- [x] `DOC-02` Feature inventory written: [feature-matrix.md](feature-matrix.md) (`EV-001`).
- [x] `DOC-03` This living checklist written (`EV-001`).
- [x] `DEP-01` `KingbaseConnector` 0.2.0 availability checked on NuGet (`EV-002`).
- [ ] Design and P0 scope reviewed and approved (`GOV-01`).
- [x] Provider source or test projects exist (`BASE-02`, `EV-013`).
- [x] CI workflow exists (`BASE-03`, `EV-014`).
- [x] Any version branch exists (`efcore/10.0`, `EV-013`).
- [ ] Any feature is accepted.
- [ ] Any package is published.

## 2. Milestones

| Done | Milestone | Target outcome | Exit condition |
| --- | --- | --- | --- |
| [ ] | M0 - Design and scope approval | Approved P0 baseline and resolved prerequisites | `GOV-01` checked, all `PRE-*` blockers either resolved or explicitly accepted with a scope decision |
| [ ] | M1 - EF 10 scaffold and vertical slice | On `efcore/10.0`: buildable provider and minimal end-to-end PostgreSQL-mode CRUD | `SETUP-01` and `SETUP-02` EF 10 cells checked; Release build and one offline SQL-assertion plus live model -> options -> connection -> insert/query path recorded in the evidence ledger |
| [ ] | M2 - EF 10 P0 implementation and offline verification | Every EF 10 P0 work item implemented across all four modes with its required offline evidence, without false live claims | For each of the 41 EF 10 feature rows, implementation and required offline test evidence are recorded in Notes/evidence; any remaining live-required acceptance item is explicitly listed; no EF 10 work item is unstarted. Feature cells stay `[ ]` until their full acceptance criteria including live evidence are met. |
| [ ] | M3 - EF 10 live, tooling, package and CI acceptance | EF 10 accepted on the declared profiles for all four compatibility modes | All 41 EF 10 feature cells checked with evidence; `BR-G1` through `BR-G7` EF 10 cells checked: baseline, feature coverage, live profile per mode, package consumer, tooling, hosted CI and docs |
| [ ] | M4 - EF 9 and EF 8 independent delivery | Each older EF branch is a self-contained provider with its own acceptance evidence | All 41 P0 feature cells checked for EF 9 and EF 8; EF 9 and EF 8 cells of `SETUP-01` through `SETUP-03` and `BR-G1` through `BR-G7` checked for each branch |
| [ ] | M5 - Release readiness | Stable package ready for authorized publication | For the branch being released: `BR-G8` checked; version/tag/package audit recorded; explicit user authorization recorded; applicable prerequisite rows resolved |

Milestones M1-M5 are executed on version branches, not on the docs-only `master` baseline.
After the M1 EF 10 vertical slice, thin EF 9 and EF 8 spikes may run early to expose API
differences; they do not close any branch cell or M4, which still requires each branch's full
independent acceptance.

## 3. Prerequisites and Open Decisions

| Done | ID | Prerequisite / decision | Needed by | Resolution condition |
| --- | --- | --- | --- | --- |
| [ ] | PRE-01 | Design, P0 mode scope, feature inventory and branch delivery approach approved | M0, all implementation | `GOV-01` checked; any scope change is first reflected in the design and feature matrix |
| [ ] | PRE-02 | Package ID/prefix and NuGet owner/Trusted Publishing policy confirmed | First package publication | Exact package ID and publishing owner/permissions recorded in the repository docs; no secrets committed |
| [ ] | PRE-03 | Authorized KingbaseES V9 PostgreSQL-compatibility-mode environment and pre-provisioned test schema available per required branch/platform | Live acceptance and M3/M4 | Connection details kept in User Secrets/CI secrets; operator confirms permitted test objects and cleanup scope; environment fingerprint recorded in evidence |
| [ ] | PRE-04 | Remote repository/branch/tag permissions and CI enablement confirmed | Branch creation, hosted CI, release | Remote and branch protection/workflow permissions confirmed; no push/tag/publish without explicit authorization |
| [x] | DEP-01 | `KingbaseConnector` 0.2.0 is available from NuGet at the baseline | Dependency restore | NuGet flat-container index returned `0.2.0` (`EV-002`); provider package ID was not present (not a reservation) |

## 4. Baseline and Cross-Branch Setup

These items establish repository infrastructure. They stay `[ ]` until committed and verified;
the documentation rows are the only checked items in this initial baseline.

| Done | ID | Work item | Feature IDs | Design | Depends on | Completion evidence |
| --- | --- | --- | --- | --- | --- | --- |
| [x] | DOC-01 | Write the provider design, architecture, boundaries and decisions | All | All | - | `docs/design.md` exists in English and links the feature matrix and this checklist (`EV-001`) |
| [x] | DOC-02 | Write the stable feature inventory with tiers, modes and acceptance criteria | All | All | - | `docs/feature-matrix.md` exists in English; 57 IDs and 41 P0 rows are present after the walkthrough expansion and user mode-scope amendment (`EV-001`, `EV-003`) |
| [x] | DOC-03 | Write this living progress checklist | All | All | - | This file exists with work-item/gate checkboxes and evidence-ledger rules (`EV-001`) |
| [ ] | GOV-01 | Review/approve design, P0 scope, mode order, package ID, primary deployment decision | All | All | DOC-01..03 | Review outcome recorded in the design decision register and this row ticked with an evidence row |
| [ ] | BASE-01 | Add repository hygiene and central build files: `.gitignore` (including `artifacts/`, `bin/`, `obj/`), `.gitattributes`, `Directory.Build.props`, `Directory.Packages.props`, `global.json` pinning the .NET 10 build SDK | All | §4.4 | GOV-01 | Default branch target builds with expected standards; `.slnx` builds use the pinned .NET 10 SDK; build/package artifacts are ignored; `git check-ignore` and clean-tree checks recorded |
| [x] EV-013 | BASE-02 | Create EF 10 baseline provider/test solution scaffold: provider project, unit/functional/specification tests, `TestUtilities`, standalone consumer/tooling/live projects, `Kingbase.EntityFrameworkCore.slnx`, README skeleton | CFG-01, CFG-02 | §4.1, §4.4, §8.1 | BASE-01 | `dotnet build Kingbase.EntityFrameworkCore.slnx -c Release` succeeds with 0 warnings/0 errors on `net10.0`; standalone projects are outside the default solution; package metadata and EF/KingbaseConnector ranges match design |
| [x] EV-014 | BASE-03 | Add `.github/workflows/ci-cd.yml` and package-verification script for Windows/Ubuntu offline checks, pack validation, stable tag matching and publisher separation | All P0 gates | §4.5, §10.4 | BASE-02 | Local equivalent commands pass; workflow syntax validated; branch/tag/version guards have negative tests; hosted run result recorded when remote is enabled |
| [x] EV-014 | BASE-04 | Scaffold standalone `PackageConsumer` and `ToolingConsumer` projects with local-feed restore and no provider `ProjectReference`; scaffold standalone opt-in `LiveTests` with User Secrets key names | All P0 tests | §7.5, §10.1-§10.3 | BASE-02 | Each project builds independently; PackageConsumer verifies expected package ID/version/TFM/dependency ranges and runs a smoke flow from the packed nupkg; live tests are skipped without the opt-in switch and load no secrets otherwise |
| [ ] | DOC-04 | Write package guide/README: install and version mapping, explicit mode and schema opt-in, driver settings ownership, EF Design requirement, schema/deletion limits, P0 supported/unsupported features, migration/portable-lock notes | All | §1.3, §4.4, §5, §8 | GOV-01, implementation details as they land | Docs match actual API/tests; no unsupported feature advertised; no credentials or machine paths; links valid |
| [ ] | ENV-01 | Prepare live-test configuration outside the repository: authorized V9 PG-mode server/schema and `ConnectionStrings:KingbasePostgreSql` User Secret; record environment fingerprint separately from secrets | All P0 live tests | §10.2 | PRE-03 | Environment fingerprint and authorized test scope recorded; credentials absent from repo/logs; a connectivity/setup check succeeds |

## 5. P0 Work Items by Feature ID

Each row maps one-to-one to a P0 feature ID. The feature row in the
[feature matrix](feature-matrix.md) defines the full acceptance criteria; the Deliverable column
below is the short execution scope. Tick a branch cell `[x] EV-###` only when that branch's
feature acceptance is complete. For EF 9/EF 8 the cell includes porting the behavior and
obtaining that branch's own tests/evidence.

### 5.1 Configuration, connections, diagnostics and SQL

| Work item | Feature | Deliverable | Depends on | EF 10 | EF 9 | EF 8 | Notes / evidence |
| --- | --- | --- | --- | --- | --- | --- | --- |
| W-CFG-01 | CFG-01 | Provider-owned mode enum, `UseKingbase` string/connection overloads (generic and non-generic), `EnableKingbaseSchemaManagement`, input validation | BASE-02 | [ ] | [ ] | [ ] | Offline: all four modes, public overloads, enum/schema validation and no-network checks pass; live pending (EV-004). |
| W-CFG-02 | CFG-02 | Provider identity, relational service registration and `Database.IsKingbase()` | W-CFG-01 | [ ] | [ ] | [ ] | Offline: provider service graph, IsKingbase true/false and real context model/query/DDL flows pass (EV-004). |
| W-CFG-03 | CFG-03 | Service-provider/model/compiled-query cache identity including mode and schema-scope rules | W-CFG-01, W-CFG-02 | [ ] | [ ] | [ ] | Offline: extension identity/hash and model-cache-key mode/schema separation tested; compiled-query live pending (EV-004). |
| W-CON-01 | CON-01 | Provider-owned connection creation, mode normalization, conflict rejection and configuration preservation | W-CFG-01 | [ ] | [ ] | [ ] | Offline: normalization of omitted/Auto, conflict rejection and setting preservation tested; live connect pending (EV-004). |
| W-CON-02 | CON-02 | Supplied connection validation, no-rewrite rule, ownership/disposal and driver-checked server mismatch | W-CON-01 | [ ] | [ ] | [ ] | Offline: supplied connection no-rewrite/validation/ownership tests; driver server-mismatch live pending (EV-004). |
| W-CON-03 | CON-03 | Connection lifecycle, failed-open/cancel cleanup, no network I/O during model/script generation, no driver-layer duplication | W-CON-01, W-CON-02 | [ ] | [ ] | [ ] | Offline: options/model/script generation no-connection tests; live lifecycle, failure and cancellation pending (EV-004). |
| W-SQL-01 | SQL-01 | Identifier quoting, schema qualification, parameter names and schema-scoped DDL identifier rules | W-CFG-01 | [ ] | [ ] | [ ] | Offline: identifier quoting/schema qualification tests across modes; live quoted-identifier model pending (EV-004). |
| W-SQL-02 | SQL-02 | Parameter binding, typed NULLs, invariant literal/escaping generation and no secret/value logging through provider | W-SQL-01 | [ ] | [ ] | [ ] | Offline: literal escaping, typed NULL and driver parameter type tests across modes; live round-trip/log redaction pending (EV-004). |
| W-DIA-01 | DIA-01 | Standard EF diagnostics/logging/interceptors, query-tag emission and no provider-added sensitive data | W-SQL-02, W-CON-03, W-QRY-01 | [ ] | [ ] | [ ] | Partial offline: TagWith query-tag SQL shape and default LogTo trace capture during model/script/query-tag generation tested across modes with secret redaction assertions (EV-009, EV-027); command-interceptor and live execution evidence pending. |

### 5.2 Type mappings and model

| Work item | Feature | Deliverable | Depends on | EF 10 | EF 9 | EF 8 | Notes / evidence |
| --- | --- | --- | --- | --- | --- | --- | --- |
| W-MAP-01 | MAP-01 | Boolean/integer mappings and exact range enforcement (including `ulong` as `numeric(20,0)`) | W-SQL-01 | [ ] | [ ] | [ ] | Offline: boolean/integer/ulong mappings, parameters, literals and range/precision tests; live min/max round-trip pending (EV-004). |
| W-MAP-02 | MAP-02 | Decimal/floating mappings, precision/scale bounds and no silent rounding | W-SQL-01 | [ ] | [ ] | [ ] | Offline: decimal/floating profile, facet, invalid-precision and scale>precision rejection tests; non-finite SQL literals are PG-only and rejected in other modes pending live proof (EV-004, EV-015, EV-020); live parameter NaN/Infinity/boundary evidence pending. |
| W-MAP-03 | MAP-03 | Text/binary/Guid mappings and length/fixed-length/Unicode-as-encoding facet rules | W-SQL-01 | [ ] | [ ] | [ ] | Offline: text/binary/Guid mappings, escaping, NUL rejection, fixed-length-without-length, invalid length facet and mode-specific binary hex literal tests (decode/hextoraw/X/0x) (EV-004, EV-015, EV-020); live overflow/fixed-length round-trip pending. |
| W-MAP-04 | MAP-04 | Temporal mappings, Kind/offset rules, precision bounds and interval/date/time round-trips | W-SQL-01 | [ ] | [ ] | [ ] | Offline: temporal mappings/precision/Kind validation and precision-7/UTC-Local rejection tests (EV-004, EV-015); live leap/offset/negative-interval/precision-0-6 evidence pending. |
| W-MAP-05 | MAP-05 | Nullable/typed NULL behavior, value converters, enum conversions and explicit store-type validation | W-MAP-01..04, W-SQL-02 | [ ] | [ ] | [ ] | Offline: typed NULLs, explicit store-type (including unsupported `json`) rejection, string/integer enum converters and facet rejection tested across modes (EV-004, EV-009, EV-015); live converter round-trip pending. |
| W-MOD-01 | MOD-01 | Conventions and validation for tables/columns/PK/composite keys/FKs with the P0 actions/unique/check/indexes | W-CFG-02, W-MAP-05 | [ ] | [ ] | [ ] | Offline: all-mode DDL tests cover composite PK/FK, Cascade/Restrict/SetNull/NoAction, unique/check constraints, single/composite indexes and SetDefault rejection before SQL (EV-004, EV-016); live constraint enforcement pending. |
| W-MOD-02 | MOD-02 | Relationships, owned types, many-to-many skip navigations and TPH mapping | W-MOD-01 | [ ] | [ ] | [ ] | Offline: relationship/FK, owned, many-to-many skip-navigation and TPH DDL/query SQL tested across all modes (EV-009, EV-011); live graph round-trip and tracking pending. |
| W-MOD-03 | MOD-03 | Defaults, identity, computed columns, comments and explicit concurrency metadata | W-MOD-01 | [ ] | [ ] | [ ] | Offline: DDL identity/default/computed/comments/alter tests; SQLServer comments use `MS_Description` extended properties with add/update guards, including alter-column comment coverage (EV-004, EV-019, EV-026); live comment/default/computed/concurrency readback pending. |

### 5.3 Queries

| Work item | Feature | Deliverable | Depends on | EF 10 | EF 9 | EF 8 | Notes / evidence |
| --- | --- | --- | --- | --- | --- | --- | --- |
| W-QRY-01 | QRY-01 | Primitive query SQL pipeline: projection/filter/logic/arithmetic/conversions/null semantics and global filters | W-MAP-05, W-SQL-02, W-CON-03 | [ ] | [ ] | [ ] | Offline: primitive projection/filter/null/arithmetic SQL shapes tested; live query matrix and global-filter coverage pending (EV-004). |
| W-QRY-02 | QRY-02 | Joins, correlated subqueries, Any/All, grouping/aggregates and set operations | W-QRY-01 | [ ] | [ ] | [ ] | Offline: JOIN/EXISTS/Any/All, GROUP BY aggregates, UNION and DISTINCT SQL shapes tested across modes (EV-009); live result semantics pending. |
| W-QRY-03 | QRY-03 | Ordering, Distinct, Skip/Take, offset-only paging and empty pages | W-QRY-01 | [ ] | [ ] | [ ] | Offline: ordering/Skip/Take pagination shapes across modes tested; live distinct/offset-only/empty-page semantics pending (EV-004). |
| W-QRY-04 | QRY-04 | Bounded string/math/temporal function translations with semantic verification and explicit final supported overload list | W-QRY-01, W-MAP-04 | [ ] | [ ] | [ ] | Offline: bounded string/math/temporal SQL shape tests across all modes, unlisted overload rejection and final overload list in README (EV-004, EV-011); live NULL/empty/boundary/rounding semantics pending. |
| W-QRY-05 | QRY-05 | Include/ThenInclude, tracking modes, identity resolution/fixup and split queries | W-QRY-01, W-QRY-02 | [ ] | [ ] | [ ] | Partial offline: Include/AsSplitQuery SQL translation tested (EV-009); live tracking/fixup/split-query and ThenInclude semantics pending. |
| W-QRY-06 | QRY-06 | Raw SQL query/execute APIs, parameterization, composition rules and materialization | W-QRY-01, W-SQL-02 | [ ] | [ ] | [ ] | Partial offline: FromSqlInterpolated composition keeps primitives parameterized across modes (EV-009); live ExecuteSql/materialization tests pending. |
| W-QRY-07 | QRY-07 | Primitive collection Contains without native array requirements; reject forced array modes clearly | W-QRY-01, W-MAP-01, W-MAP-03, W-MAP-04 | [ ] | [ ] | [ ] | Offline: MultipleParameters scalar IN expansion tested for int/string/Guid/DateOnly/decimal/DateTimeOffset arrays and EF.Parameter rejection in every mode (EV-004, EV-021); live collection execution pending. |

### 5.4 Writes and transactions

| Work item | Feature | Deliverable | Depends on | EF 10 | EF 9 | EF 8 | Notes / evidence |
| --- | --- | --- | --- | --- | --- | --- | --- |
| W-UPD-01 | UPD-01 | Inserts, identity/default/computed generated-value readback and chosen readback path | W-MAP-05, W-SQL-02, W-MOD-03, W-CON-03 | [ ] | [ ] | [ ] | Offline: INSERT ... RETURNING shape for PG/Oracle/MySQL and `OUTPUT INSERTED` shape for SQLServer, plus generated-key annotation tests (EV-004, EV-028); live identity/default/computed readback pending and Oracle/MySQL readback semantics require live profile proof. |
| W-UPD-02 | UPD-02 | Updates/deletes, original-value predicates, concurrency-token handling and affected-row errors | W-SQL-01, W-MAP-05, W-MOD-03 | [ ] | [ ] | [ ] | Offline: PG `RETURNING 1`, SQLServer `OUTPUT 1`, and Oracle/MySQL no-result affected-row update/delete shapes (no invalid `RETURNING 1`), plus original-key predicates tested (EV-004, EV-028, EV-029); live concurrency-token/stale-row behavior pending and Oracle/MySQL readback semantics require live profile proof. |
| W-UPD-03 | UPD-03 | SaveChanges graph ordering, transaction failure rollback, DbUpdateException inner errors and single-command batch enforcement | W-UPD-01, W-UPD-02, W-TXN-01 | [ ] | [ ] | [ ] | Partial: single-command batch factory and MaxBatchSize rejection tested; graph ordering, rollback and exception-entry live tests pending. |
| W-UPD-04 | UPD-04 | ExecuteUpdate/ExecuteDelete using the branch-specific setter API and single set-based DML | W-SQL-01, W-SQL-02, W-QRY-01 | [ ] | [ ] | [ ] | Partial: EF base set-based pipeline and live ExecuteUpdate/ExecuteDelete tests are present (skipped); dedicated offline SQL-shape tests pending. |
| W-TXN-01 | TXN-01 | Local explicit/implicit transactions, commit/rollback/disposal and `UseTransaction` validation | W-CON-03 | [ ] | [ ] | [ ] | Partial: base EF transaction pipeline; live tests written (skipped) for explicit transactions; UseTransaction ownership validation pending. |
| W-TXN-02 | TXN-02 | Savepoints, partial rollback, isolation-level pass-through and unsupported-level error behavior | W-TXN-01 | [ ] | [ ] | [ ] | Partial: live savepoint/partial-rollback test written (skipped); isolation-level pass-through/error tests pending. |
| W-TXN-03 | TXN-03 | Failure/cancellation/unknown-outcome safety, no automatic retry or replay, DDL/migration no-retry | W-CON-03, W-TXN-01, W-UPD-03 | [ ] | [ ] | [ ] | Pending: EF default non-retrying strategy is in use; dedicated cancellation/unknown-outcome/cleanup-failure tests are still missing. |

### 5.5 Schema, migrations and design-time

| Work item | Feature | Deliverable | Depends on | EF 10 | EF 9 | EF 8 | Notes / evidence |
| --- | --- | --- | --- | --- | --- | --- | --- |
| W-SCH-01 | SCH-01 | Schema-management opt-in, current-schema probe, scope validation and no database/schema/user DDL | W-CFG-01, W-SQL-01, W-CON-03 | [ ] | [ ] | [ ] | Offline: opt-in, scope/out-of-scope, EnsureDeleted and no database/schema/user DDL tests; live mismatch probe tests written but skipped (EV-004). |
| W-SCH-02 | SCH-02 | EnsureCreated/CreateTables/GenerateCreateScript/read-only checks and EnsureDeleted rejection | W-SCH-01, W-SCH-03 | [ ] | [ ] | [ ] | Offline: deterministic GenerateCreateScript, opt-in, HasData script and EnsureDeleted rejection tested (EV-004, EV-009); live EnsureCreated/missing-schema tests written but skipped. |
| W-SCH-03 | SCH-03 | DDL/create-script generation for P0 tables, columns, comments, defaults, identity, computed columns, keys, constraints, indexes and seed data | W-SCH-01, W-MAP-05, W-MOD-01, W-MOD-02, W-MOD-03 | [ ] | [ ] | [ ] | Offline: all-mode DDL scripts cover rich composite-key/FK-action/unique/check/index model, defaults, identity, computed columns, comments (mode-specific incl SQLServer extended properties), create/alter/index shapes and HasData seed INSERT; live rich-model comparison pending (EV-004, EV-009, EV-016, EV-019). |
| W-MIG-01 | MIG-01 | Migrations SQL for the design §7.3 operation set, verbatim raw-SQL pass-through, idempotent scripts, down migrations and unsupported-operation errors before execution | W-SCH-03, W-MOD-03 | [ ] | [ ] | [ ] | Offline: operation SQL tests, raw SQL verbatim, unsupported-op and FK SetDefault rejection before SQL, data Insert/Update/Delete model resolution with scoped tables and Oracle bool literal conversion tested; live up/down/idempotent execution pending (EV-004, EV-006, EV-009, EV-016). |
| W-MIG-02 | MIG-02 | History repository, migrator flow, EF 9/10 migration lock, EF 8 serialized-migration contract and pending-model protection | W-MIG-01, W-SCH-01, W-TXN-01 | [ ] | [ ] | [ ] | Offline: history scope/create/insert, mode-specific create-if-not-exists (Oracle EXECUTE IMMEDIATE/SQLCODE -955, SQLServer OBJECT_ID guard, PG/MySQL IF NOT EXISTS), Oracle dynamic idempotent blocks, SQLServer Unicode `N'...'` history/guard/rename literals and mode-specific transaction-start statements tested; live lock/history-after-success/pending-model tests pending (EV-004, EV-006, EV-018, EV-023, EV-025). |
| W-DES-01 | DES-01 | Public metadata/catalog reverse engineering model for tables, columns, keys, indexes, identity/default/computed facts | W-CFG-01, W-CON-03, W-MAP-05 | [ ] | [ ] | [ ] | Partial: design-time services and catalog-based model factory implemented; live catalog/scaffold evidence for included metadata and unsupported-type reporting pending. |
| W-DES-02 | DES-02 | Design-time services, provider configuration code generator and complete scaffold/CLI flow with explicit mode | W-DES-01, W-CFG-01, W-MIG-01 | [ ] | [ ] | [ ] | Offline: design-time services/code generator tested; packed ToolingConsumer migrations add/script compile and idempotent script verified; live update/scaffold pending (EV-006). |

### 5.6 Compatibility-mode profiles (promoted to P0 by user scope amendment)

These rows are delivered in the same provider tree/package and EF version branch as every other
P0 row. They do not reopen per-mode provider branches or packages.

| Work item | Feature | Deliverable | Depends on | EF 10 | EF 9 | EF 8 | Notes / evidence |
| --- | --- | --- | --- | --- | --- | --- | --- |
| W-MODE-01 | MODE-01 | Oracle compatibility-mode profile: enum, SQL/types/DDL/literals/paging/query/functions, generated values, transactions, migrations, scaffold, live evidence | W-SQL-01, W-MAP-01..05, W-MOD-01..03, W-QRY-01..07, W-UPD-01..04, W-MIG-01..02, W-DES-01..02 | [ ] | [ ] | [ ] | Offline: Oracle-specific type, literal, parameter, DML, query and DDL tests pass; Oracle history guards use dynamic SQL/q-quote blocks and scripts use `SET TRANSACTION READ WRITE` (EV-004, EV-018); live Oracle-mode profile and PL/SQL execution evidence pending. |
| W-MODE-02 | MODE-02 | MySQL compatibility-mode profile with the same independent mode gate and live evidence | same as W-MODE-01 | [ ] | [ ] | [ ] | Offline: MySQL-specific quoting, literal, parameter, DML, query and DDL tests pass; live MySQL-mode profile evidence pending (EV-004). |
| W-MODE-03 | MODE-03 | SQL Server compatibility-mode profile with the same independent mode gate and live evidence | same as W-MODE-01 | [ ] | [ ] | [ ] | Offline: SQL Server-specific quoting, literal, parameter, DML, query and DDL tests pass; comments emit `sp_addextendedproperty`/`sp_updateextendedproperty` with `MS_Description` (EV-004, EV-019); live SQL Server-mode profile evidence pending. |

## 6. Version Branch Setup and Release Gates

Create a version branch only after `GOV-01`. A branch must have its own complete tree and
evidence. The branch setup items are prerequisites for the gates below.

| Done | ID | Setup item | EF 10 | EF 9 | EF 8 | Notes / evidence |
| --- | --- | --- | --- | --- | --- | --- |
| [ ] | SETUP-01 | Branch `efcore/<major>.0` exists and is self-contained; no cross-branch project/source references | [x] EV-013 | [ ] | [ ] | EF 10 branch `efcore/10.0` exists and contains the self-contained provider/test tree (EV-013); EF 9/8 branches pending. |
| [ ] | SETUP-02 | Branch properties match §8.1: TFM `net10.0`/`net9.0`/`net8.0`, matching `LangVersion`, `Version` and bounded EF dependency range; `KingbaseConnector` `[0.2.0,0.3.0)`; solution/project scaffold includes provider, unit/functional/specification tests and standalone consumers/live projects | [x] EV-013 | [ ] | [ ] | EF 10 matches TFM/version/ranges and includes UnitTests, FunctionalTests, SpecificationTests, TestUtilities, PackageConsumer, ToolingConsumer and LiveTests (EV-013); EF 9/8 pending. |
| [ ] | SETUP-03 | Branch CI uses the pinned .NET 10 build SDK for `.slnx`, installs the .NET 8/9/10 toolchains and runs tests on the branch target runtime, with branch/tag triggers; remote run permissions are confirmed | [ ] | [ ] | [ ] | - |

Gate columns: branch cells are `[ ]` until the gate is evidenced for that branch. `N/A` is not
expected for P0 gates; EF 8 differs only where the row states its version-specific rule.

| Done | Gate | Completion condition | EF 10 | EF 9 | EF 8 | Notes / evidence |
| --- | --- | --- | --- | --- | --- | --- |
| [ ] | BR-G1 | Offline baseline: Release build has 0 warnings/0 errors; default solution tests, selected relational specification tests and package-format checks pass; no live server required | [x] EV-013 | [ ] | [ ] | EF 10 offline baseline passed: 0 warnings/0 errors; 43 unit + 88 functional + 508 relational specification tests passed; package format/consumer verified (EV-005, EV-012, EV-013); EF 9/8 pending. |
| [ ] | BR-G2 | Feature coverage: every P0 feature cell (41 rows in section 5) is checked for this branch; the evidence ledger covers each feature's full acceptance criteria | [ ] | [ ] | [ ] | - |
| [ ] | BR-G3 | Consolidated live profile gate: each declared KingbaseES V9 compatibility-mode profile (`PostgreSql`, `Oracle`, `MySql`, `SqlServer`) has its own environment fingerprint, full live conformance evidence and test-owned cleanup recorded for this branch | [ ] | [ ] | [ ] | - |
| [ ] | BR-G4 | Package acceptance: exact candidate nupkg passes content/TFM/dependency/README verification and isolated `PackageConsumer` restore/run using only the local feed plus public NuGet packages | [x] EV-014 | [ ] | [ ] | EF 10 candidate passed `verify_package.py` structure/TFM/dependencies/README checks and isolated PackageConsumer from local feed (EV-005, EV-012, EV-014); no NuGet publication. |
| [ ] | BR-G5 | Tooling acceptance: isolated `ToolingConsumer` runs scaffold, migrations add, script and database update successfully against the packed provider package | [ ] | [ ] | [ ] | Partial offline on EF 10: packed-package `migrations add`, generated migration compile, script and idempotent script verified (EV-006); live `database update` and scaffold pending. |
| [ ] | BR-G6 | Hosted CI: a Windows + Ubuntu branch push/PR run passes with this branch's own tree, the pinned .NET 10 build SDK and the branch target test runtime; or the unavailable-platform exception is explicitly recorded without calling it a pass | [ ] | [ ] | [ ] | - |
| [ ] | BR-G7 | Documentation: branch README/package guide, feature notes, migration limits (EF 8 lock absence, EF 9/10 lock behavior), supported modes/TFMs and progress evidence are consistent and complete | [ ] | [ ] | [ ] | - |
| [ ] | BR-G8 | Release decision: version/tag/branch checks pass; independent review has no unresolved Critical/Important finding; explicit user authorization for tag/push/publication is recorded | [ ] | [ ] | [ ] | - |

For EF 8, `BR-G2`/`BR-G3` must include the no-migration-lock limitation tests and documented
single-runner contract. For EF 9 and EF 10, they must include lock and pending-model checks.
For all branches, `BR-G8` remains unchecked until a release is actually authorized.

### Branch-specific porting checks (per branch)

These checkboxes are updated in each branch's own copy after that branch is created. They do not
replace the feature or gate checkboxes.

| Check | EF 8 | EF 9 | EF 10 | Notes / evidence |
| --- | --- | --- | --- | --- |
| Target TFM, `LangVersion`, package version and EF major range match the branch matrix | [ ] | [ ] | [ ] | - |
| Build uses the pinned .NET 10 SDK (`.slnx`) and tests execute on this branch's target runtime; older-SDK-only builds are not accepted | [ ] | [ ] | [ ] | - |
| Options/service registration compiles and resolves against this EF major's real signatures | [ ] | [ ] | [ ] | - |
| Query SQL generator and translator providers compile and pass branch SQL tests for this EF major | [ ] | [ ] | [ ] | - |
| Primitive collection parameter and `EF.Constant`/`EF.Parameter` availability/behavior verified for this branch/patch | [ ] | [ ] | [ ] | - |
| `ExecuteUpdate`/`ExecuteDelete` setter API matches this EF major and passes offline/live tests | [ ] | [ ] | [ ] | - |
| Migrations SQL generator and history API match this EF major; EF 8 lock limitation or EF 9/10 lock implemented and tested | [ ] | [ ] | [ ] | - |
| Migrations raw-SQL pass-through, unsupported-operation guard and (P1) bundle boundary match this EF major | [ ] | [ ] | [ ] | - |
| Diagnostics/logging/interceptor/query-tag behavior and redaction match this EF major | [ ] | [ ] | [ ] | - |
| Seeding/pending-model behavior matches this EF major (EF 8 no callbacks; EF 9/10 callbacks remain P1 and pending checks stay enabled) | [ ] | [ ] | [ ] | - |
| Specification Tests package and selected test classes match this EF major and are recorded | [ ] | [ ] | [ ] | - |
| PackageConsumer and ToolingConsumer use this branch's TFM/package version and run against the packed candidate | [ ] | [ ] | [ ] | - |
| Live profile evidence is fresh for this branch and client TFM; no evidence copied from another branch | [ ] | [ ] | [ ] | - |

## 7. Post-P0 Backlog (Not Active)

These are not in the active checklist and must not block or be counted in P0 progress. Promote an
item by changing its tier/scope in the [feature matrix](feature-matrix.md) and design first,
then add its work item and acceptance criteria to this document.

| Feature ID | Capability | Tier | Promotion prerequisite |
| --- | --- | --- | --- |
| MOD-04 | TPT/TPC, entity splitting and advanced inheritance | P1 | P0 model/DDL/CRUD accepted; per-shape design/tests |
| MOD-05 | Keyless entity types and query-only mappings (views/table-valued functions/SQL queries) | P1 | P0 model/query/CLI accepted; per-shape read-only model/query tests |
| QRY-08 | EF 10 named query filters with selective disable/dynamic values | P1 | EF 10 baseline accepted; EF 10-only query design/tests |
| QRY-09 | Precompiled queries and bounded NativeAOT/trimming profile | P1 | Official EF 9/10 support verified per branch; publish profile and consumer tests |
| UPD-05 | Multi-row/multi-command batch optimization | P1 | P0 write correctness accepted; rollback/generated-value proof and benchmark |
| TXN-04 | Opt-in transient retry execution strategy | P1 | Error taxonomy and allowlist verified live; no-retry invariants tests |
| TXN-05 | Single-resource ambient `TransactionScope` support | P1 | Enlistment/ownership/cleanup design and live evidence |
| MIG-03 | EF 9/10 runtime seeding callbacks | P1 | EF 9/10 P0 migrations accepted; lifecycle/failure semantics verified |
| MIG-04 | Migration bundles and deployable migration artifacts | P1 | P0 migrations/tooling accepted; bundle generation/execution on the declared profile |
| ADV-01 | Sequences and sequence-backed values | P1 | P0 keys accepted; sequence/HiLo design and concurrency evidence |
| ADV-02 | Compiled models and lazy-loading proxies | P1 | P0 model accepted; per-branch generation/consumption evidence |
| ADV-03 | Advanced reverse engineering for views, expression indexes and constraints | P1 | P0 DES accepted; metadata/view/expression-index contract |
| ADV-04 | Native JSON, arrays, enums, ranges and composite/domain mappings | P1 | Per-family mapping/parameter/query/live evidence; QRY-07 integration |
| ADV-05 | Stored-procedure write mappings | P2 | Explicit reprioritization and driver/server capability audit |
| ADV-06 | Bulk COPY integration and LOB streaming paths | P2 | Explicit reprioritization and EF ownership/error contract |
| ADV-07 | `HasDbFunction`/UDF mappings and provider-specific `EF.Functions` | P2 | Explicit reprioritization; CLR/parameter/result mapping and schema-qualified function contract |

## 8. Evidence Ledger

Append one row for each distinct acceptance/verification event. Evidence references in
checkboxes point here. Do not put secrets or full connection strings in this table. Raw logs,
TRX files and nupkgs belong in ignored `artifacts/`; the artifact path is repository-relative.

| EV | Date | Branch | Work item / gate | Revision / package | Environment and scope | Result | Artifact / reference |
| --- | --- | --- | --- | --- | --- | --- | --- |
| EV-001 | 2026-12-21 | `master` | DOC-01, DOC-02, DOC-03 | Documentation baseline (uncommitted working tree) | Documentation authoring and walkthrough only; no build, package or live database run | Added English design, feature matrix and living checklist, then revised them after the completeness walkthrough: package/namespace identity fixed; DIA-01, MOD-05, MIG-04 and ADV-07 added; FK actions, migration operations/raw SQL, schema-absence behavior, EF 10 -> 9 -> 8 ordering and the independent .NET 10 build SDK for `.slnx` (net8/net9 target runtimes) clarified. Inventory is now 57 IDs / 38 P0. | `docs/design.md`, `docs/feature-matrix.md`, `docs/development-progress.md` |
| EV-002 | 2026-12-21 | `master` | DEP-01, PRE-02 availability check | `KingbaseConnector` 0.2.0; provider ID check | Public NuGet flat-container endpoints checked; no credentials | `KingbaseConnector` index returned only `0.2.0`; `sharp.kingbase.entityframeworkcore` returned 404, meaning not present, not reserved | NuGet: `kingbaseconnector/index.json`; `sharp.kingbase.entityframeworkcore/index.json` |
| EV-003 | 2026-12-21 | `efcore/10.0` (working tree) | Scope amendment: MODE-01, MODE-02, MODE-03 promoted to P0; DOC-01/02/03 updated | Documentation working tree (pre-commit) | Documentation scope amendment; no build or live run | User scope amendment applied: all four concrete modes delivered together in the same provider tree/package; no per-mode branches/packages or PostgreSQL fallback; counts 41 P0 / 11 P1 / 5 P2; AGENTS, design, feature matrix and progress updated. | `AGENTS.md`, `docs/design.md`, `docs/feature-matrix.md`, `docs/development-progress.md` |
| EV-004 | 2026-12-21 | `efcore/10.0` (working tree) | Offline implementation checks for CFG, CON, SQL, MAP, MOD, QRY, UPD, TXN, SCH, MIG, DES, MODE work items | Provider 10.0.0 working tree; EF Core 10.0.0; KingbaseConnector 0.2.0; .NET SDK 10.0.403 | Offline Windows build/test; no Kingbase server or credentials used | `dotnet build Kingbase.EntityFrameworkCore.slnx -c Release` succeeded with 0 warnings/0 errors; `dotnet test ... -c Release --no-build` passed 39 unit + 55 functional tests, including mode-specific SQL/type/literal/parameter/DDL/update/query/design-time checks and unsupported-shape rejection. Live gates remain pending. | `artifacts/build-full.log`, `artifacts/test-full.log`; tests under `tests/Kingbase.EntityFrameworkCore.UnitTests` and `tests/Kingbase.EntityFrameworkCore.FunctionalTests` |
| EV-005 | 2026-12-21 | `efcore/10.0` (working tree) | BR-G1/BR-G4 package evidence | `Sharp.Kingbase.EntityFrameworkCore.10.0.0.nupkg`; .NET 10.0.403 | Offline local-feed package content inspection and isolated package consumer; no live server | Package contains runtime `net10.0` assembly + XML docs + README, with only `KingbaseConnector` `[0.2.0,0.3.0)` and EF Core/Relational `[10.0.0,11.0.0)` dependencies (Design is compile/design-time only); `PackageConsumer` restored from the local nupkg and passed all four explicit modes. No credentials/NuGet publication. | `artifacts/release/Sharp.Kingbase.EntityFrameworkCore.10.0.0.nupkg`, `artifacts/package-consumer.log`; `tests/Kingbase.EntityFrameworkCore.PackageConsumer` |
| EV-006 | 2026-12-21 | `efcore/10.0` (working tree) | BR-G5/BR-G7 offline tooling evidence; W-DES-02 partial | Packed provider 10.0.0; EF Design 10.0.0; dotnet-ef 10.0.15; .NET 10.0.403 | Offline packed-package tooling; dummy explicit connection string, no live server | `dotnet ef migrations add Initial` generated a migration and snapshot referencing public `KingbaseValueGenerationStrategy`; the generated code compiled 0 warnings/0 errors; `migrations script` and `migrations script --idempotent` generated schema-scoped `CREATE TABLE`, identity/default SQL and PG-style `DO $EF$` history guards. Live `database update` and `scaffold` are still pending. | `artifacts/tooling-migrations-add.log`, `artifacts/build-tooling-generated.log`, `artifacts/tooling-script.log`, `artifacts/tooling-script-idempotent.log`; `tests/Kingbase.EntityFrameworkCore.ToolingConsumer/Migrations` |
| EV-007 | 2026-12-21 | `efcore/10.0` (working tree) | Live-test opt-in gate check; no live acceptance | Provider 10.0.0 working tree; .NET 10.0.403 | Offline compile/run with `KINGBASE_RUN_LIVE_TESTS` unset; no User Secrets loaded | LiveTests compiled; all 3 test methods skipped by opt-in attributes without loading secrets. No live server/credential was available; all live feature cells remain unchecked. | `artifacts/test-live-skip.log`; `tests/Kingbase.EntityFrameworkCore.LiveTests` |
| EV-008 | 2026-12-21 | `efcore/10.0` (working tree, pre-commit) | Final offline re-verification; W-* offline notes; BR-G1/BR-G4/BR-G5 partial | Provider 10.0.0 working tree; EF Core 10.0.0; KingbaseConnector 0.2.0; dotnet-ef 10.0.15; .NET SDK 10.0.403 | Offline Windows environment; no live Kingbase server, credentials or publication | Final Release solution build 0 warnings/0 errors; default tests 43 unit + 55 functional passed (98, 0 skipped); repacked package restored/ran isolated PackageConsumer for all four modes; ToolingConsumer rebuilt from the packed package and Release `migrations script --idempotent --no-build` generated scoped SQL; LiveTests compiled and skipped without loading secrets. Live, scaffold, hosted-CI and publication gates remain pending. | `artifacts/build-final.log`, `artifacts/test-final.log`, `artifacts/pack-final.log`, `artifacts/package-consumer-final.log`, `artifacts/build-tooling-final.log`, `artifacts/tooling-script-final.log`, `artifacts/tooling-script-final.sql`, `artifacts/test-live-final.log` |
| EV-009 | 2026-12-21 | `efcore/10.0` (working tree, post-commit follow-up) | Offline coverage for QRY-02/05/06, DIA-01, MAP-05, MOD-02, SCH-02/03 and MIG-01; two bug fixes | Provider 10.0.0 working tree; EF Core 10.0.0; .NET SDK 10.0.403 | Offline Windows build/test; no server or credentials | Added all-mode relational query/tag/raw-SQL tests, enum/converter tests, HasData script tests and Insert/Update/Delete data-operation tests. Fixed generator scope rewriting so seed data resolves model properties by original schema while emitting scoped tables; fixed provider literal generation to apply value converters (Oracle bool INSERT literal). Release build 0 warnings/0 errors; 43 unit + 79 functional tests passed (122, 0 skipped). Live results still pending. | `artifacts/build-final2.log`, `artifacts/test-final2.log`, `artifacts/test-relational.log`, `artifacts/test-converters.log`, `artifacts/test-seed.log`, `artifacts/test-dataops.log` |
| EV-010 | 2026-12-21 | `efcore/10.0` (working tree, pre-follow-up-commit) | Re-verification of package/tooling/live opt-in after EV-009 fixes | Provider 10.0.0; .NET SDK 10.0.403; dotnet-ef 10.0.15 | Offline Windows environment; no live server or credentials | Repacked provider; cleaned local package cache; isolated PackageConsumer passed all four modes; ToolingConsumer rebuilt from the repacked package and generated the Release idempotent script (28 lines); nupkg contains only runtime DLL/XML/README/nuspec metadata; LiveTests compiled and skipped 3 methods without secrets. Live gates remain pending. | `artifacts/pack-final2.log`, `artifacts/package-consumer-final2.log`, `artifacts/build-tooling-final2.log`, `artifacts/tooling-script-final2.log`, `artifacts/tooling-script-final2.sql`, `artifacts/test-live-final2.log` |
| EV-011 | 2026-12-21 | `efcore/10.0` (working tree, post-EV-010 follow-up) | Offline graph/function coverage and MySQL temporal result-type fix | Provider 10.0.0 working tree; EF Core 10.0.0; .NET SDK 10.0.403 | Offline Windows build/test; no live server or credentials | Added all-mode tests for owned entities, many-to-many skip navigations, TPH DDL/queries, the bounded string/math/temporal function baseline and unlisted-overload rejection. Fixed MySQL `DateOnly.AddYears`/`AddMonths` to cast `TIMESTAMPADD` results to the DateOnly mapping. Release build 0 warnings/0 errors; 43 unit + 88 functional tests passed (131, 0 skipped). Live semantics remain pending. | `artifacts/build-final3.log`, `artifacts/test-final3.log`, `artifacts/test-graph.log`, `artifacts/test-functions.log` |
| EV-012 | 2026-12-21 | `efcore/10.0` (working tree, pre-round-follow-up-commit) | Re-verification after EV-011 changes | Provider 10.0.0; .NET SDK 10.0.403; dotnet-ef 10.0.15 | Offline Windows environment; no live server or credentials | Repacked provider from EV-011 tree; cleaned local cache; isolated PackageConsumer passed all four modes; ToolingConsumer rebuilt from packed package and Release idempotent script generated; LiveTests compiled and skipped 3 methods without loading secrets. No live/server or publication evidence. | `artifacts/pack-final3.log`, `artifacts/package-consumer-final3.log`, `artifacts/build-tooling-final3.log`, `artifacts/tooling-script-final3.log`, `artifacts/tooling-script-final3.sql`, `artifacts/test-live-final3.log` |
| EV-013 | 2026-12-21 | `efcore/10.0` (working tree, post-EV-012) | BASE-02, EF 10 cells of SETUP-01/SETUP-02/BR-G1; selected EF relational specification suites | Provider 10.0.0 working tree; EF Core 10.0.0; EF Relational Specification Tests 10.0.0; .NET SDK 10.0.403 | Offline Windows build/test with no-database interceptor; no server or credentials | Added `SpecificationTests` and `TestUtilities` projects to the default solution. EF relational `RelationalServiceCollectionExtensionsTestBase` and `ModelBuilding101RelationalTestBase` suites pass across all four modes (508 tests) without database access. Broader `ModelBuilderTest` suites were intentionally not kept because their shared fixtures require P1 primitive/owned collection storage (P0 rejects collection properties). Final Release build 0 warnings/0 errors; 43 unit + 88 functional + 508 specification = 639 tests passed, 0 skipped. Live, scaffold, hosted CI and EF 9/8 remain pending. | `artifacts/build-final5.log`, `artifacts/test-final5.log`, `artifacts/test-spec-final.log`; `tests/Kingbase.EntityFrameworkCore.SpecificationTests`, `tests/TestUtilities` |
| EV-014 | 2026-12-21 | `efcore/10.0` (working tree, post-EV-013) | BASE-03, BASE-04, EF 10 cell of BR-G4 | Provider 10.0.0; .NET SDK 10.0.403; Python 3.14.7; PyYAML 6.0.3 | Offline Windows script/workflow validation; no hosted CI run, server or publication | Added `eng/verify_package.py` (exact nupkg entries/TFM/dependencies/README/XML checks) and `eng/verify_release.py` (stable SemVer/tag/branch/commit ancestry checks) with 11 stdlib `unittest` cases including negative cases; actual candidate nupkg passed verification. Expanded workflow to Windows+Ubuntu matrix with .NET 8/9/10 setup, package/tooling checks and a separate verified release-tag job without publish. PyYAML parsed the workflow with jobs `offline` and `release-tag`; positive and negative release guard runs behaved as expected. Hosted CI (BR-G6) and publish authorization remain pending. | `artifacts/verify-scripts-tests.log`, `artifacts/workflow-yaml-parse.log`, `artifacts/release-guard-positive.log`, `artifacts/release-guard-negative.log`; `eng/`, `.github/workflows/ci-cd.yml` |
| EV-015 | 2026-12-21 | `efcore/10.0` (working tree, post-EV-014) | MAP-02/03/04/05 offline facet boundary coverage | Provider 10.0.0; EF Core 10.0.0; .NET SDK 10.0.403 | Offline Windows build/test; no server or credentials | Added 32 parameterized tests (4 modes × 8 contracts) covering fixed-length text without length, binary length, Guid length, temporal precision 7, decimal scale>precision, DateTime Utc/Local parameter rejection, text NUL literal rejection and unsupported explicit `json` store type. Release build 0 warnings/0 errors; 75 unit + 88 functional + 508 specification = 671 tests passed, 0 skipped. Live semantics remain pending. | `artifacts/build-final6.log`, `artifacts/test-final6.log`, `artifacts/test-facets.log`; `tests/Kingbase.EntityFrameworkCore.UnitTests/TypeFacetTests.cs` |
| EV-016 | 2026-12-21 | `efcore/10.0` (working tree, post-EV-015) | MOD-01/SCH-03/MIG-01 rich DDL and FK action coverage; SetDefault guard | Provider 10.0.0 working tree; EF Core 10.0.0; .NET SDK 10.0.403 | Offline Windows build/test; no live server or credentials | Added all-mode rich DDL model test covering composite PK/FK, Cascade/Restrict/SetNull/NoAction, alternate/unique constraints, check constraint, composite unique index, comments, defaults, computed and identity; added guard rejecting EF `ReferentialAction.SetDefault` on FK OnDelete/OnUpdate before SQL with 8 mode/action cases. Release build 0 warnings/0 errors; 75 unit + 100 functional + 508 specification = 683 tests passed, 0 skipped. Live enforcement remains pending. | `artifacts/build-final7.log`, `artifacts/test-final7.log`, `artifacts/test-richddl.log`, `artifacts/test-setdefault.log`; `tests/Kingbase.EntityFrameworkCore.FunctionalTests/RichDdlModelTests.cs` |
| EV-017 | 2026-12-21 | `efcore/10.0` (working tree, post-EV-016-commit) | Re-verification of package/tooling after FK guard change | Provider 10.0.0; .NET SDK 10.0.403; dotnet-ef 10.0.15 | Offline Windows environment; no live server or credentials | Repacked provider; `verify_package.py` passed exact content/TFM/dependency/README checks; isolated PackageConsumer passed all four modes; ToolingConsumer rebuilt and Release idempotent script regenerated. Live gates remain pending. | `artifacts/pack-final4.log`, `artifacts/verify-package-final4.log`, `artifacts/package-consumer-final4.log`, `artifacts/build-tooling-final4.log`, `artifacts/tooling-script-final4.log`, `artifacts/tooling-script-final4.sql` |
| EV-018 | 2026-12-21 | `efcore/10.0` (working tree, post-EV-017) | History create-if-not-exists, Oracle idempotent guards and mode-specific transaction statements | Provider 10.0.0 working tree; EF Core 10.0.0; .NET SDK 10.0.403; dotnet-ef 10.0.15 | Offline Windows build/test and packed-tooling script generation; no live server/credentials | Added all-mode history create-if-not-exists SQL: `IF NOT EXISTS` for PG/MySQL, `OBJECT_ID ... IS NULL` wrapper for SQLServer, `EXECUTE IMMEDIATE` with duplicate-object exception handling for Oracle. Oracle idempotent migration blocks now use `EXECUTE IMMEDIATE q'[ ... ]'`; transaction-start statements are mode-specific (`SET TRANSACTION READ WRITE` Oracle, `BEGIN TRANSACTION` SQLServer, `START TRANSACTION` PG/MySQL). Release build 0 warnings/0 errors; 75 unit + 108 functional + 508 specification = 691 tests passed, 0 skipped. Repacked/verified package and consumer; PG and Oracle tooling scripts generated offline; Oracle script shows dynamic blocks and `SET TRANSACTION READ WRITE`. Live PL/SQL/Oracle transaction semantics remain pending; ToolingConsumer's checked-in migration remains PG-generated. | `artifacts/build-final8.log`, `artifacts/test-final8.log`, `artifacts/test-history-create.log`, `artifacts/test-history-guards.log`, `artifacts/test-transaction-sql.log`, `artifacts/pack-final6.log`, `artifacts/verify-package-final6.log`, `artifacts/package-consumer-final6.log`, `artifacts/tooling-oracle-final6.sql` |
| EV-019 | 2026-12-21 | `efcore/10.0` (working tree, post-EV-018) | MOD-03/SCH-03/MODE-03 SQL Server comment DDL fix and re-verification | Provider 10.0.0; .NET SDK 10.0.403; dotnet-ef 10.0.15 | Offline Windows build/test/package/tooling; no live server/credentials | SQL Server mode now emits extended-property comments (`MS_Description`) with `fn_listextendedproperty` existence checks and `sp_updateextendedproperty`/`sp_addextendedproperty` instead of PostgreSQL-style `COMMENT ON`. Added assertions for table/column comment SQL; all-mode DDL tests still pass. Release build 0 warnings/0 errors; 75 unit + 108 functional + 508 specification = 691 tests passed, 0 skipped. Repacked package passed verifier and isolated PackageConsumer; ToolingConsumer rebuilt and PG idempotent script regenerated. Live SQL Server comment readback pending. | `artifacts/build-final9.log`, `artifacts/test-final9.log`, `artifacts/test-sqlserver-comments.log`, `artifacts/pack-final7.log`, `artifacts/verify-package-final7.log`, `artifacts/package-consumer-final7.log`, `artifacts/tooling-script-final7.sql` |
| EV-020 | 2026-12-21 | `efcore/10.0` (working tree, post-EV-019) | MAP-02/MAP-03 binary and non-finite literal mode fixes; re-verification | Provider 10.0.0; .NET SDK 10.0.403; dotnet-ef 10.0.15 | Offline Windows build/test/package/tooling; no live server/credentials | Binary SQL literals now use mode-specific syntax: PG `decode(hex,'hex')`, Oracle `hextoraw(hex)`, MySQL `X'hex'`, SQLServer `0xhex`. Non-finite float/double SQL literals remain PG-only; Oracle/MySQL/SQLServer reject them explicitly pending live profile proof (documented in provider README). Release build 0 warnings/0 errors; 83 unit + 108 functional + 508 specification = 699 tests passed, 0 skipped. Repacked package passed verifier/consumer; ToolingConsumer rebuilt and PG idempotent script regenerated. Live non-finite/parameter and binary round-trip evidence pending. | `artifacts/build-final10.log`, `artifacts/test-final10.log`, `artifacts/test-binary-literals.log`, `artifacts/test-nonfinite.log`, `artifacts/pack-final8.log`, `artifacts/verify-package-final8.log`, `artifacts/package-consumer-final8.log`, `artifacts/tooling-script-final8.sql`; `tests/Kingbase.EntityFrameworkCore.UnitTests/TypeFacetTests.cs` |
| EV-021 | 2026-12-21 | `efcore/10.0` (working tree, post-EV-020) | QRY-07 primitive collection element-profile coverage | Provider 10.0.0; EF Core 10.0.0; .NET SDK 10.0.403 | Offline Windows build/test; no live server/credentials | Added all-mode tests for scalar `Contains` arrays over int, string, Guid, DateOnly, decimal and DateTimeOffset, asserting `IN` expansion without native `ANY`/`ARRAY` SQL; added forced `EF.Parameter` rejection across all modes. Live collection execution remains pending. | `artifacts/test-primitive-collections.log`; `tests/Kingbase.EntityFrameworkCore.FunctionalTests/PrimitiveCollectionTests.cs` |
| EV-022 | 2026-12-21 | `efcore/10.0` + `master` | Master integration merge and branch-policy correction | Merge commit `6868516` integrating `efcore/10.0` at `613c5a9`; .NET SDK 10.0.403 | Offline Windows build/test; no remote push or publication | Merged the complete EF Core 10 provider tree into `master` (progress-doc conflict resolved to the branch version). Updated AGENTS/design/README to state that `master` is the integrated delivery branch receiving version-branch merges, not docs-only. Offline final suite: 83 unit + 116 functional + 508 specification = 707 tests passed, 0 skipped. Live, hosted CI, EF 9/8 and publication remain pending. | `artifacts/build-final11.log`, `artifacts/test-final11.log`; `AGENTS.md`, `docs/design.md`, `README.md` |
| EV-023 | 2026-12-21 | `efcore/10.0` (working tree, post-EV-022) | SQL Server Unicode history guard literals and test | Provider 10.0.0; EF Core 10.0.0; .NET SDK 10.0.403 | Offline Windows build/test; no live server/credentials | SQL Server mode history repository and idempotent guard string literals now use Unicode `N'...'` form (including non-ASCII schema/migration IDs) instead of plain literals. Added an all-mode functional assertion for Unicode schema/migration ID in the SQLServer guard. Release build 0 warnings/0 errors; 83 unit + 117 functional + 508 specification = 708 tests passed, 0 skipped. Live history execution remains pending. | `artifacts/build-final12.log`, `artifacts/test-final12.log`, `artifacts/test-history-unicode.log`; `tests/Kingbase.EntityFrameworkCore.FunctionalTests/MigrationsSqlGenerationTests.cs` |
| EV-024 | 2026-12-21 | `efcore/10.0` + `master` | Branch policy correction after user clarification | Provider 10.0.0; .NET SDK 10.0.403 | Documentation and local git branch synchronization; no remote operation | Corrected AGENTS/design/README: while EF Core 10 is the only active version, `master` and `efcore/10.0` are kept synchronized with the same tree; EF Core 11 later starts on a separate branch, after which `efcore/10.0` remains the EF Core 10 maintenance/release branch. Supersedes the EV-022 integrated-delivery wording that implied master only receives merges. | `AGENTS.md`, `docs/design.md`, `README.md` |
| EV-025 | 2026-12-21 | `efcore/10.0` (working tree, post-EV-024) | SQL Server Unicode rename SQL and coverage | Provider 10.0.0; EF Core 10.0.0; .NET SDK 10.0.403 | Offline Windows build/test; no live server/credentials | SQL Server `sp_rename` statements for tables, columns and indexes now use Unicode `N'...'` literals and schema-qualified object names. Added a functional test for Unicode schema/table/column/index names and qualified object syntax. Release build 0 warnings/0 errors; 83 unit + 118 functional + 508 specification = 709 tests passed, 0 skipped. Live migration rename execution remains pending. | `artifacts/build-final13.log`, `artifacts/test-final13.log`, `artifacts/test-rename-unicode.log`; `tests/Kingbase.EntityFrameworkCore.FunctionalTests/MigrationsSqlGenerationTests.cs` |
| EV-026 | 2026-12-21 | `efcore/10.0` (working tree, post-EV-025) | SQL Server alter-column comment SQL coverage | Provider 10.0.0; EF Core 10.0.0; .NET SDK 10.0.403 | Offline Windows build/test; no live server/credentials | Added a functional test proving SQL Server alter-column SQL keeps the altered column definition and emits the extended-property update/add block for a changed Unicode comment (no `COMMENT ON` fallback). Release build 0 warnings/0 errors; 83 unit + 119 functional + 508 specification = 710 tests passed, 0 skipped. Live comment readback remains pending. | `artifacts/build-final14.log`, `artifacts/test-final14.log`, `artifacts/test-sqlserver-alter-comment.log`; `tests/Kingbase.EntityFrameworkCore.FunctionalTests/MigrationsSqlGenerationTests.cs` |
| EV-027 | 2026-12-21 | `efcore/10.0` (working tree, post-EV-026) | DIA-01 default diagnostics secret-redaction coverage | Provider 10.0.0; EF Core 10.0.0; .NET SDK 10.0.403 | Offline Windows build/test; no live server/credentials | Added all-mode functional coverage capturing EF `LogTo` trace output while building the model, generating a create script and emitting a tagged query; asserted connection-string password and secret are not present and query tags/DDL still generate. Release build 0 warnings/0 errors; 83 unit + 123 functional + 508 specification = 714 tests passed, 0 skipped. Command-interceptor and live execution evidence remain pending. | `artifacts/build-final15.log`, `artifacts/test-final15.log`, `artifacts/test-diagnostics.log`; `tests/Kingbase.EntityFrameworkCore.FunctionalTests/DiagnosticsTests.cs` |
| EV-028 | 2026-12-21 | `efcore/10.0` (working tree, post-EV-027) | SQL Server DML readback uses OUTPUT instead of RETURNING | Provider 10.0.0; EF Core 10.0.0; .NET SDK 10.0.403 | Offline Windows build/test/package/tooling; no live server/credentials | SQLServer update SQL generator now overrides INSERT/UPDATE/DELETE command emission with T-SQL `OUTPUT INSERTED.[column]` for returned columns and `OUTPUT 1` for row/concurrency readback, preserving the base result-set mappings; PG/Oracle/MySQL retain `RETURNING` shapes pending live profile proof. Tests assert OUTPUT placement before VALUES/WHERE and absence of RETURNING in SQLServer mode. Release build 0 warnings/0 errors; 83 unit + 123 functional + 508 specification = 714 tests passed, 0 skipped. Repacked package passed verifier/consumer; ToolingConsumer rebuilt and PG idempotent script regenerated. Live DML readback and Oracle/MySQL fallback semantics remain pending. | `artifacts/build-final16.log`, `artifacts/test-final16.log`, `artifacts/test-update-output.log`, `artifacts/pack-final9.log`, `artifacts/verify-package-final9.log`, `artifacts/package-consumer-final9.log`, `artifacts/build-tooling-final9.log`, `artifacts/tooling-script-final9.sql`; `tests/Kingbase.EntityFrameworkCore.FunctionalTests/UpdateSqlGenerationTests.cs` |
| EV-029 | 2026-12-21 | `efcore/10.0` (working tree, post-EV-028) | Oracle/MySQL update/delete use affected-row result mappings | Provider 10.0.0; EF Core 10.0.0; .NET SDK 10.0.403 | Offline Windows build/test/package/tooling; no live server/credentials | Added update SQL generator overrides so Oracle and MySQL modes omit invalid `RETURNING 1` for update/delete without read columns and return `ResultSetMapping.NoResults`, letting EF consume affected rows for concurrency; PG keeps `RETURNING 1`, SQLServer keeps `OUTPUT 1`. INSERT readback columns continue to use `RETURNING` in Oracle/MySQL pending live proof; generated/computed update readback remains on the retained `RETURNING` path pending live profile verification. Release build 0 warnings/0 errors; 83 unit + 123 functional + 508 specification = 714 tests passed, 0 skipped. Repacked package passed verifier/consumer; ToolingConsumer rebuilt and PG idempotent script regenerated. Live affected-row and readback semantics remain pending. | `artifacts/build-final17.log`, `artifacts/test-final17.log`, `artifacts/test-update-readback.log`, `artifacts/pack-final10.log`, `artifacts/verify-package-final10.log`, `artifacts/package-consumer-final10.log`, `artifacts/build-tooling-final10.log`, `artifacts/tooling-script-final10.sql`; `tests/Kingbase.EntityFrameworkCore.FunctionalTests/UpdateSqlGenerationTests.cs` |

## 9. Definition of Done and Update Checklist

Before changing any `[ ]` to `[x] EV-###`, confirm:

1. The fixed work item/gate row matches the feature ID and branch, and the required code/docs
   are on that branch.
2. Every applicable acceptance criterion in the feature matrix (or gate condition here) is met,
   including negative and live tests where required. Offline tests are not labelled live.
3. A new evidence-ledger row exists with date, branch, revision/package, safe environment
   description, result and artifact path; no secrets are present.
4. Notes/evidence reference in the existing row is updated; no duplicate progress row or new
   status file is created.
5. Dependent gates/milestones are re-evaluated and ticked only if their own conditions are
   also fully met. Never tick a feature, gate or milestone by copying another branch's result.
