# Kingbase EF Core 10 samples

These standalone console projects are manual end-to-end flow probes. They target the EF Core 10
provider tree in this repository and are intentionally **not** part of
`Kingbase.EntityFrameworkCore.slnx`, the unit/functional/specification suites or CI. Run them
locally when checking that realistic entity models, types, features and `dotnet ef` workflows
still work as a whole against authorized KingbaseES V9 databases.

The feature probe and migration validation projects reference the branch provider project
directly (not the packed package) and read the same User Secrets store as
`Kingbase.EntityFrameworkCore.LiveTests`:

```text
ConnectionStrings:KingbasePostgreSql = ...;Compatibility Mode=PostgreSql
ConnectionStrings:KingbaseOracle     = ...;Compatibility Mode=Oracle
ConnectionStrings:KingbaseMySql      = ...;Compatibility Mode=MySql
ConnectionStrings:KingbaseSqlServer  = ...;Compatibility Mode=SqlServer
Kingbase:Schema                      = <pre-provisioned authorized schema>
# optional per-mode override: Kingbase:Schema:<Mode>
```

The configured connection string must carry the explicit matching `Compatibility Mode` and the
session `current_schema()` must equal `Kingbase:Schema` (or its per-mode override). The samples
never create, alter or drop databases, schemas or users. Each run creates uniquely named `kfs_`
tables inside the authorized schema, verifies their presence in the catalog, drops only those
tables in a `finally` block and verifies their removal. Credentials and full connection strings
are never printed.

## Feature probe

`KingbaseProviderFeatureProbe` runs every scenario independently for the selected modes and a
fresh table prefix.

```powershell
dotnet run --project samples/KingbaseProviderFeatureProbe -c Release -- --list
dotnet run --project samples/KingbaseProviderFeatureProbe -c Release -- --dry-run --mode all
dotnet run --project samples/KingbaseProviderFeatureProbe -c Release -- --mode all
dotnet run --project samples/KingbaseProviderFeatureProbe -c Release -- --mode all --sync
dotnet run --project samples/KingbaseProviderFeatureProbe -c Release -- --mode oracle --only relationships
```

Options:

- `--list` prints scenario names without connecting.
- `--mode all|postgresql|oracle|mysql|sqlserver` selects modes (default `all`).
- `--only text` runs scenarios whose name contains `text`.
- `--dry-run` builds each model and validates `GenerateCreateScript()` offline; it loads no
  secrets and opens no connection.
- `--sync` uses synchronous EF operations instead of the default async operations.

Each mode/scenario reports `PASS` or `FAIL [stage]` and the process exits non-zero on any failure.
Scenarios cover:

| Scenario | Entity shapes and verified flow |
| --- | --- |
| `relationships-and-keys` | Generated integer keys (identity), one-to-one dependent, alternate key, nullable self-reference/FK, composite primary key, optional FK relationship, many-to-many skip navigation with join table, `Include`/`ThenInclude`/`AsSplitQuery` with tracking fixup, relationship updates and cascade/join cleanup |
| `owned-and-computed` | Owned reference in the owner table, owned collection in a separate table, numeric/string enum converters, generated/default values readback, mode-specific stored computed column, composite-key owned rows, updates and cascading delete |
| `inheritance-tph` | TPH discriminator mapping, base-type query with concrete materialization, derived updates and deletes |
| `scalar-values-and-defaults` | All P0 scalar mappings: `bool`, signed/unsigned integers through `ulong`, exact `decimal`, `float`, `double`, `string` fixed-length behavior, `byte[]`, `Guid`, `DateOnly`, `TimeOnly`, `DateTime`, `DateTimeOffset` UTC normalization, `TimeSpan/interval`, nullable NULL round-trip, enum converters and database defaults |
| `linq-grouping-and-pagination` | Filter, grouping with `Count`/`Sum`, ordering, `Skip`/`Take`, offset-only paging, empty pages, `Distinct` and scalar `IN` expansion for primitive collections |
| `filters-and-tracking` | Global query filter with `IgnoreQueryFilters`, context value parameter changes, `AsNoTracking` and tracking identity |
| `query-functions` | Bounded string functions, decimal math/rounding, temporal components and add operations; Oracle covers its declared subset where empty-string-producing transforms are intentionally untranslated |
| `parameterized-raw-sql` | `FromSqlRaw` composition over a special-character value, scalar `SqlQueryRaw` and parameterized `ExecuteSqlRaw` update; values stay bound parameters |
| `bulk-update-and-delete` | Single set-based `ExecuteUpdate`/`ExecuteDelete` with affected counts and no implicit transaction |
| `optimistic-concurrency` | Stale tracked update rejected with `DbUpdateConcurrencyException` while the stored row keeps the newer token |
| `transaction-and-savepoint` | Explicit transaction, savepoint rollback, commit and persisted-row verification |

Mode applicability follows the accepted P0 profile in [development-progress.md](../docs/development-progress.md):
`SqlServer` models do not configure stored computed columns (the provider rejects them before
DDL), and Oracle's `query-functions` scenario omits `Trim*`/`Substring`/`Replace` because the
server represents empty strings as NULL.

## Migration validation

`KingbaseProviderValidation` validates the real `dotnet ef` flow for a two-step migration. It
requires PowerShell 7 and an EF Core 9 `dotnet-ef` global/local tool (`dotnet tool install --global dotnet-ef --version 9.0.0`).

```powershell
./samples/KingbaseProviderValidation/Run-Migrations.ps1 -Mode All -GenerateOnly
./samples/KingbaseProviderValidation/Run-Migrations.ps1 -Mode All
./samples/KingbaseProviderValidation/Run-Migrations.ps1 -Mode Oracle
```

For each selected mode the runner copies the sample project into its own
`artifacts/sample-migrations-<mode>-<id>/` workspace, then:

1. Runs `dotnet ef migrations add InitialJournal` with a model revision that omits the later
   nullable column, and `dotnet ef migrations add AddJournalNotes` with the updated model.
2. Builds the generated migration code and exports `forward.sql`, `idempotent.sql` and
   `rollback.sql` into the workspace.
3. Unless `-GenerateOnly` is set, runs the compiled sample console. It applies the first
   migration, inserts a journal row and a composite-key detail row, applies the upgrade, checks
   preserved relationship data and the new column round-trip, rolls back the upgrade, checks the
   rows survive, reapplies twice, rolls back to zero and verifies table cleanup.

Each run uses a custom history table `kfs_<id>H` in the authorized schema. The runner leaves the
generated C# files, snapshot and SQL under the workspace for inspection; `artifacts/` is ignored.
`-RestoreSource <path>` can supply an additional NuGet restore source. Without local secrets,
`-GenerateOnly` uses a placeholder `sample` schema in the generated SQL; live runs require the
configured schema and connection strings.

## NativeAOT and compiled-model sample

`KingbaseNativeAotValidation` is the EF Core 9 bounded NativeAOT/precompiled-query profile
(experimental in EF Core 9 and outside the default solution/CI). It generates the compiled
model and precompiled-query interceptor at publish time with `Microsoft.EntityFrameworkCore.Tasks`
9.0.23, then checks metadata annotation preservation, fixed-location precompiled query results,
compiled-model insert/update/delete and cleanup in the authorized `efcore_live` schema.
The sample pins Roslyn Workspaces 5.0.0 and requires running `dotnet publish` from a .NET 9 SDK
(for example the branch-local `artifacts/dotnet9/dotnet.exe`); EF9 Tools' MSBuild locator does
not work under an SDK-10-only host. Ordinary branch builds/tests still use the installed .NET
10 SDK.

```powershell
$env:AOT_MODE = 'PostgreSql'
dotnet publish samples/KingbaseNativeAotValidation -c Release -r win-x64 `
  -p:KingbaseMode=PostgreSql -o artifacts/ef9-aot/PostgreSql
$env:KB_AOT_CONNECTION = '<LiveTests secret ConnectionStrings:KingbasePostgreSql>'
$env:AOT_LIVE = '1'
artifacts/ef9-aot/PostgreSql/KingbaseNativeAotValidation.exe
```

Repeat per mode (`PostgreSql`, `Oracle`, `MySql`, `SqlServer`). For the regular dynamic-query
comparison, run a JIT build with `AOT_REGULAR=1`; no connection string or credentials are stored
in the sample or tracked docs.

## Boundaries

The samples are exploratory/regression helpers for the EF Core 9 branch. They do not replace
the unit, functional, relational specification, opt-in live (`LiveTests`), package consumer or
tooling consumer acceptance gates. The feature probe, two-step migration validation and
EF9-bound NativeAOT/compiled-model sample above are the branch's manual samples.
