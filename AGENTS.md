# AGENTS.md — Kingbase Entity Framework Core Provider

This file is the working agreement for every human or automated contributor in this repository.
Read it before inspecting code, creating branches, editing files or running release commands.

## 1. Start here

Read these documents in order before changing code:

1. [docs/design.md](docs/design.md) — architecture, contracts, decisions, acceptance gates.
2. [docs/feature-matrix.md](docs/feature-matrix.md) — the only authority for feature IDs, tiers,
   mode scope and acceptance criteria.
3. [docs/development-progress.md](docs/development-progress.md) — the only editable work-item
   checklist, evidence ledger and status record.

Do not treat a design statement as proof that a capability works. A feature is accepted only
when every acceptance criterion in the feature matrix has evidence on its own EF major branch.
Keep implementation progress, offline evidence and live-server evidence distinct.

### Current baseline

- Develop EF Core 10 work on `efcore/10.0`; local `dev` tracks the EF10 delivery head. Keep
  `master` as the stable snapshot and merge into it only when explicitly directed. When
  development of the next major starts, create a separate version branch for it;
  `efcore/10.0` then remains the maintenance and release branch for EF Core 10.
- Version branches are `efcore/10.0`, `efcore/9.0` and `efcore/8.0`. Each is a self-contained
  tree with its own provider, tests, docs, version and evidence.
- Delivery order is EF Core 10 -> EF Core 9 -> EF Core 8; EF9 and EF8 are delivered on their
  own independent branches with branch-local evidence that is never copied between versions.
- The EF Core 10 declared delivery scope is the 41 P0 features plus the 15 branch-applicable
  promoted P1/P2 features across all four modes. `QRY-09` (NativeAOT/trimming and precompiled
  queries) is explicitly not supported on all branches because Microsoft documents native AOT
  and precompiled queries as experimental and the user decision excludes AOT.
- The first stable target is P0 for KingbaseES V9 in all four concrete compatibility modes:
  `PostgreSql`, `Oracle`, `MySql` and `SqlServer`.
- **All compatibility modes are delivered together in the same provider tree and package.**
  Do not split modes into separate projects, branches or packages, do not implement one mode
  as a post-P0 extension, and never use PostgreSQL SQL/type/DDL/query behavior as a fallback
  for another mode. Mode-specific behavior is selected explicitly from the configured mode.
- P1 and P2 features are active only where the feature matrix, design and progress tracker
  record branch-local acceptance. Never advertise an unsupported, N/A or explicitly excluded
  item as supported.

## 2. Identity and fixed contracts

| Item | Contract |
| --- | --- |
| Package ID | `$(KingbasePackagePrefix).Kingbase.EntityFrameworkCore`, prefix defaults to `Sharp` |
| Provider assembly | `Kingbase.EntityFrameworkCore` |
| Runtime namespace | `Kingbase.EntityFrameworkCore` |
| Options-builder namespace | `Microsoft.EntityFrameworkCore` |
| Design-time namespace | `Kingbase.EntityFrameworkCore.Design` |
| Driver | `KingbaseConnector` `0.2.2` (direct reference), public APIs only |
| EF Core 10 | `net10.0`, `LangVersion` `latest`, EF `[10.0.0,11.0.0)`, version `10.0.1` |
| EF Core 9 | `net9.0`, `LangVersion` `13.0`, EF `[9.0.0,10.0.0)`, version `9.0.1` |
| EF Core 8 | `net8.0`, `LangVersion` `12.0`, EF `[8.0.0,9.0.0)`, version `8.0.1` |

- The provider enum is `Kingbase.EntityFrameworkCore.KingbaseCompatibilityMode`, not the driver
  enum. P0 exposes `PostgreSql`, `Oracle`, `MySql` and `SqlServer`. `Auto` is never accepted in
  EF configuration or cache identity; the driver's `Auto` policy may be normalized only for a
  provider-created connection to the selected explicit mode. Unknown/undefined enum values fail
  before use.
- Required public surface: generic and non-generic `UseKingbase` for connection string and
  supplied `DbConnection`, generic and non-generic `EnableKingbaseSchemaManagement(string)`,
  and `Database.IsKingbase()`. Names and namespaces above are fixed.
- Overriding `KingbasePackagePrefix` changes only the package ID, never assembly names or
  namespaces.
- Do not add a provider-specific callback builder until a real provider option needs it.
- `Microsoft.EntityFrameworkCore.Design` is compile/design-time only (`PrivateAssets=all`) and
  must not become a runtime package dependency.

## 3. Scope and hard exclusions (P0)

Target: KingbaseES V9 through ordinary direct connections in `PostgreSql`, `Oracle`, `MySql` and
`SqlServer` compatibility modes. All four modes are in the same P0 delivery and share one
provider, package, version line and test harness; mode-specific SQL, types, DDL, literals,
functions, pagination and generated-value behavior live behind explicit mode profiles.

In scope: the P0 features (including the three mode rows) covering configuration, connections and mode safety, diagnostics,
SQL/identifiers/parameters/literals, the type-mapping baseline, relational model/DML/query
baseline, local transactions/savepoints, schema creation/DDL, migrations, and reverse
engineering/tooling. The exact text and acceptance criteria are in the feature matrix.

Out of scope unless formally promoted:

- Driver-layer work: protocol, authentication, TLS, pooling, keepalive, routing, failover,
  wire codecs, credential providers. These belong to `KingbaseConnector`.
- Wrapping or depending on `Kdbndp`, `Npgsql.EntityFrameworkCore.PostgreSQL` or another EF provider.
- Creating/dropping databases, schemas or users, including `EnsureDeleted`. The provider never
  creates or drops a schema as a convenience.
- Automatic retries, ambient `TransactionScope`, distributed/two-phase transactions.
- Native arrays, JSON/JSONB, ranges, composite/domain types, PostgreSQL enums, spatial/full-text,
  LOB streaming and COPY in P0. Do not emit array-typed parameters for collection `Contains`.
- Multi-row/multi-command modification batching. `MaxBatchSize > 1` must be rejected, never
  silently clamped or ignored.
- TPT/TPC, entity splitting, keyless mappings, sequences, compiled models, lazy proxies,
  implicit `xmin`/rowversion, stored-procedure writes, `HasDbFunction`, custom diagnostics
  sources, and other P1/P2 items.
- Runtime mode auto-discovery as an EF model/SQL/cache identity. `Auto` is a driver connection
  policy only, normalized before use; every EF model/service/cache is tied to one explicit mode.
- Treating a PostgreSQL-only type name, SQL function, DML shape, DDL fragment, pagination form or
  generated-value path as portable to Oracle/MySQL/SQL Server mode without that mode's profile
  and acceptance evidence.

Runtime server-mode discovery is not allowed. Only executing database operations may open a
connection; options/model/migration-C#/script generation must not open an implicit connection.

## 4. Driver boundary and ADO.NET blockers

- Provider code may call only public `KingbaseConnector` APIs. No `InternalsVisibleTo`, driver
  internal reflection, private-field access, copied protocol/type-registry logic, or package
  `PrivateAssets` bypass.
- Use public driver types for connections, commands, parameters, readers, transactions,
  savepoints, batches and metadata. Do not redeclare driver types.
- Connection rules:
  - Provider-created connection: parse with the public `KingbaseConnectionStringBuilder`,
    normalize omitted/`Auto` mode to the selected explicit provider mode, accept matching explicit mode,
    reject conflicts before creating/opening anything, preserve every other setting. Create via
    public driver API and dispose when EF's lease ends.
  - Caller-supplied `DbConnection`: must be `KingbaseConnection` with explicit matching mode.
    Never rewrite it. Reject other implementations, omitted/`Auto` and conflicting mode before
    open. Honor EF's `contextOwnsConnection`; never dispose a connection the provider does not own.
  - Server-mode mismatch is checked by the driver on open and surfaces without fallback. No SQL
    probe to discover or change server mode.
- **If a needed driver/ADO.NET capability is absent, broken or semantics-incompatible:** stop the
  local path, do not work around it with reflection, different driver, inline protocol logic or a
  guessed fallback. Record: failing public API or missing API, scenario, expected vs actual,
  exact SQL/server evidence where available, affected feature IDs and whether it blocks offline
  or live work. Report it to the user as an ADO.NET/driver blocker for the user to fix, and keep
  the affected acceptance cell unchecked. Non-blocked work may continue.
- Driver exceptions must not be swallowed. Preserve inner errors and EF's standard exception
  behavior. Never leak credentials or complete connection strings in provider logs, exceptions,
  cache keys or diagnostics.
- The driver's `KingbaseBatch` does not authorize P0 multi-command EF batching.

## 5. Safety invariants

### Schema ownership

- Every provider-executed or emitted schema DDL path requires
  `EnableKingbaseSchemaManagement(schema)` (valid non-empty identifier, no NUL). DDL without
  opt-in fails before connection use/DDL.
- Before executing DDL: verify session current schema equals the configured schema; every model
  object resolves to that schema (unqualified entities are treated as in scope; explicit other
  schema rejected); migration history table resolves to the same schema. Probe read-only via a
  public driver command, compare in managed code, never interpolate the target into the probe.
  Any failure aborts before the first mutating command.
- DDL identifiers are quoted/validated. No `CREATE/DROP DATABASE|SCHEMA|USER`, no role DDL.
- `EnsureDeleted` throws `NotSupportedException` before DDL. A missing target schema fails DDL;
  it is never created. Permission/network failures are not reported as "schema absent".
- `migrationBuilder.Sql(...)`/`SqlOperation` is an explicit raw escape hatch: emit verbatim and
  document that the provider does not parse or scope-check arbitrary raw SQL.
- Unsupported migration operations fail with `NotSupportedException` during command generation,
  before any partial migration execution.
- EF 9/10 migrations require the provider database lock. If the server profile cannot supply it,
  fail rather than migrate unlocked. EF 8 has no lock: document external serialization only.
- Generated create scripts and live execution use the same generator and guards. Script
  generation is deterministic and does not open a connection.

### Writes, transactions, failure

- One modification command per batch in P0. Never clamp `MaxBatchSize`.
- Prefer `INSERT ... RETURNING` on the same connection/transaction for generated keys, defaults
  and computed values. A same-connection/same-transaction follow-up read is allowed only under
  the documented server-profile fallback. Never use a new connection or global `lastval()`.
- Updates/deletes use original values in predicates; explicit application concurrency tokens are
  enforced by affected-row checks and surface standard EF concurrency behavior.
- Reuse EF's relational transaction pipeline and native driver transactions/savepoints unless a
  proven mismatch requires an override. Validate supplied transactions before execution.
- No automatic retry/replay, including DDL/migrations/locking. Cancellation propagates; on
  unknown outcome do not claim success or replay; cleanup failures must not mask the primary error.
- Query translation must not hide client-side row loops/table scans. Untranslatable expressions
  fail with EF's standard translation exception. Never emit `= NULL`. Primitives in
  LINQ/DML/raw parameterized APIs are parameters, not interpolated SQL.

## 6. Type-mapping baseline (P0)

The table below is the PostgreSQL-mode baseline. It is not a portable type table. Oracle,
MySQL and SQL Server modes each require their own mode profile for every CLR type, facet,
literal, parameter type and DDL declaration, verified on the declared KingbaseES V9 profile.
Shared code is allowed only when the SQL, ownership and error contract are identical across
the modes being shared.

| CLR | Store type | Required rules |
| --- | --- | --- |
| `bool` | `boolean` | Nullable via `bool?`; no implicit numeric coercion |
| `sbyte`, `byte`, `short` | `smallint` | Range check target/CLR bounds |
| `ushort`, `int` | `integer` | Range check target/CLR bounds |
| `uint`, `long` | `bigint` | Range check target/CLR bounds |
| `ulong` | `numeric(20,0)` | Exact, never narrow through signed types |
| `decimal` | `numeric` | P 1..38, S 0..P; exact, no implicit rounding |
| `float` | `real` | Verify finite and documented NaN/Infinity behavior live |
| `double` | `double precision` | Same as `float` |
| `string` | `text`; max length -> `character varying(n)`; fixed length -> `character(n)` | Fixed length requires length; Unicode is UTF-8 encoding, not validation |
| `byte[]` | `bytea` | Max/fixed length are unenforceable -> reject |
| `Guid` | `uuid` | Exact round-trip/key/index; reject length/numeric facets |
| `DateOnly` | `date` | Calendar round-trip, no timezone conversion |
| `TimeOnly` | `time without time zone` | Precision 0..6; out-of-day rejected client-side |
| `DateTime` | `timestamp without time zone` | Only `Unspecified`; readback `Unspecified`; precision 0..6 |
| `DateTimeOffset` | `timestamp with time zone` | Normalize inputs to UTC; zero-offset instant readback; precision 0..6 |
| `TimeSpan` | `interval` | Exact duration, negative supported; precision 0..6 only if declared server proves syntax |

- Nullable types keep the same store mapping and nullable metadata. SQL NULL is distinct from
  default/zero. Typed NULL parameters must set an explicit driver type/`DataTypeName` where
  `DbType` is insufficient; never send untyped nulls.
- Enums use EF integer mapping or explicit numeric/string value converters; no native enum types.
- Value converters compose with the mapping of the converted-to CLR type; they do not bypass type,
  NULL or range checks.
- Explicit store types must resolve to the supported baseline; unknown/incompatible types and
  unenforceable facets fail model validation before SQL. Do not guess from names or send as text.
- Identifiers: double quotes, embedded quotes doubled, schema-qualified as `"schema"."object"`;
  reject NUL; no silent truncation. Parameters use EF's `@pN` and public driver parameter APIs.
- Literals: invariant culture, exact numeric/temporal/binary values, quotes/backslashes/newlines/
  non-ASCII, independent of mutable session settings (or reject unsupported settings). Values in
  data paths remain parameters unless a literal is required (defaults/DDL/data migration).
- Only the tested function baseline in design §6.5 may translate. Unlisted overloads or
  unproven semantics must fail translation. LIKE escaping is generated and tested. Do not emulate
  .NET culture/ordinal comparison client-side.

## 7. Engineering conventions

- Build with an installed .NET 10 SDK (supports `.slnx`); `global.json` selects the
  Microsoft.Testing.Platform test runner and no SDK version is pinned. Test on the branch's
  target runtime (`net10.0`, `net9.0`, `net8.0`). Unit, functional and live tests use the
  official `xunit.v3` package. `SpecificationTests` has no direct `xunit` reference: because
  the EF Core specification-test package is compiled against xUnit v2, it consumes that
  package's transitive xUnit v2 test types through the official `xunit.runner.visualstudio`
  adapter and runs through `dotnet vstest`. Do not require an older SDK to build.
- Central Package Management is mandatory. Use bounded EF dependency ranges above, the direct
  exact driver package (`KingbaseConnector` `0.2.2`) and a single tested EF patch set per branch.
- `Nullable=enable`, `ImplicitUsings=disable`, `TreatWarningsAsErrors=true`,
  `Deterministic=true`, branch-local `Version`, XML docs for the provider package.
- Reuse EF relational/public extension points and BCL/native driver features before adding code.
  Override only services needing provider SQL/semantics. No single-mode dialect interface, no
  speculative compatibility layer, no helper package when existing APIs suffice. Deletion/reuse
  before new abstractions.
- EF internal/protected APIs are version-local: use only at a required extension point, suppress
  the exact warning with a justification and removal condition, and re-review on every branch.
  Do not copy source from another EF provider. EF internals from one major never flow to another
  branch via shared source or compiled artifacts.
- Public APIs are nullable-annotated and XML-documented. Invalid inputs throw specific argument/
  not-supported exceptions before connection/service use. Warnings/suppressions need reasons.
- Preserve existing contracts and the real end-to-end flow: input -> options/state -> validation
  -> payload -> driver API -> result/materialization. No UI-only/unused state or disconnected path.
- Non-trivial logic (branches, loops, type mapping, SQL/literal generation, schema guards,
  migrations) leaves one minimal runnable check: smallest assert/test that catches breakage. Do
  not weaken tests to make them pass. Fix the shared root cause, not only the reported caller.
- Mark deliberate, proven shortcuts with a `ponytail: <ceiling>, <upgrade path>` comment only
  where the ceiling is real. Do not label every simplification as debt.
- Keep changes within the owning branch and P0 scope. Do not leave placeholders advertised as
  supported. Unsupported inputs must fail clearly before partial DDL/partial writes/wrong results.

## 8. Repository layout (per version branch)

```text
.github/workflows/ci-cd.yml
Directory.Build.props / Directory.Packages.props
Kingbase.EntityFrameworkCore.slnx
README.md
docs/{design.md,feature-matrix.md,development-progress.md}
src/Kingbase.EntityFrameworkCore/{Internal,Metadata,Storage,Query,Update,Migrations,Design}/...
tests/
  Kingbase.EntityFrameworkCore.UnitTests/
  Kingbase.EntityFrameworkCore.FunctionalTests/
  Kingbase.EntityFrameworkCore.SpecificationTests/
  TestUtilities/
  Kingbase.EntityFrameworkCore.PackageConsumer/   # standalone, local nupkg only
  Kingbase.EntityFrameworkCore.ToolingConsumer/   # standalone, dotnet ef CLI
  Kingbase.EntityFrameworkCore.LiveTests/         # standalone, opt-in
samples/
  KingbaseProviderFeatureProbe/                   # standalone manual flow probe
  KingbaseProviderValidation/                    # standalone manual dotnet ef migration flow
  Shared/
```

- `PackageConsumer`, `ToolingConsumer`, `LiveTests` and `samples/*` stay outside the default
  solution so ordinary builds/tests never require credentials, a live server or a prior pack.
  CI verifies the packed candidate package after every run; matching release tags also run the
  isolated, credential-free `PackageConsumer` before artifact upload. `ToolingConsumer`,
  `LiveTests` and samples stay outside hosted CI: run tooling checks locally against the packed
  provider and authorized profiles, and run samples manually for end-to-end flow checks. None
  replace acceptance-gate evidence.
- `TestUtilities` is test-only and must not flow into the provider package.
- The default solution covers provider + unit/functional/specification tests.
- `artifacts/`, `bin/`, `obj/`, logs/TRX/nupkgs are ignored; keep raw evidence there only.

## 9. Testing, evidence and status

Test layers and boundaries (design §10):

- **Unit / Functional / Specification (offline):** options, cache identity, type mappings,
  literals/parameters, SQL and DDL shape, update/migration command shape, deterministic scripts,
  service graph and controlled materialization. SQL assertions/mocks are never live proof.
- **Live:** only with `KINGBASE_RUN_LIVE_TESTS=1`; connection strings come from User Secrets ID
  `Kingbase.EntityFrameworkCore.LiveTests`, key `ConnectionStrings:Kingbase<Mode>` (for example
  `ConnectionStrings:KingbasePostgreSql`, `ConnectionStrings:KingbaseOracle`), including the
  matching explicit `Compatibility Mode=<Mode>`. Each mode needs its own live profile/evidence.
  Without opt-in, tests skip and load no secrets. Tests operate
  only on uniquely named, test-owned objects in a pre-provisioned authorized schema and clean up
  only those objects. Never create/drop database/schema/user as test convenience.
- Record environment fingerprint safely: branch/revision, provider/EF/driver versions, client
  TFM/runtime, OS, server version/build, compatibility mode, TLS profile, authorized schema.
  Never record credentials/full connection strings/machine absolute paths.
- **PackageConsumer:** isolated local-feed restore only (provider nupkg + public NuGet deps), no
  provider `ProjectReference`; verifies package ID/version/TFM asset/dependency ranges/README and
  no unexpected files; runs a minimal smoke flow. Pack success alone is not consumer proof.
- **ToolingConsumer:** isolated clean directory, packed provider only, runs real `dotnet ef`
  scaffold/migrations add/script/database update and compiles generated code on the profile.
- **Manual samples (`samples/`):** standalone feature probe with rich entity shapes and a
  `dotnet ef` migration validation runner; outside the default solution and CI, using the
  `LiveTests` User Secrets and `kfs_` test-owned tables in the authorized schema. They verify
  flows and types manually and never replace the feature, live, package or tooling gates.
- Do not claim a live gate, hosted CI gate or tooling gate without actual evidence. Offline-only
  completion stays unticked in the feature cells; record exact missing live checks in Notes.

Progress/evidence rules:

- `docs/feature-matrix.md` owns *what* and acceptance criteria; `docs/design.md` owns *how* and
  decisions; `docs/development-progress.md` owns status, work items and evidence. Contract changes
  update the matrix first, then design, then progress mapping. Keep feature IDs stable.
- Edit existing progress rows in place. Never add duplicate progress rows, per-batch reports or a
  parallel status file. Milestones/gates roll up only when every stated condition is met.
- `[ ]` means not accepted (including coded/offline-only/live pending). `[x] EV-###` requires a
  new evidence row with date, branch, revision/package, safe environment description, result and
  repository-relative artifact/reference, plus Notes explaining any limitation. Blockers keep
  `[ ]` and Notes start with `BLOCKED: cause; owner`.
- Never copy another branch's pass/evidence as acceptance. Re-run evidence after relevant changes
  and append a new EV row; do not erase old rows.
- Do not mark a feature accepted if a P0 criterion fails. Record the concrete limitation against
  the row and either reject the unsupported input or change scope via reviewed docs first.

## 10. Build, check and release commands

Use focused checks while iterating, then run the branch's required offline suite before claiming
offline completion:

```powershell
dotnet restore Kingbase.EntityFrameworkCore.slnx
dotnet build Kingbase.EntityFrameworkCore.slnx -c Release   # must be 0 warnings / 0 errors
dotnet test Kingbase.EntityFrameworkCore.slnx -c Release --no-build
dotnet vstest tests/Kingbase.EntityFrameworkCore.SpecificationTests/bin/Release/net10.0/Kingbase.EntityFrameworkCore.SpecificationTests.dll
dotnet pack src/Kingbase.EntityFrameworkCore/Kingbase.EntityFrameworkCore.csproj -c Release -o artifacts/release
```

- Develop on `efcore/10.0`; do not merge into `master` or other version branches every round.
  Merge into `master` only when explicitly directed. `efcore/9.0` and `efcore/8.0` are
  delivered on their own independent branches with branch-local evidence.
- Before finalizing: inspect `git status`/diff, rerun the narrowest relevant check and the
  required build/tests, review any test skips and evidence, and report only verified results.
- Never push, create tags, publish packages, alter remote settings or enable hosted CI without
  explicit user authorization. Local branch creation is allowed for implementation, but remote
  operations are not implied.

## 11. Review checklist for every change

- [ ] Correct branch, owning EF major, target TFM/LangVersion/dependency ranges unchanged or
      deliberately updated per docs.
- [ ] Change is inside P0 (or explicitly promoted); no speculative abstraction/helper/dependency.
- [ ] Public API names/namespaces/nullability/XML docs match the fixed contract.
- [ ] Driver calls are public-only; no internal reflection; any driver limitation recorded as an
      ADO.NET blocker instead of worked around.
- [ ] Mode/connection ownership rules hold; no network I/O at options/model/script generation.
- [ ] Schema guard runs before every DDL path; unsupported operations fail before partial effects.
- [ ] Generated values/readback, concurrency, single-command batch, no-retry and transaction
      contracts hold.
- [ ] Types/facets/NULL/literals/identifier quoting parameter binding match design; unsupported
      inputs are rejected, not guessed or silently rounded/truncated.
- [ ] Tests cover positive, negative and boundary behavior for the touched contract; no weakened
      tests; offline/live/package/tooling claims are accurate.
- [ ] Progress/evidence updated only for actually accepted items; no credentials or secrets.
- [ ] `dotnet build ... -c Release` and relevant tests run and results reported honestly.
