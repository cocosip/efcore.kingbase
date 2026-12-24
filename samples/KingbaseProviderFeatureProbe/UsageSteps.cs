using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using KingbaseSamples;
using Microsoft.EntityFrameworkCore;
using Mode = Kingbase.EntityFrameworkCore.KingbaseCompatibilityMode;

namespace KingbaseProviderFeatureProbe;

internal static partial class Scenarios
{
    private static Step[] GetUsageSteps() =>
    [
        new("scalar-values-and-defaults", Shape.Usage, ScalarValues),
        new("linq-grouping-and-pagination", Shape.Usage, LinqQueries),
        new("filters-and-tracking", Shape.Usage, FiltersAndTracking),
        new("query-functions", Shape.Usage, QueryFunctions),
        new("parameterized-raw-sql", Shape.Usage, RawSql),
        new("bulk-update-and-delete", Shape.Usage, BulkWrites),
        new("optimistic-concurrency", Shape.Usage, Concurrency),
        new("transaction-and-savepoint", Shape.Usage, Savepoints)
    ];

    private static void ConfigureUsage(ModelBuilder model, string root, Context context)
    {
        var record = model.Entity<SampleRecord>().ToTable(root + "R");
        record.HasKey(row => row.Id);
        record.Property(row => row.Id).ValueGeneratedNever();
        record.Property(row => row.Title).HasMaxLength(80).IsRequired();
        record.Property(row => row.FixedCode).HasMaxLength(4).IsFixedLength().IsRequired();
        record.Property(row => row.Amount).HasPrecision(12, 2);
        record.Property(row => row.Active).HasDefaultValue(true).HasSentinel(false);
        record.Property(row => row.Score).HasDefaultValue(10);
        record.Property(row => row.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
        record.Property(row => row.Version).ValueGeneratedNever().IsConcurrencyToken();
        record.Property(row => row.Time).HasPrecision(3);
        record.Property(row => row.UpdatedAt).HasPrecision(3);
        record.Property(row => row.Duration).HasPrecision(3);
        record.Property(row => row.StatusNumeric).HasConversion<int>();
        record.Property(row => row.StatusText).HasConversion<string>().HasMaxLength(16).IsRequired();
        record.HasIndex(row => new { row.Workspace, row.Title }).IsUnique();
        record.HasQueryFilter(row => row.Workspace == context.Workspace);
    }

    private static async Task Seed(Context context, bool useAsync)
    {
        context.AddRange(
            NewRow(1, "alpha", 12.50m),
            NewRow(2, "alpine", 7.50m),
            NewRow(3, "beta", 4.00m),
            NewRow(4, "archived", 2.00m, active: false),
            NewRow(5, "other", 1.00m, workspace: 2));
        await Save(context, useAsync);
        context.ChangeTracker.Clear();
    }

    private static SampleRecord NewRow(
        int id,
        string title,
        decimal amount,
        bool active = true,
        int workspace = 1)
        => new()
        {
            Id = id,
            Title = title,
            FixedCode = "AB",
            Workspace = workspace,
            Active = active,
            Version = 1,
            Amount = amount,
            Count = 1,
            CreatedAt = new DateTime(2024, 2, 29, 23, 30, 0, DateTimeKind.Unspecified),
            Day = new DateOnly(2024, 2, 29),
            Time = new TimeOnly(23, 30, 0),
            StatusNumeric = SampleStatus.Active,
            StatusText = SampleStatus.Active
        };

    private static string ExpectedFixedCode(string value, Mode mode)
        => mode == Mode.MySql ? value : value.PadRight(4);

    private static async Task ScalarValues(Context context, bool useAsync, Action<string> stage)
    {
        stage("write scalar and nullable values and read database defaults");
        var sample = new SampleRecord
        {
            Id = 1,
            Title = "测试 record",
            FixedCode = "AB",
            Workspace = 1,
            Version = 1,
            Amount = 1234.56m,
            Count = ulong.MaxValue,
            Day = new DateOnly(2024, 2, 29),
            Time = new TimeOnly(23, 30, 0, 123),
            UpdatedAt = new DateTimeOffset(2024, 2, 29, 20, 30, 15, 123, TimeSpan.FromHours(8)),
            Duration = TimeSpan.FromMilliseconds(1234),
            ExternalId = Guid.NewGuid(),
            Payload = [0, 1, 127, 255],
            SByteValue = sbyte.MinValue,
            ByteValue = byte.MaxValue,
            ShortValue = short.MinValue,
            UShortValue = ushort.MaxValue,
            IntValue = int.MinValue,
            UIntValue = uint.MaxValue,
            LongValue = long.MinValue,
            ULongValue = ulong.MaxValue,
            FloatValue = 1.5f,
            DoubleValue = -2.25d,
            StatusNumeric = SampleStatus.Active,
            StatusText = SampleStatus.Active
        };
        var nullable = NewRow(2, "nullable", 2.00m);
        nullable.FixedCode = "CD";
        nullable.StatusNumeric = SampleStatus.Pending;
        nullable.StatusText = SampleStatus.Pending;
        context.AddRange(sample, nullable);
        await Save(context, useAsync);

        Assert.True(sample.Active, "Expected the default Active value to be read back.");
        Assert.Equal(10, sample.Score, "Expected the default Score value to be read back.");
        Assert.True(
            sample.CreatedAt > new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Unspecified),
            "Expected the default CreatedAt value to be read back.");
        context.ChangeTracker.Clear();

        stage("read scalar round trips and nullable NULL values");
        var loaded = Assert.Single(
            await Read(context.Set<SampleRecord>().Where(row => row.Id == 1), useAsync));
        Assert.Equal(sample.Title, loaded.Title);
        Assert.Equal(ExpectedFixedCode("AB", context.Mode), loaded.FixedCode);
        Assert.Equal(1234.56m, loaded.Amount);
        Assert.Equal(ulong.MaxValue, loaded.Count);
        Assert.Equal(sample.ExternalId, loaded.ExternalId);
        Assert.Equal(sample.Day, loaded.Day);
        Assert.Equal(sample.Time, loaded.Time);
        Assert.Equal(sample.Duration, loaded.Duration);
        Assert.Equal(sbyte.MinValue, loaded.SByteValue);
        Assert.Equal(byte.MaxValue, loaded.ByteValue);
        Assert.Equal(short.MinValue, loaded.ShortValue);
        Assert.Equal(ushort.MaxValue, loaded.UShortValue);
        Assert.Equal(int.MinValue, loaded.IntValue);
        Assert.Equal(uint.MaxValue, loaded.UIntValue);
        Assert.Equal(long.MinValue, loaded.LongValue);
        Assert.Equal(ulong.MaxValue, loaded.ULongValue);
        Assert.Equal(1.5f, loaded.FloatValue);
        Assert.Equal(-2.25d, loaded.DoubleValue);
        Assert.Equal(SampleStatus.Active, loaded.StatusNumeric);
        Assert.Equal(SampleStatus.Active, loaded.StatusText);
        Assert.True(
            loaded.Payload is not null && loaded.Payload.SequenceEqual(sample.Payload!),
            "Expected binary payload round trip.");
        Assert.NotNull(loaded.UpdatedAt);
        Assert.Equal(TimeSpan.Zero, loaded.UpdatedAt!.Value.Offset);
        Assert.Equal(sample.UpdatedAt!.Value.UtcDateTime, loaded.UpdatedAt.Value.UtcDateTime);
        Assert.Equal(10, loaded.Score);
        Assert.True(loaded.Active);
        Assert.Equal(DateTimeKind.Unspecified, loaded.CreatedAt.Kind);
        Assert.Equal(sample.CreatedAt, loaded.CreatedAt);

        var empty = Assert.Single(
            await Read(context.Set<SampleRecord>().Where(row => row.Id == 2), useAsync));
        Assert.Equal(ExpectedFixedCode("CD", context.Mode), empty.FixedCode);
        Assert.Null(empty.UpdatedAt);
        Assert.Null(empty.Duration);
        Assert.Null(empty.ExternalId);
        Assert.Null(empty.Payload);
        Assert.Null(empty.SByteValue);
        Assert.Null(empty.ByteValue);
        Assert.Null(empty.ShortValue);
        Assert.Null(empty.UShortValue);
        Assert.Null(empty.IntValue);
        Assert.Null(empty.UIntValue);
        Assert.Null(empty.LongValue);
        Assert.Null(empty.ULongValue);
        Assert.Null(empty.FloatValue);
        Assert.Null(empty.DoubleValue);
        Assert.Equal(SampleStatus.Pending, empty.StatusNumeric);
        Assert.Equal(SampleStatus.Pending, empty.StatusText);
        Assert.Equal(10, empty.Score);
        Assert.True(empty.Active);
    }

    private static async Task LinqQueries(Context context, bool useAsync, Action<string> stage)
    {
        stage("filter, group, project and page in LINQ");
        await Seed(context, useAsync);
        var query = context.Set<SampleRecord>().Where(row => row.Title.StartsWith("al"));
        var group = Assert.Single(
            await Read(
                query.GroupBy(row => row.Workspace)
                    .Select(rows => new { Count = rows.Count(), Total = rows.Sum(row => row.Amount) }),
                useAsync));
        Assert.Equal((2, 20.00m), (group.Count, group.Total));
        Assert.Equal(
            "alpine",
            Assert.Single(await Read(query.OrderBy(row => row.Title).Skip(1).Take(1).Select(row => row.Title), useAsync)));

        var distinct = await Read(
            query.Select(row => row.Title).Distinct().OrderBy(title => title),
            useAsync);
        Assert.Equal(2, distinct.Count);
        Assert.Equal("alpha", distinct[0]);
        Assert.Equal("alpine", distinct[1]);

        var ids = new[] { 1, 3 };
        var selected = await Read(
            context.Set<SampleRecord>().Where(row => ids.Contains(row.Id)).OrderBy(row => row.Id).Select(row => row.Id),
            useAsync);
        Assert.Equal(2, selected.Count);
        Assert.Equal(1, selected[0]);
        Assert.Equal(3, selected[1]);

        var offsetOnly = await Read(
            context.Set<SampleRecord>().OrderBy(row => row.Id).Skip(3).Select(row => row.Id),
            useAsync);
        Assert.Equal(1, offsetOnly.Count);
        Assert.Equal(4, offsetOnly[0]);
        Assert.Empty(await Read(context.Set<SampleRecord>().OrderBy(row => row.Id).Skip(99).Take(5), useAsync));
    }

    private static async Task FiltersAndTracking(Context context, bool useAsync, Action<string> stage)
    {
        stage("apply the workspace filter, ignore it and reload with and without tracking");
        await Seed(context, useAsync);
        var source = context.Set<SampleRecord>();
        var noTracking = await Read(source.AsNoTracking(), useAsync);
        Assert.Equal(4, noTracking.Count);
        Assert.Empty(context.ChangeTracker.Entries());
        var all = await Read(source.IgnoreQueryFilters().AsNoTracking(), useAsync);
        Assert.Equal(5, all.Count);

        context.Workspace = 2;
        var other = Assert.Single(await Read(source, useAsync));
        Assert.Equal("other", other.Title);
        Assert.Single(context.ChangeTracker.Entries<SampleRecord>());
    }

    private static async Task QueryFunctions(Context context, bool useAsync, Action<string> stage)
    {
        stage("seed string, math and temporal function rows");
        context.AddRange(
            NewRow(1, "  Abc Def  ", 1.00m),
            NewRow(2, "Hello", 1.00m),
            NewRow(3, "abcABCxyz", 1.00m));
        var amounts = new[] { 2.5m, 3.5m, -2.5m, -3.5m };
        var counts = new[] { 4ul, 9ul, 4ul, 9ul };
        var createdAt = new DateTime(2024, 2, 29, 23, 30, 0, DateTimeKind.Unspecified);
        var updatedAt = new DateTimeOffset(2024, 2, 29, 23, 30, 15, TimeSpan.FromHours(8));
        for (var index = 0; index < amounts.Length; index++)
        {
            var entity = NewRow(10 + index, "row" + index, amounts[index]);
            entity.Count = counts[index];
            entity.CreatedAt = createdAt;
            entity.UpdatedAt = updatedAt;
            context.Add(entity);
        }

        await Save(context, useAsync);
        context.ChangeTracker.Clear();

        stage("evaluate bounded string translations");
        var partialRows = await Read(
            context.Set<SampleRecord>()
                .Where(row => row.Id <= 3)
                .OrderBy(row => row.Id)
                .Select(row => new
                {
                    row.Title,
                    Upper = row.Title.ToUpper(),
                    Lower = row.Title.ToLower(),
                    Index = row.Title.IndexOf("b"),
                    HasBc = row.Title.Contains("bc"),
                    Starts = row.Title.StartsWith("  A"),
                    Ends = row.Title.EndsWith("  "),
                    Length = row.Title.Length,
                    Empty = string.IsNullOrEmpty(row.Title)
                }),
            useAsync);
        Assert.Equal(3, partialRows.Count);
        Assert.Equal(
            ("  Abc Def  ", "  ABC DEF  ", "  abc def  ", 3, true, true, true, 11, false),
            (partialRows[0].Title, partialRows[0].Upper, partialRows[0].Lower, partialRows[0].Index,
                partialRows[0].HasBc, partialRows[0].Starts, partialRows[0].Ends, partialRows[0].Length, partialRows[0].Empty));
        Assert.Equal(
            ("Hello", "HELLO", "hello", -1, false, false, false, 5, false),
            (partialRows[1].Title, partialRows[1].Upper, partialRows[1].Lower, partialRows[1].Index,
                partialRows[1].HasBc, partialRows[1].Starts, partialRows[1].Ends, partialRows[1].Length, partialRows[1].Empty));
        Assert.Equal(
            ("abcABCxyz", "ABCABCXYZ", "abcabcxyz", 1, true, false, false, 9, false),
            (partialRows[2].Title, partialRows[2].Upper, partialRows[2].Lower, partialRows[2].Index,
                partialRows[2].HasBc, partialRows[2].Starts, partialRows[2].Ends, partialRows[2].Length, partialRows[2].Empty));

        if (context.Mode != Mode.Oracle)
        {
            stage("evaluate trim, substring and replace string translations");
            var fullRows = await Read(
                context.Set<SampleRecord>()
                    .Where(row => row.Id <= 3)
                    .OrderBy(row => row.Id)
                    .Select(row => new
                    {
                        Trimmed = row.Title.Trim(),
                        Left = row.Title.TrimStart(),
                        Right = row.Title.TrimEnd(),
                        Replaced = row.Title.Replace("l", "L"),
                        Sub1 = row.Title.Substring(1),
                        Sub2 = row.Title.Substring(1, 2)
                    }),
                useAsync);
            Assert.Equal(3, fullRows.Count);
            Assert.Equal(("Abc Def", "Abc Def  ", "  Abc Def", "  Abc Def  ", " Abc Def  ", " A"),
                (fullRows[0].Trimmed, fullRows[0].Left, fullRows[0].Right, fullRows[0].Replaced, fullRows[0].Sub1, fullRows[0].Sub2));
            Assert.Equal(("Hello", "Hello", "Hello", "HeLLo", "ello", "el"),
                (fullRows[1].Trimmed, fullRows[1].Left, fullRows[1].Right, fullRows[1].Replaced, fullRows[1].Sub1, fullRows[1].Sub2));
            Assert.Equal(("abcABCxyz", "abcABCxyz", "abcABCxyz", "abcABCxyz", "bcABCxyz", "bc"),
                (fullRows[2].Trimmed, fullRows[2].Left, fullRows[2].Right, fullRows[2].Replaced, fullRows[2].Sub1, fullRows[2].Sub2));
        }

        stage("evaluate decimal math translations");
        var mathRows = await Read(
            context.Set<SampleRecord>()
                .Where(row => row.Id >= 10)
                .OrderBy(row => row.Id)
                .Select(row => new
                {
                    Abs = Math.Abs(row.Amount),
                    Ceiling = Math.Ceiling(row.Amount),
                    Floor = Math.Floor(row.Amount),
                    Truncated = Math.Truncate(row.Amount),
                    Rounded = Math.Round(row.Amount),
                    RoundedFraction = Math.Round(row.Amount + 0.1m),
                    Sqrt = Math.Sqrt((double)row.Count),
                    Power = Math.Pow((double)row.Count, 2.0)
                }),
            useAsync);
        Assert.Equal(4, mathRows.Count);
        Assert.Equal(2.5m, mathRows[0].Abs);
        Assert.Equal(3.5m, mathRows[1].Abs);
        Assert.Equal(2.5m, mathRows[2].Abs);
        Assert.Equal(3.5m, mathRows[3].Abs);
        Assert.Equal(3.00m, mathRows[0].Ceiling);
        Assert.Equal(4.00m, mathRows[1].Ceiling);
        Assert.Equal(-2.00m, mathRows[2].Ceiling);
        Assert.Equal(-3.00m, mathRows[3].Ceiling);
        Assert.Equal(2.00m, mathRows[0].Floor);
        Assert.Equal(3.00m, mathRows[1].Floor);
        Assert.Equal(-3.00m, mathRows[2].Floor);
        Assert.Equal(-4.00m, mathRows[3].Floor);
        Assert.Equal(2.00m, mathRows[0].Truncated);
        Assert.Equal(3.00m, mathRows[1].Truncated);
        Assert.Equal(-2.00m, mathRows[2].Truncated);
        Assert.Equal(-3.00m, mathRows[3].Truncated);
        Assert.Equal(2.00m, mathRows[0].Rounded);
        Assert.Equal(4.00m, mathRows[1].Rounded);
        Assert.Equal(-2.00m, mathRows[2].Rounded);
        Assert.Equal(-4.00m, mathRows[3].Rounded);
        Assert.Equal(3.00m, mathRows[0].RoundedFraction);
        Assert.Equal(4.00m, mathRows[1].RoundedFraction);
        Assert.Equal(-2.00m, mathRows[2].RoundedFraction);
        Assert.Equal(-3.00m, mathRows[3].RoundedFraction);
        Assert.Equal(2.0, mathRows[0].Sqrt);
        Assert.Equal(3.0, mathRows[1].Sqrt);
        Assert.Equal(16.0, mathRows[0].Power);
        Assert.Equal(81.0, mathRows[1].Power);

        stage("evaluate temporal component and add translations");
        var temporalRows = await Read(
            context.Set<SampleRecord>()
                .Where(row => row.Id >= 10)
                .OrderBy(row => row.Id)
                .Select(row => new
                {
                    row.CreatedAt.Year,
                    row.CreatedAt.Month,
                    row.CreatedAt.Day,
                    row.CreatedAt.Hour,
                    row.CreatedAt.Minute,
                    row.CreatedAt.Second,
                    DayYear = row.Day.Year,
                    DayMonth = row.Day.Month,
                    DayDay = row.Day.Day,
                    TimeHour = row.Time.Hour,
                    TimeMinute = row.Time.Minute,
                    TimeSecond = row.Time.Second,
                    OffsetYear = row.UpdatedAt!.Value.Year,
                    OffsetMonth = row.UpdatedAt!.Value.Month,
                    OffsetDay = row.UpdatedAt!.Value.Day,
                    OffsetHour = row.UpdatedAt!.Value.Hour,
                    OffsetMinute = row.UpdatedAt!.Value.Minute,
                    OffsetSecond = row.UpdatedAt!.Value.Second
                }),
            useAsync);
        Assert.Equal(4, temporalRows.Count);
        foreach (var row in temporalRows)
        {
            Assert.Equal(2024, row.Year);
            Assert.Equal(2, row.Month);
            Assert.Equal(29, row.Day);
            Assert.Equal(23, row.Hour);
            Assert.Equal(30, row.Minute);
            Assert.Equal(0, row.Second);
            Assert.Equal(2024, row.DayYear);
            Assert.Equal(2, row.DayMonth);
            Assert.Equal(29, row.DayDay);
            Assert.Equal(23, row.TimeHour);
            Assert.Equal(30, row.TimeMinute);
            Assert.Equal(0, row.TimeSecond);
            Assert.Equal(2024, row.OffsetYear);
            Assert.Equal(2, row.OffsetMonth);
            Assert.Equal(29, row.OffsetDay);
            Assert.Equal(15, row.OffsetHour);
            Assert.Equal(30, row.OffsetMinute);
            Assert.Equal(15, row.OffsetSecond);
        }

        var addRows = await Read(
            context.Set<SampleRecord>()
                .Where(row => row.Id >= 10)
                .OrderBy(row => row.Id)
                .Select(row => new
                {
                    AddYears = row.CreatedAt.AddYears(1),
                    AddMonths = row.CreatedAt.AddMonths(1),
                    AddDays = row.CreatedAt.AddDays(1),
                    AddHours = row.CreatedAt.AddHours(2),
                    AddMinutes = row.CreatedAt.AddMinutes(-30),
                    AddSeconds = row.CreatedAt.AddSeconds(30),
                    DateAddYears = row.Day.AddYears(1),
                    DateAddMonths = row.Day.AddMonths(1),
                    DateAddDays = row.Day.AddDays(1),
                    TimeAddHours = row.Time.AddHours(2),
                    TimeAddMinutes = row.Time.AddMinutes(20),
                    OffsetAddHours = row.UpdatedAt!.Value.AddHours(2)
                }),
            useAsync);
        Assert.Equal(4, addRows.Count);
        foreach (var row in addRows)
        {
            Assert.Equal(new DateTime(2025, 2, 28, 23, 30, 0, DateTimeKind.Unspecified), row.AddYears);
            Assert.Equal(new DateTime(2024, 3, 29, 23, 30, 0, DateTimeKind.Unspecified), row.AddMonths);
            Assert.Equal(new DateTime(2024, 3, 1, 23, 30, 0, DateTimeKind.Unspecified), row.AddDays);
            Assert.Equal(new DateTime(2024, 3, 1, 1, 30, 0, DateTimeKind.Unspecified), row.AddHours);
            Assert.Equal(new DateTime(2024, 2, 29, 23, 0, 0, DateTimeKind.Unspecified), row.AddMinutes);
            Assert.Equal(new DateTime(2024, 2, 29, 23, 30, 30, DateTimeKind.Unspecified), row.AddSeconds);
            Assert.Equal(new DateOnly(2025, 2, 28), row.DateAddYears);
            Assert.Equal(new DateOnly(2024, 3, 29), row.DateAddMonths);
            Assert.Equal(new DateOnly(2024, 3, 1), row.DateAddDays);
            Assert.Equal(new TimeOnly(1, 30, 0), row.TimeAddHours);
            Assert.Equal(new TimeOnly(23, 50, 0), row.TimeAddMinutes);
            Assert.Equal(new DateTimeOffset(2024, 2, 29, 17, 30, 15, TimeSpan.Zero), row.OffsetAddHours);
        }
    }

    private static async Task RawSql(Context context, bool useAsync, Action<string> stage)
    {
        stage("bind a raw SQL parameter and compose a scalar query");
        var title = "quote' ? :p%_\\ 测试";
        context.Add(NewRow(1, title, 4.00m));
        await Save(context, useAsync);
        context.ChangeTracker.Clear();

        var table = context.Quote(context.Root + "R");
        var idColumn = context.Quote(nameof(SampleRecord.Id));
        var titleColumn = context.Quote(nameof(SampleRecord.Title));
        var valueColumn = context.Quote("Value");
#pragma warning disable EF1003 // Sample identifiers come from provider quoting helpers, not user input.
        var entitySql = $"SELECT * FROM {table} WHERE {titleColumn} = {{0}}";
        var scalarSql = $"SELECT {idColumn} AS {valueColumn} FROM {table} WHERE {titleColumn} = {{0}}";
        var updateSql = $"UPDATE {table} SET {titleColumn} = {{0}} WHERE {titleColumn} = {{1}}";
#pragma warning restore EF1003
        var loaded = Assert.Single(
            await Read(context.Set<SampleRecord>().FromSqlRaw(entitySql, title), useAsync));
        Assert.Equal(title, loaded.Title);
        Assert.Equal(
            1,
            Assert.Single(
                await Read(context.Database.SqlQueryRaw<int>(scalarSql, title).Where(value => value > 0), useAsync)));

        var updatedTitle = "updated's";
        var affected = useAsync
            ? await context.Database.ExecuteSqlRawAsync(updateSql, updatedTitle, title)
            : context.Database.ExecuteSqlRaw(updateSql, updatedTitle, title);
        Assert.Equal(1, affected);
        context.ChangeTracker.Clear();
        Assert.Equal(updatedTitle, Assert.Single(await Read(context.Set<SampleRecord>(), useAsync)).Title);
    }

    private static async Task BulkWrites(Context context, bool useAsync, Action<string> stage)
    {
        stage("execute set-based update and delete, then query their effects");
        await Seed(context, useAsync);
        var update = context.Set<SampleRecord>().Where(row => row.Id == 1);
        var updated = useAsync
            ? await update.ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Score, row => row.Score + 1))
            : update.ExecuteUpdate(setters => setters.SetProperty(row => row.Score, row => row.Score + 1));
        Assert.Equal(1, updated);
        Assert.Equal(11, Assert.Single(await Read(update.Select(row => row.Score), useAsync)));
        Assert.Null(context.Database.CurrentTransaction);

        var delete = context.Set<SampleRecord>().Where(row => row.Id == 2);
        Assert.Equal(1, useAsync ? await delete.ExecuteDeleteAsync() : delete.ExecuteDelete());
        Assert.Empty(await Read(delete, useAsync));
    }

    private static async Task Concurrency(Context context, bool useAsync, Action<string> stage)
    {
        stage("reject a tracked update with a stale concurrency token");
        context.Add(NewRow(1, "original", 1.00m));
        await Save(context, useAsync);
        context.ChangeTracker.Clear();
        var source = context.Set<SampleRecord>();
        var stale = Assert.Single(await Read(source, useAsync));
        var affected = useAsync
            ? await source.ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Version, 2))
            : source.ExecuteUpdate(setters => setters.SetProperty(row => row.Version, 2));
        Assert.Equal(1, affected);

        stale.Title = "stale change";
        try
        {
            await Save(context, useAsync);
            throw new CheckFailedException("Expected DbUpdateConcurrencyException.");
        }
        catch (DbUpdateConcurrencyException error)
        {
            Assert.Same(stale, Assert.Single(error.Entries).Entity);
        }

        context.ChangeTracker.Clear();
        var actual = Assert.Single(await Read(source, useAsync));
        Assert.Equal(("original", 2), (actual.Title, actual.Version));
    }

    private static async Task Savepoints(Context context, bool useAsync, Action<string> stage)
    {
        stage("commit one write and roll back another using a savepoint");
        await using (var transaction = useAsync
            ? await context.Database.BeginTransactionAsync()
            : context.Database.BeginTransaction())
        {
            context.Add(NewRow(1, "kept", 1.00m));
            await Save(context, useAsync);
            const string savepoint = "BEFORE_SECOND";
            if (useAsync)
            {
                await transaction.CreateSavepointAsync(savepoint);
            }
            else
            {
                transaction.CreateSavepoint(savepoint);
            }

            context.Add(NewRow(2, "discarded", 2.00m));
            await Save(context, useAsync);
            if (useAsync)
            {
                await transaction.RollbackToSavepointAsync(savepoint);
                await transaction.CommitAsync();
            }
            else
            {
                transaction.RollbackToSavepoint(savepoint);
                transaction.Commit();
            }
        }

        context.ChangeTracker.Clear();
        Assert.Equal("kept", Assert.Single(await Read(context.Set<SampleRecord>(), useAsync)).Title);
    }
}

public enum SampleStatus
{
    Pending,
    Active,
    Suspended
}

public sealed class SampleRecord
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string FixedCode { get; set; } = string.Empty;
    public int Workspace { get; set; }
    public bool Active { get; set; }
    public int Version { get; set; }
    public decimal Amount { get; set; }
    public int Score { get; set; }
    public ulong Count { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public DateOnly Day { get; set; }
    public TimeOnly Time { get; set; }
    public TimeSpan? Duration { get; set; }
    public Guid? ExternalId { get; set; }
    public byte[]? Payload { get; set; }
    public sbyte? SByteValue { get; set; }
    public byte? ByteValue { get; set; }
    public short? ShortValue { get; set; }
    public ushort? UShortValue { get; set; }
    public int? IntValue { get; set; }
    public uint? UIntValue { get; set; }
    public long? LongValue { get; set; }
    public ulong? ULongValue { get; set; }
    public float? FloatValue { get; set; }
    public double? DoubleValue { get; set; }
    public SampleStatus StatusNumeric { get; set; }
    public SampleStatus StatusText { get; set; }
}
