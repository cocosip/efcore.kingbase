# Kingbase EF Core Feature Matrix

> **EF Core 8 branch baseline (`efcore/8.0`)**: active scope is 41 P0 features plus the 13
> branch-applicable promoted P1/P2 features across all four modes. `QRY-08` (EF10 named
> filters) and `MIG-03` (EF9 seeding callbacks) are N/A on EF8 because those APIs are absent.
> `QRY-09` (NativeAOT/trimming and precompiled queries) is explicitly not supported because
> Microsoft documents that support as experimental and the user decision excludes AOT on all
> branches. Branch evidence is in
> [development-progress.md](development-progress.md).

| Field | Value |
| --- | --- |
| Status | EF Core 8 branch baseline: 41 P0 + 13 branch-applicable P1/P2 features active and accepted across all four compatibility modes; QRY-08 and MIG-03 are N/A on EF8 (APIs absent); QRY-09 (experimental NativeAOT/precompiled queries) is explicitly not supported on all branches |
| Baseline date | 2026-12-21 |
| Design | [Kingbase EF Core provider design](design.md) |
| Progress and evidence | [Development progress](development-progress.md) |

## 1. Purpose and Reading Rules

This document is the single owner of **what the provider promises**, its stable feature IDs,
priority, target mode and acceptance criteria. [Design](design.md) owns how it is built.
[Development progress](development-progress.md) owns execution status and evidence.

The baseline contains **57 features: 41 P0, 13 P1 and 3 P2** after the user scope amendments
promoted `MODE-01`, `MODE-02` and `MODE-03` to P0. By the user decision on 2026-12-23 all 16
P1/P2 rows were promoted into active EF Core 10.0.0 delivery scope across all four concrete
modes (`PostgreSql`, `Oracle`, `MySql`, `SqlServer`) in the same provider tree/package. On
`efcore/8.0`, the user expanded the branch scope to all **13 branch-applicable P1/P2 rows**
(10 P1 + 3 P2) after branch-specific audit; `QRY-08` (EF10 named filters) and `MIG-03`
(EF9/10 seeding callbacks) are N/A on EF8 because those APIs are absent. On 2026-12-24 the
user excluded `QRY-09` (NativeAOT/trimming and precompiled queries) on all branches because
Microsoft documents that support as experimental; EF8 does not deliver or claim that profile.
The
PostgreSQL-specific type/DDL wording below is the PostgreSQL mode profile; each other mode
must supply and verify its own profile, with no PostgreSQL fallback. `Auto` remains a driver
connection policy only and is never an EF mode identity.

| Term | Meaning |
| --- | --- |
| P0 | Required for the first stable release on each EF Core line. Not complete until implemented **and** accepted with the evidence named in the row and the design gates. |
| P1 | Promoted active for EF Core 10.0.0 and the applicable EF Core 8/9 branch scope; branch-inapplicable rows are N/A; requires full acceptance evidence before ticking progress. |
| P2 | Promoted active for EF Core 10.0.0 and the applicable EF Core 8/9 branch scope; requires explicit design/API, capability audit and acceptance evidence before ticking progress. |
| `PostgreSql` mode | KingbaseES V9 in PostgreSQL compatibility mode, connected with explicit `Compatibility Mode=PostgreSql` through `KingbaseConnector`. |
| `Oracle`, `MySql`, `SqlServer` mode | KingbaseES compatibility modes that require their own mode gate; no capability or evidence is inherited from `PostgreSql` mode. |

Rules:

1. A row is a capability contract, not a test count. Passing tests for one row or one EF branch
   do not close another row or branch.
2. Acceptance evidence is cumulative: offline SQL/contract tests plus live PostgreSQL-mode
   execution for every behavior that depends on server semantics. Mocked readers or SQL text
   assertions alone are not live proof.
3. "Rejected" or "throws" is part of the contract where stated. A silent fallback, ignored
   facet, best-effort DDL or guessed type mapping fails acceptance.
4. Implementation status and acceptance status are tracked only in the progress document.
   Moving a row from P1/P2 to P0 requires a reviewed change to this matrix and the design.
5. New mode or native-type work must add mode-specific rows or explicitly extend applicable
   rows; it must not reuse `PostgreSql` acceptance text as proof.

## 2. Configuration, Identity and Connections

### CFG - Configuration and provider identity

| ID | Capability and contract | Tier | Mode | Design | Acceptance criteria (evidence required) |
| --- | --- | --- | --- | --- | --- |
| CFG-01 | Public `UseKingbase` string/connection overloads for generic and non-generic builders, provider-owned `KingbaseCompatibilityMode` with all four concrete modes exposed in P0, and `EnableKingbaseSchemaManagement(schema)` with input validation | P0 | All four modes | §3.2, §5.1, §5.4 | Unit tests invoke every public overload for all four explicit modes; null builder, undefined/unsupported mode, non-`KingbaseConnection` object and empty/NUL schema fail with documented exceptions; configuration performs no network I/O. |
| CFG-02 | Provider identity, relational service registration and `Database.IsKingbase()` facade check | P0 | PostgreSql | §5.1, §5.3 | A real EF service provider resolves the Kingbase provider and all required relational services; `Database.IsKingbase()` is true for a configured context and false when the Kingbase options extension is absent (tested without adding another database provider dependency); a standard model/query/update flow has no missing-service error. |
| CFG-03 | Service-provider, model and compiled-query cache identity separates SQL-affecting provider options and preserves EF's base cache identity | P0 | PostgreSql | §5.3 | Unit tests prove extension identity/hash distinguishes mode and schema scope (service provider) and model/compiled-query cache keys include mode while preserving EF's context/design-time key; same options reuse services/model; no cross-mode service/model sharing. |

### CON - Connections and mode safety

| ID | Capability and contract | Tier | Mode | Design | Acceptance criteria (evidence required) |
| --- | --- | --- | --- | --- | --- |
| CON-01 | Provider-created connection: parse with the public driver builder, normalize omitted/`Auto` mode to the explicit provider mode, preserve all other settings, reject conflicting configured modes before connecting | P0 | PostgreSql | §5.2 | Offline tests cover omitted, `Auto`, matching explicit and conflicting connection strings; resulting string carries `Compatibility Mode=PostgreSql` and preserves TLS/pooling/routing keys; conflicting mode fails before open; credentials are absent from exceptions and recorded logs. |
| CON-02 | Caller-supplied `KingbaseConnection`: require explicit matching mode, never rewrite caller configuration, honor EF ownership and dispose only owned connections; server mismatch comes from the driver check on open | P0 | PostgreSql | §5.2 | Tests reject non-Kingbase, omitted/`Auto` and conflicting-mode supplied connections before open; supplied strings stay unchanged; owned vs caller-owned disposal and explicit-ownership flags are asserted; live test confirms a configured/server mismatch fails on open without fallback and does not leak the connection. |
| CON-03 | Connection lifecycle, failure cleanup and cancellation; pooling, TLS, routing, authentication and reconnect policy remain driver responsibilities | P0 | PostgreSql | §4.2, §5.2 | Model/service/design-time SQL generation opens no connection; sync/async open-close, failed open and pre-canceled operations leave ownership consistent; driver exceptions surface with their inner error; provider contains no protocol/TLS/pool code and does not rewrite driver-only settings; live tests use ordinary direct connections with the declared TLS policy. |

### DIA - Diagnostics, logging and interceptors

| ID | Capability and contract | Tier | Mode | Design | Acceptance criteria (evidence required) |
| --- | --- | --- | --- | --- | --- |
| DIA-01 | Standard EF Core diagnostics and logging integration, command/connection/transaction/SaveChanges interceptors as supported by the branch, query tags on LINQ queries, and no provider-added credential or parameter leakage | P0 | PostgreSql | §6.8 | Unit/integration tests capture EF command logs and verify generated SQL/parameters follow EF's sensitive-data setting; a command interceptor can observe/suppress or modify a command through EF's standard hook without breaking results; a SaveChanges interceptor sees entries and preserves failure behavior; `TagWith` text appears in generated SQL/logs without changing results; provider logs and exceptions add no connection-string secrets; tests do not require a custom provider logging framework. |

## 3. SQL and Type System

### SQL - Identifiers, parameters and literals

| ID | Capability and contract | Tier | Mode | Design | Acceptance criteria (evidence required) |
| --- | --- | --- | --- | --- | --- |
| SQL-01 | Identifier quoting, schema qualification, reserved/embedded-quote names, provider parameter names matching driver binding and schema-scoped DDL identifiers | P0 | PostgreSql | §6.3 | SQL assertions cover embedded double quotes, spaces, reserved words, Unicode and schema qualification; NUL is rejected; parameter names generated with `@pN` bind correctly through `KingbaseParameter`; live tests execute a model with quoted identifiers and a schema-qualified table; no silent identifier truncation or unescaped interpolation. |
| SQL-02 | Parameter binding, typed NULL, invariant literal SQL and escaping for all P0 mappings; no secret/value leakage through provider logging | P0 | PostgreSql | §6.3, §6.2 | SQL/unit tests cover string quote/backslash/newline/Unicode, bytea, Guid, bool, exact decimal, temporal UTC values and typed NULLs; live tests bind and round-trip these values, including nullable parameters; values in LINQ/DML are parameters, not inline SQL; literals are culture-invariant and independent of mutable session settings, or the unsupported setting is rejected; logs never add credentials/full connection strings. |

### MAP - Type mappings and facets

| ID | Capability and contract | Tier | Mode | Design | Acceptance criteria (evidence required) |
| --- | --- | --- | --- | --- | --- |
| MAP-01 | Boolean and integer mappings: `bool`, `sbyte`, `byte`, `short`, `ushort`, `int`, `uint`, `long`, `ulong` and nullable forms, with exact range enforcement | P0 | PostgreSql | §6.2 | Unit/SQL tests assert default store types, booleans, nullable/null handling and DDL; live tests round-trip min/max and representative values for every type; `ulong` uses exact `numeric(20,0)` without narrowing; out-of-range client values fail instead of wrapping/truncating. |
| MAP-02 | Decimal and floating-point mappings: `decimal` (`numeric`, optional P/S), `float` (`real`), `double` (`double precision`) with profile bounds and no silent rounding | P0 | PostgreSql | §6.2 | Unit/SQL tests assert store types and precision/scale facets; live tests round-trip exact decimal values and boundary P/S, reject precision outside 1-38 or scale outside 0-precision, and confirm floating finite values plus the documented NaN/Infinity behavior; no implicit narrowing or rounding. |
| MAP-03 | Text, binary and Guid mappings: `string` (`text`, `varchar(n)`, `char(n)`), `byte[]` (`bytea`), `Guid` (`uuid`) and facet rules | P0 | PostgreSql | §6.2 | Unit/SQL tests assert type/facet mapping, empty strings, Unicode, trailing spaces for fixed length, NULL and unknown store-type rejection; bytea rejects max/fixed-length facets and round-trips arbitrary bytes; Guid round-trips and works as key/index; live tests cover max-length overflow/rejection and fixed-length behavior. |
| MAP-04 | Temporal mappings: `DateTime` (timestamp without time zone, Unspecified only), `DateTimeOffset` (timestamp with time zone, normalized UTC instant), `DateOnly`, `TimeOnly`, `TimeSpan` (`interval`), precision 0-6 rules | P0 | PostgreSql | §6.2 | Unit tests reject UTC/Local `DateTime` for timestamp and unsupported precision; SQL assertions check store types and parameters; live tests round-trip min/max/boundary dates, offsets normalized to UTC, leap day, negative interval and precision 0-6; local time is never silently reinterpreted; interval precision is accepted only on a profile that proves the syntax, otherwise explicitly rejected/documented. |
| MAP-05 | Nullability, typed NULL parameters, value converters, enum numeric/string conversions and explicit store-type validation | P0 | PostgreSql | §6.2, §6.3 | Unit tests prove NULL parameters set an explicit driver type and do not rely on server inference; value converters compose with supported mappings for read/write/query; enum numeric and string conversions round-trip; explicit supported store names are accepted, unknown/incompatible types and unenforceable facets fail model validation before SQL execution. |

## 4. Model and Query

### MOD - Model, conventions and DDL metadata

| ID | Capability and contract | Tier | Mode | Design | Acceptance criteria (evidence required) |
| --- | --- | --- | --- | --- | --- |
| MOD-01 | Tables, columns, primary/composite keys, foreign keys, unique/check constraints and ordinary/composite indexes built through EF conventions with Kingbase-aware validation | P0 | PostgreSql | §6.1 | Model-building and SQL/DDL tests cover single and composite PKs, FK database actions `CASCADE`, `RESTRICT`, `NO ACTION` and `SET NULL`, unique constraints, check constraints and single/composite unique indexes; an attempt to emit `SET DEFAULT` or another unsupported shape fails before SQL execution; live tests create the model and exercise key/constraint enforcement. |
| MOD-02 | Relationships, owned types and TPH inheritance: one-to-many, one-to-one, many-to-many including skip navigations, owned entities and discriminator mapping | P0 | PostgreSql | §6.1 | SQL/DDL tests assert keys, FK columns, owned-table mapping and discriminator; live graph tests insert/query/update/delete each relationship shape, owned type and a TPH hierarchy with filtering/materialization; no silent unsupported joined-table inheritance. |
| MOD-03 | Defaults, identity/generated integer keys, stored computed columns, comments and application-managed concurrency metadata | P0 | PostgreSql | §6.1, §6.6 | Script tests assert constant/SQL defaults, identity, computed expression and comments; live tests insert default-only and identity rows, read back computed values, honor explicit concurrency tokens and verify comments in generated DDL; implicit `xmin`/rowversion and unsupported trigger generation are not emitted. Mode applicability: KingbaseES V9 SQL Server mode does not support stored computed-column DDL (all probed AS/PERSISTED and GENERATED forms fail with SQLSTATE 42601), so SQLServer model validation, script generation and `EnsureCreated` reject computed columns with `NotSupportedException` before any DDL; computed-column creation/readback live tests apply to the other three modes. |
| MOD-04 | TPT/TPC, entity splitting and additional advanced inheritance/table-sharing models | P1 | All four modes | §6.1 | Each shape is added only with model/DDL assertions and live graph CRUD; unsupported shapes remain rejected before this row closes. |
| MOD-05 | Keyless entity types and query-only mappings (`HasNoKey`, view/table-valued-function/SQL-query model mappings) | P1 | All four modes | §6.1, §7.5 | Only after prioritized: model/query/live tests cover keyless read-only queries, no insert/update/delete path and read-only DDL exclusion; view/function-specific mappings follow official EF support on the branch; unsupported shapes fail clearly. |

### QRY - Query translation and raw SQL

| ID | Capability and contract | Tier | Mode | Design | Acceptance criteria (evidence required) |
| --- | --- | --- | --- | --- | --- |
| QRY-01 | Primitive query pipeline: projection/filtering, boolean logic, arithmetic/comparisons, conversions, nullable values, CASE/COALESCE, global query filters and `IgnoreQueryFilters` | P0 | PostgreSql | §6.4 | SQL assertions and live tests cover each shape with null/non-null parameters and columns, global filters and bypass; SQL `= NULL` never matches rows; unsupported expressions throw a standard translation error; no client-side row loop substitutes for an untranslated server predicate. |
| QRY-02 | Joins, correlated/uncorrelated subqueries, Any/All, grouping, aggregates and set operations | P0 | PostgreSql | §6.4 | SQL assertions and live tests cover inner/left/cross joins, correlated scalar/collection subqueries, Any/All, grouping and Count/Sum/Average/Min/Max, empty input and set operations with duplicate semantics; results match expected semantics including NULLs. |
| QRY-03 | Ordering, `Distinct`, `Skip`/`Take`, offset-only paging and empty pages | P0 | PostgreSql | §6.4 | SQL assertions and live tests cover ascending/descending order, multi-key order, distinct rows, Skip/Take, offset-only, last/empty page and combined filters; invalid/out-of-range paging follows the EF contract or fails translation, never silently drops a clause. |
| QRY-04 | Bounded string, math and temporal function translations from the design baseline | P0 | PostgreSql | §6.5 | For every method/overload advertised on the branch, at least one SQL assertion and live tests cover normal, NULL, empty/edge and boundary inputs (including LIKE wildcard escaping, rounding and month-end/leap behavior); semantics must match .NET; mismatched or unlisted methods throw translation errors; the branch records its final supported overload list. Mode applicability: Oracle mode maps empty strings to NULL and therefore does not advertise the empty-producing `Trim`/`TrimStart`/`TrimEnd`/`Replace`/`Substring` overloads; using them in SQL predicates must throw EF's translation error while the remaining advertised Oracle overloads pass live semantics. SQL Server mode uses `CHAR_LENGTH` for length and adds a `CHAR_LENGTH` guard to string equality/inequality so trailing spaces remain significant; live tests cover trailing-space comparisons, string methods and wildcard/empty boundaries. |
| QRY-05 | `Include`/`ThenInclude`, tracking modes, identity resolution, relationship fixup and `AsSplitQuery` | P0 | PostgreSql | §6.4 | Live tests cover single/multi-level includes, reference and collection navigation, `AsNoTracking`/tracking identity behavior and split-query result equivalence; readers and command resources are released; unsupported lazy/proxy behavior is documented outside P0. |
| QRY-06 | Raw SQL APIs: `FromSqlRaw`/`FromSqlInterpolated`, `SqlQueryRaw`/`SqlQuery` and `ExecuteSqlRaw`/`ExecuteSqlInterpolated` for the target EF version | P0 | PostgreSql | §6.4 | Tests cover parameterized raw queries (never interpolated into SQL), scalar/result materialization, affected rows for execute APIs and composition over `FromSql` only where EF's composability rules allow; live tests confirm values and errors; non-composable shapes fail per EF contract. |
| QRY-07 | Primitive collection `Contains` and collection-parameter translation appropriate to each EF version without native array mappings | P0 | PostgreSql | §6.4 | Per branch, tests cover empty, duplicate, NULL-containing and non-empty local collections for integer, string, Guid, temporal and enum element types; generated SQL is asserted not to require native arrays; the chosen EF collection mode is documented; a forced array-typed parameter mode is rejected clearly until `ADV-04`. On EF Core 8, empty inline collections are covered by asserting EF 8's standard translation error (`Empty collections are not supported as inline query roots`) instead of emitting native array SQL; non-empty/duplicate/NULL/local collections expand to scalar SQL. |
| QRY-08 | EF 10 named query filters: selective/all disabling and dynamic current-context parameters | P1 | All four modes | §6.4, §8.2 | EF 10 branch only: SQL/live tests cover named filter combinations, selective disabling, `IgnoreQueryFilters` and changed context parameter values producing fresh results; EF 8/9 rows are not applicable. |
| QRY-09 | NativeAOT/trimming and precompiled queries (Microsoft experimental) | P1 | All four modes | §8.2 | Explicitly not supported/not delivered on EF Core 8/9/10: Microsoft documents EF NativeAOT/trimming and precompiled-query support as experimental, and the user decision on 2026-12-24 excludes AOT on all branches. No provider precompiled-query hooks, publish profile or AOT sample is accepted or shipped; EF8 also has no such hooks. |

## 5. Writes, Transactions and Schema Lifecycle

### UPD - Inserts, updates, deletes and generated values

| ID | Capability and contract | Tier | Mode | Design | Acceptance criteria (evidence required) |
| --- | --- | --- | --- | --- | --- |
| UPD-01 | Inserts with explicit keys, integer identity keys, defaults, stored computed values and same-command/connection generated-value readback (`RETURNING` or documented same-transaction fallback) | P0 | PostgreSql | §6.6 | SQL tests assert insert/readback shape; live tests cover explicit key, identity-generated key, default-only row, computed column readback, multiple inserts in one save and user-supplied Guid key; no second connection or global `lastval()` dependency; chosen readback path is recorded. SQLServer mode has no stored computed-column profile (see MOD-03) and rejects computed models before DDL; live computed-value insert/readback applies to PostgreSQL, Oracle and MySQL modes. |
| UPD-02 | Updates and deletes with original-value predicates, affected-row checks and explicit concurrency tokens including nullable values | P0 | PostgreSql | §6.6 | SQL tests assert WHERE original keys/tokens; live tests cover update/delete hit, composite key, concurrency-token hit and stale/missing token for non-null and nullable values; 0 affected rows yields `DbUpdateConcurrencyException` with expected entries; no false success. |
| UPD-03 | `SaveChanges` graph ordering, relationship changes, failure rollback, `DbUpdateException` inner errors and P0 single-command batch enforcement | P0 | PostgreSql | §3.3, §6.6 | Live graph tests cover parent/child insert/update/delete ordering, relationship fixup/orphan handling, multiple-command failure rolling back when EF owns the transaction and inner driver error preservation with entries; command-count/SQL tests prove one modification command per batch; `MaxBatchSize > 1` is rejected; no replay. |
| UPD-04 | Set-based `ExecuteUpdate` and `ExecuteDelete` using the target EF version's setter API | P0 | PostgreSql | §6.6 | Branch-specific compile/run tests use expression-tree setters (EF 8/9) or lambda/action setters (EF 10); SQL tests assert one set-based DML statement and WHERE, live tests verify affected count and data change, untracked/local state is not mutated, no implicit transaction is added and unsupported shapes fail translation. |
| UPD-05 | Multi-row or multi-command modification batching/optimization | P1 | All four modes | §3.3, §6.6 | Only after correctness proofs: configurable batching preserves generated-value readback, concurrency and rollback on failure; SQL/live tests compare results with single-command baseline and verify opt-in/out behavior; performance evidence is recorded separately. |

### TXN - Transactions, savepoints, retries and ambient transactions

| ID | Capability and contract | Tier | Mode | Design | Acceptance criteria (evidence required) |
| --- | --- | --- | --- | --- | --- |
| TXN-01 | Local explicit/implicit transactions and `UseTransaction`: begin/commit/rollback, disposal rollback and validation of the supplied driver transaction | P0 | PostgreSql | §6.7 | SQL/live tests cover explicit and EF-owned transactions, commit/rollback visibility, disposal without commit rolling back, and `UseTransaction` with a matching `KingbaseTransaction`; foreign, disposed or wrong-connection transactions fail before execution; driver transaction errors are preserved as inner errors. |
| TXN-02 | Savepoints and isolation levels: create/rollback/release savepoints, partial rollback and pass-through of supported isolation levels | P0 | PostgreSql | §6.7 | Live tests create a savepoint, roll back part of a transaction and continue/commit the remainder; EF nested save behavior is verified; `ReadCommitted`, `RepeatableRead` and `Serializable` are exercised on the declared profile; an unsupported isolation level surfaces an error and is not silently upgraded. |
| TXN-03 | Failure, cancellation and unknown-outcome safety: no automatic retry/replay in P0, DDL/migrations never retried, cancellation propagates and cleanup preserves the primary failure | P0 | PostgreSql | §6.7 | Unit/live tests fail/cancel during open, query, SaveChanges and commit and assert the driver/inner outcome is surfaced and the command is not re-executed; default execution is non-retrying; cleanup failure does not mask the primary error; the connection is reusable or retired per driver contract after failure/cancellation. |
| TXN-04 | Opt-in transient retry execution strategy with bounded attempts/delay and explicit retryable-error allowlist | P1 | All four modes | §6.7 | Retry only for allowlisted transient errors with the configured attempt/delay; tests prove no retry for cancellation, commit-unknown, DDL/migrations or non-transient errors; the retry policy and its limits are documented before exposure. |
| TXN-05 | Single-resource ambient transactions/`TransactionScope` enlistment | P1 | All four modes | §6.7 | Live tests cover enlist/commit/rollback/timeout and disposal with no leaked or concurrently reused connection; distributed/multi-resource or two-phase scenarios remain explicitly unsupported. |

### SCH - Schema ownership, creation and DDL

| ID | Capability and contract | Tier | Mode | Design | Acceptance criteria (evidence required) |
| --- | --- | --- | --- | --- | --- |
| SCH-01 | Explicit schema opt-in and pre-DDL guard: current-schema check, model/object scope check and prohibition of database/schema/user DDL | P0 | PostgreSql | §5.4, §7.1 | DDL APIs without opt-in fail before DDL/connection use; live tests with a mismatched current schema and a model object in another schema fail before the first mutating command; generated SQL contains no CREATE/DROP DATABASE, SCHEMA or USER statements; scope identifiers are quoted and validated. |
| SCH-02 | `EnsureCreated`, `CreateTables`, `GenerateCreateScript`, read-only `CanConnect`/existence checks and explicit rejection of `EnsureDeleted` | P0 | PostgreSql | §7.2 | Live tests create the P0 model in an authorized empty test schema, seed `HasData`, run create-script deterministically without opening a connection and verify `EnsureDeleted` throws `NotSupportedException` before DDL; a missing target schema makes DDL fail before the first table command and is never created; permission/network errors are not reported as a valid absent schema; no database/schema deletion is performed. |
| SCH-03 | DDL emission and create-script coverage for P0 model features: tables, columns, comments, defaults, identity, computed columns, PK/FK/unique/check constraints, indexes and seed data | P0 | PostgreSql | §7.1, §7.2 | Script tests assert every P0 model construct in the generated script, deterministic output and no silent omission; live created schema matches the model and supports CRUD; unsupported constructs fail validation/generation before DDL; generated create script and live-created schema agree for the tested matrix. |

## 6. Migrations and Reverse Engineering

### MIG - Migrations, history and locks

| ID | Capability and contract | Tier | Mode | Design | Acceptance criteria (evidence required) |
| --- | --- | --- | --- | --- | --- |
| MIG-01 | Migrations SQL generation for the documented P0 table/column/rename/constraint/index/comment/data operations, user-authored raw SQL pass-through, idempotent scripts and down migrations | P0 | PostgreSql | §7.3 | Script tests cover each operation listed in design §7.3 and its down counterpart, idempotent script guards, schema qualification, verbatim `migrationBuilder.Sql` emission and unsupported-operation exception during generation; live tests apply an up migration, apply again idempotently, roll back/down and verify prior schema and data shape; no unsupported op is silently skipped. |
| MIG-02 | History repository, migrator and EF 9/10 database lock; EF 8 serialized-deployment limitation | P0 | PostgreSql | §7.3, §7.4 | Live tests verify history table in scope, ordered pending migration application, target-migration/down behavior, history rows only after success and EF-configured history name in the same schema; EF 9/10 concurrent migrators do not overlap DDL and the lock releases on success/failure/cancel; EF 8 has no lock, is documented as requiring external serialization and passes the single-runner contract; EF 9/10 pending-model protection stays enabled. |
| MIG-03 | Runtime seeding callbacks (`UseSeeding`/`UseAsyncSeeding`) and related EF 9/10 model-lifecycle integration | P1 | All four modes | §7.4 | EF 9/10 only: live tests prove sync/async seeding executes at the correct lifecycle point, follows EF failure/transaction semantics and does not duplicate seed data; EF 8 not applicable; otherwise the limitation is explicit. |
| MIG-04 | Migration bundles and deployable migration artifacts produced and executed with the packed provider | P1 | All four modes | §7.3, §7.5 | Per branch after prioritization: generate a bundle with the matching `dotnet ef migrations bundle`, run it against the declared profile using the packed provider/runtime, record the bundle version/result and apply pending migrations without embedded credentials; if not implemented/tested, bundle support is explicitly unsupported. |

### DES - Reverse engineering and design-time tooling

| ID | Capability and contract | Tier | Mode | Design | Acceptance criteria (evidence required) |
| --- | --- | --- | --- | --- | --- |
| DES-01 | Database model reverse engineering for tables, columns, primary/foreign keys, unique constraints, ordinary indexes, identity/serial and observable default/computed metadata using only public driver metadata/commands | P0 | PostgreSql | §7.5 | Live `GetSchema`/catalog-based tests on a pre-created test schema recover the expected tables/columns/keys/indexes/identity/default/computed metadata; unsupported types are reported through the operation reporter and skipped/represented without guessing; no driver internal/private access is used; only objects in the authorized schema are read. |
| DES-02 | Design-time services, provider configuration code generator and `dotnet ef` CLI flow for scaffold, migrations add/script and database update | P0 | PostgreSql | §7.5 | ToolingConsumer using the packed provider runs `dotnet ef dbcontext scaffold`, `migrations add`, `migrations script` and `database update`; scaffold requires explicit `Compatibility Mode=PostgreSql` in its connection string and fails clearly for missing/`Auto`; generated context uses `UseKingbase(..., KingbaseCompatibilityMode.PostgreSql)` and compiles; CLI exits succeed and generated model/migration round-trips on the live profile. |

## 7. Promoted P1/P2 Capabilities (Active EF Core 10.0.0 and Applicable EF8/EF9 Branch Scope)

### ADV - Advanced mappings and provider features

| ID | Capability and contract | Tier | Mode | Design | Acceptance criteria (evidence required) |
| --- | --- | --- | --- | --- | --- |
| ADV-01 | Sequences and sequence-backed key generation (including an evaluated HiLo design) | P1 | All four modes | §6.6, §7.3 | Only after design/API approval: DDL/script and live tests cover sequence create/alter/drop/restart, key allocation across concurrent contexts, schema scope, uniqueness and rollback; no sequence path is advertised before it passes. |
| ADV-02 | Compiled models, lazy-loading proxies, compiled-model annotations/runtime generation | P1 | All four modes | §5.3, §8.2 | Each artifact is generated and consumed on the branch with tests; mode mismatch fails clearly; compiled model round-trips queries/writes and proxy options match at generation and runtime; lazy loading tests cover reference/collection loading with documented streaming limits. |
| ADV-03 | Advanced reverse engineering for views, expression indexes and additional constraint metadata | P1 | All four modes | §7.5 | Live metadata/scaffolding tests cover selected views, expression indexes and constraint definitions; unsupported definitions are reported rather than guessed; generated DDL does not silently manage view internals unless explicitly designed and tested. |
| ADV-04 | Native `jsonb`, arrays, PostgreSQL enums, ranges and composite/domain mappings plus corresponding query translation | P1 | All four modes | §6.2, §6.4 | Each native type family gets its own mapping, parameter binding, reader, LINQ/query translation and live evidence; array support also resolves the P0 collection-parameter rejection paths safely; no family is accepted by one generic smoke test. |
| ADV-05 | Stored-procedure write mappings and generated/affected-row result mapping | P2 | All four modes | §6.6 | Active for EF Core 10.0.0 after a driver/server capability audit: insert/update/delete mappings, parameter direction/typing, generated values and transaction ownership are tested live; known driver return-value limitations remain documented. |
| ADV-06 | Bulk COPY integration, provider-specific LOB streaming and advanced bulk import/export paths | P2 | All four modes | §3.3, §6.6 | Active for EF Core 10.0.0: define EF ownership/cancellation/error contracts and consume only public driver APIs; passing driver COPY tests does not add this EF capability. |
| ADV-07 | User-defined database function mappings (`HasDbFunction`), provider-specific `EF.Functions` and server-side UDF/table-valued-function translation | P2 | All four modes | §6.4, §6.5 | Active for EF Core 10.0.0: define CLR-to-parameter/result type mapping, nullable and overload rules, schema qualification and query composition; each advertised function is covered by SQL and live semantic tests. |

### MODE - Additional Kingbase compatibility modes

| ID | Capability and contract | Tier | Mode | Design | Acceptance criteria (evidence required) |
| --- | --- | --- | --- | --- | --- |
| MODE-01 | Oracle compatibility-mode provider profile: public enum member, SQL/type/DDL/transaction/query semantics, migrations, scaffold and live support | P0 | Oracle | §9 | Gate in design §9.1 passes on a declared KingbaseES V9 Oracle-mode profile: mode-specific SQL/mapping/DDL tests and live CRUD/migrations/tooling evidence, no reused PostgreSQL evidence; delivered together with the other modes in the same provider/package. Applicability: empty string is represented as NULL; advertised string transforms exclude empty-producing `Trim*`/`Replace`/`Substring` in SQL predicates and fail translation instead of silently returning NULL; all other advertised Oracle features pass live evidence. |
| MODE-02 | MySQL compatibility-mode provider profile | P0 | MySql | §9 | Gate in design §9.1 passes on a declared KingbaseES V9 MySQL-mode profile: mode-specific SQL/mapping/DDL/query/migration/tooling evidence; delivered together with the other modes in the same provider/package; no capability inherited from PostgreSQL mode or the driver. |
| MODE-03 | SQL Server compatibility-mode provider profile | P0 | SqlServer | §9 | Gate in design §9.1 passes on a declared KingbaseES V9 SQL Server-mode profile: mode-specific SQL/mapping/DDL/query/migration/tooling evidence; delivered together with the other modes in the same provider/package; no capability inherited from PostgreSQL mode or the driver. Applicability: trailing-space string equality is compensated with `CHAR_LENGTH`; stored computed-column DDL is unavailable on this server profile and is rejected before DDL (MOD-03/UPD-01), not emulated or inherited. |

## 8. Traceability and Change Rules

- All four compatibility modes are delivered together in the same provider/version tree; do
  not create per-mode provider branches or packages. A mode row closes only with that mode's
  own SQL/type/DDL behavior and live evidence, never with evidence copied from PostgreSQL or
  from the driver.
- Each P0 feature ID has a matching implementation work item in the
  [progress document](development-progress.md). The work item cannot be accepted while this
  matrix row's acceptance criteria are unmet.
- An accepted limitation is not a silent pass. If a P0 criterion cannot be met on the declared
  profile, record the concrete limitation against the row and either reject the unsupported
  input or change the design/scope through review before declaring acceptance.
- Adding a feature ID, promoting a tier or changing a mode's scope requires updating this
  document first, then the design if architecture changes, then the progress mapping. Keep IDs
  stable across branches; do not renumber to hide removals.


### Promoted P1/P2 implementation evidence notes (2026-12-23)

Detailed contracts and declared boundaries are in design §13. Branch-local evidence rows
EV-807..EV-813 record the audit and final four-mode runs. Perimeter rules: `QRY-09` NativeAOT/trimming and
precompiled queries are explicitly not supported on all branches (Microsoft experimental;
user decision 2026-12-24); compiled-model
mode mismatch is validated for options-supplied models and auto-discovered compiled models
(the latter at command creation before opening/executing SQL); native enum/composite bindings require the
public `KingbaseDataSource.TypeMappings` registry on a supplied connection; native JSONB is
excluded from SQL Server trailing-space rewriting; SQL Server-mode arrays use `_int4`-style
catalog names; enum/composite literals are rejected in favor of parameters; stored procedures
support input parameters through the text-CALL path, and result columns/output/input-output
parameters through the provider's `CommandType.StoredProcedure` relational-command path.
Server-mode boundaries:
SQL Server-mode `CALL` for `INOUT` procedures returns no output row; MySQL SQL-language OUT
functions fail with SQLSTATE 42P13 while PL/pgSQL OUT routines are supported; large objects
require an explicit local transaction; COPY
commands are caller-supplied raw SQL. Reverse-engineering warnings are surfaced through the
operation reporter; check/ON UPDATE annotations are not silently converted into guessed EF
constraints.

Branch notes: `QRY-09` NativeAOT/precompiled queries are experimental in EF Core and explicitly
not supported on all branches; EF8 ships no AOT sample or provider precompiled-query hooks.
EF9/EF10 seeding callbacks (`MIG-03`) and EF10 named filters (`QRY-08`) are N/A on EF Core 8.
EF Core 8 accepts the 13 applicable promoted rows with branch-local evidence EV-807..EV-813 in
[development-progress.md](development-progress.md);
its migration bundles require a separate startup project for `dotnet ef 8.0.0` generation.
