using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Xunit;

namespace Kingbase.EntityFrameworkCore.LiveTests;

public sealed class LiveQueryEdgeTests
{
    public static IEnumerable<object[]> Modes()
    {
        yield return [KingbaseCompatibilityMode.PostgreSql];
        yield return [KingbaseCompatibilityMode.Oracle];
        yield return [KingbaseCompatibilityMode.MySql];
        yield return [KingbaseCompatibilityMode.SqlServer];
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Primitive_null_semantics_filters_compiled_query_and_translation_errors(KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var (context, tableName) = LiveTestSupport.CreateContext(mode);
        await using var _ = context;
        await context.CreateAsync();
        try
        {
            var alpha = NewLiveEntity("alpha", Guid.NewGuid());
            alpha.Code = null;
            alpha.Amount = 10m;
            var beta = NewLiveEntity("beta", Guid.NewGuid());
            beta.Code = "x";
            beta.Amount = 0m;
            beta.Active = false;
            var gamma = NewLiveEntity("gamma", Guid.NewGuid());
            gamma.Code = null;
            gamma.Amount = -5m;
            context.Entities.AddRange(alpha, beta, gamma);
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var nullCodeNames = await context.Entities
                .Where(entity => entity.Code == null)
                .OrderBy(entity => entity.Name)
                .Select(entity => entity.Name)
                .ToListAsync();
            Assert.Equal(["alpha", "gamma"], nullCodeNames);
            var nonNullCodeNames = await context.Entities
                .Where(entity => entity.Code != null)
                .Select(entity => entity.Name)
                .ToListAsync();
            Assert.Equal(["beta"], nonNullCodeNames);
            var projection = await context.Entities
                .OrderBy(entity => entity.Name)
                .Select(entity => new
                {
                    entity.Name,
                    Flag = entity.Code == null ? "none" : "some",
                    Coalesced = entity.Code ?? "fallback"
                })
                .ToListAsync();
            Assert.Equal(["none", "some", "none"], projection.Select(item => item.Flag));
            var storedCode = mode == KingbaseCompatibilityMode.MySql ? "x" : "x".PadRight(10);
            Assert.Equal(["fallback", storedCode, "fallback"], projection.Select(item => item.Coalesced));

            var constantSql = context.Entities.Where(entity => entity.Code == null).ToQueryString();
            Assert.Contains("IS NULL", constantSql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("= NULL", constantSql, StringComparison.OrdinalIgnoreCase);
            string? nullParameter = null;
            var parameterSql = context.Entities.Where(entity => entity.Code == nullParameter).ToQueryString();
            Assert.DoesNotContain("= NULL", parameterSql, StringComparison.OrdinalIgnoreCase);
            var compiled = EF.CompileQuery((LiveContext queryContext, string name)
                => queryContext.Entities.AsNoTracking().Where(entity => entity.Name == name));
            Assert.Single(compiled(context, "alpha"));

            await using (var filtered = new LiveContext(
                new DbContextOptionsBuilder<LiveContext>()
                    .UseKingbase(settings.ConnectionString, mode)
                    .EnableKingbaseSchemaManagement(settings.Schema)
                    .ReplaceService<IModelCacheKeyFactory, LiveModelCacheKeyFactory>()
                    .IgnoreManyServiceProvidersWarning()
                    .Options,
                tableName,
                settings.Schema,
                mode,
                applyFilter: true))
            {
                var hidden = NewLiveEntity("hidden", Guid.NewGuid());
                context.Entities.Add(hidden);
                await context.SaveChangesAsync();
                Assert.Equal(
                    ["alpha", "beta", "gamma"],
                    await filtered.Entities.OrderBy(entity => entity.Name).Select(entity => entity.Name).ToListAsync());
                Assert.Equal(
                    ["alpha", "beta", "gamma", "hidden"],
                    await filtered.Entities.IgnoreQueryFilters().OrderBy(entity => entity.Name)
                        .Select(entity => entity.Name).ToListAsync());
            }

            var translation = await Assert.ThrowsAsync<InvalidOperationException>(
                () => context.Entities.Where(entity => entity.Name.Normalize() == "alpha").ToListAsync());
            Assert.Contains("translate", translation.ToString(), StringComparison.OrdinalIgnoreCase);
            Assert.Equal(4, await context.Entities.CountAsync());
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Relationship_joins_aggregates_set_operations_and_paging_edges(KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var options = new DbContextOptionsBuilder<LiveRelationsContext>()
            .UseKingbase(settings.ConnectionString, mode)
            .EnableKingbaseSchemaManagement(settings.Schema)
            .ReplaceService<IModelCacheKeyFactory, LiveRelationsModelCacheKeyFactory>()
            .IgnoreManyServiceProvidersWarning()
            .Options;
        await using var context = new LiveRelationsContext(
            options,
            "QA_" + suffix,
            "QB_" + suffix,
            "QC_" + suffix,
            settings.Schema,
            mode);
        await context.CreateAsync();
        try
        {
            context.Authors.AddRange(
                new RelAuthor
                {
                    Name = "Author One",
                    Books =
                    [
                        new RelBook
                        {
                            Title = "Alpha",
                            Price = 10m,
                            Tags = [new RelTag { Label = "t1" }, new RelTag { Label = "t2" }]
                        },
                        new RelBook
                        {
                            Title = "Beta",
                            Price = 25m,
                            Tags = [new RelTag { Label = "blocked" }]
                        }
                    ]
                },
                new RelAuthor
                {
                    Name = "Author Two",
                    Books =
                    [
                        new RelBook
                        {
                            Title = "Gamma",
                            Price = 30m,
                            Tags = [new RelTag { Label = "t3" }]
                        }
                    ]
                },
                new RelAuthor { Name = "Author Three" });
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var inner = await context.Authors
                .Join(context.Books, author => author.Id, book => book.AuthorId, (author, book) => new { author.Name, book.Title })
                .OrderBy(item => item.Title)
                .Select(item => item.Name + ":" + item.Title)
                .ToListAsync();
            Assert.Equal(["Author One:Alpha", "Author One:Beta", "Author Two:Gamma"], inner);

            var left = await context.Authors
                .GroupJoin(context.Books, author => author.Id, book => book.AuthorId, (author, books) => new { author, books })
                .SelectMany(pair => pair.books.DefaultIfEmpty(), (pair, book) => new
                {
                    pair.author.Name,
                    Title = book == null ? null : book.Title
                })
                .OrderBy(item => item.Name)
                .ThenBy(item => item.Title)
                .ToListAsync();
            Assert.Equal(
                ["Author One:Alpha", "Author One:Beta", "Author Three:", "Author Two:Gamma"],
                left.Select(item => item.Name + ":" + (item.Title ?? string.Empty)).OrderBy(item => item));

            var crossCount = await context.Authors
                .SelectMany(author => context.Books, (author, book) => new { author.Id, BookId = book.Id })
                .CountAsync();
            Assert.Equal(9, crossCount);

            var summaries = await context.Authors
                .OrderBy(author => author.Name)
                .Select(author => new
                {
                    author.Name,
                    Count = author.Books.Count(),
                    Total = author.Books.Sum(book => (decimal?)book.Price),
                    HasExpensive = author.Books.Any(book => book.Price > 20m),
                    AllHaveTags = author.Books.All(book => book.Tags.Any())
                })
                .ToListAsync();
            Assert.Equal(["Author One", "Author Three", "Author Two"], summaries.Select(item => item.Name));
            Assert.Equal([2, 0, 1], summaries.Select(item => item.Count));
            Assert.Equal(35m, summaries[0].Total);
            Assert.Equal(0m, summaries[1].Total);
            Assert.Equal(30m, summaries[2].Total);
            Assert.Equal([true, false, true], summaries.Select(item => item.HasExpensive));
            Assert.True(summaries.All(item => item.AllHaveTags));

            var groups = await context.Books
                .GroupBy(book => book.AuthorId)
                .Select(group => new
                {
                    group.Key,
                    Count = group.Count(),
                    Sum = group.Sum(book => book.Price),
                    Min = group.Min(book => book.Price),
                    Max = group.Max(book => book.Price),
                    Average = group.Average(book => book.Price)
                })
                .OrderBy(group => group.Count)
                .ToListAsync();
            Assert.Equal([1, 2], groups.Select(group => group.Count));
            Assert.Equal(30m, groups[0].Sum);
            Assert.Equal(35m, groups[1].Sum);
            Assert.Equal(10m, groups[1].Min);
            Assert.Equal(25m, groups[1].Max);
            Assert.Equal(17.5m, groups[1].Average);

            var expensive = context.Books.Where(book => book.Price >= 25m).Select(book => book.Title);
            var affordable = context.Books.Where(book => book.Price < 30m).Select(book => book.Title);
            Assert.Equal(["Alpha", "Beta", "Gamma"], await expensive.Union(affordable).OrderBy(title => title).ToListAsync());
            Assert.Equal(["Gamma"], await expensive.Except(affordable).OrderBy(title => title).ToListAsync());
            Assert.Equal(["Beta"], await expensive.Intersect(affordable).OrderBy(title => title).ToListAsync());
            Assert.Equal(["Alpha", "Beta", "Gamma"], await expensive.Concat(affordable).Distinct().OrderBy(title => title).ToListAsync());

            Assert.Equal(
                ["Gamma", "Beta", "Alpha"],
                await context.Books.OrderByDescending(book => book.Price).ThenBy(book => book.Title)
                    .Select(book => book.Title).ToListAsync());
            Assert.Equal(
                "Beta",
                await context.Books.OrderBy(book => book.Price).Skip(1).Take(1).Select(book => book.Title).SingleAsync());
            Assert.Equal(
                ["Beta", "Gamma"],
                await context.Books.OrderBy(book => book.Price).Skip(1).Select(book => book.Title).ToListAsync());
            Assert.Empty(await context.Books.OrderBy(book => book.Price).Skip(100).Take(5).ToListAsync());
            Assert.Empty(await context.Books.OrderBy(book => book.Price).Take(0).ToListAsync());
            Assert.Equal(
                "Gamma",
                await context.Books.OrderBy(book => book.Price).Skip(2).Take(10)
                    .Select(book => book.Title).SingleAsync());
            Assert.Equal(
                ["Gamma", "Beta", "Alpha"],
                await context.Books.Where(book => book.Price >= 10m).OrderByDescending(book => book.Price)
                    .Skip(0).Take(10).Select(book => book.Title).ToListAsync());
            Assert.Equal(
                ["Author One", "Author Three", "Author Two"],
                await context.Authors.Select(author => author.Name).Distinct().OrderBy(name => name).ToListAsync());

            var tagProjection = await context.Books
                .Where(book => book.Price >= 25m)
                .OrderBy(book => book.Title)
                .Select(book => new
                {
                    book.Title,
                    Labels = book.Tags.OrderBy(tag => tag.Label).Select(tag => tag.Label).ToList()
                })
                .ToListAsync();
            Assert.Equal(["Beta", "Gamma"], tagProjection.Select(item => item.Title));
            Assert.Equal(["blocked"], tagProjection[0].Labels);
            Assert.Equal(["t3"], tagProjection[1].Labels);
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Raw_sql_parameterization_composition_and_collection_contains_edges(KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var (context, tableName) = LiveTestSupport.CreateContext(mode);
        await using var _ = context;
        await context.CreateAsync();
        try
        {
            var firstUid = Guid.NewGuid();
            var secondUid = Guid.NewGuid();
            var thirdUid = Guid.NewGuid();
            var firstOffset = new DateTimeOffset(2024, 1, 1, 12, 0, 0, TimeSpan.FromHours(8));
            var secondOffset = new DateTimeOffset(2024, 1, 2, 12, 0, 0, TimeSpan.FromHours(8));
            var thirdOffset = new DateTimeOffset(2024, 1, 3, 12, 0, 0, TimeSpan.FromHours(8));
            var first = NewLiveEntity("alpha", firstUid);
            first.Code = null;
            first.Amount = 1.00m;
            first.CreatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);
            first.UpdatedAt = firstOffset;
            first.Day = new DateOnly(2024, 1, 1);
            first.StatusNumeric = LiveStatus.Active;
            var second = NewLiveEntity("beta", secondUid);
            second.Code = "code-b";
            second.Amount = 2.00m;
            second.Active = false;
            second.CreatedAt = new DateTime(2024, 1, 2, 0, 0, 0, DateTimeKind.Unspecified);
            second.UpdatedAt = secondOffset;
            second.Day = new DateOnly(2024, 1, 2);
            second.StatusNumeric = LiveStatus.Suspended;
            var third = NewLiveEntity("gamma", thirdUid);
            third.Code = null;
            third.Amount = 3.00m;
            third.CreatedAt = new DateTime(2024, 1, 3, 0, 0, 0, DateTimeKind.Unspecified);
            third.UpdatedAt = thirdOffset;
            third.Day = new DateOnly(2024, 1, 3);
            third.StatusNumeric = LiveStatus.Pending;
            context.Entities.AddRange(first, second, third);
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var table = QuoteTable(mode, settings.Schema, tableName);
            var nameColumn = Quote(mode, "Name");
            var amountColumn = Quote(mode, "Amount");
            var valueAlias = Quote(mode, "Value");
            var byName = FormattableStringFactory.Create(
                "SELECT * FROM " + table + " WHERE " + nameColumn + " = {0}",
                "beta");
            var beta = await context.Entities.FromSql(byName).AsNoTracking().SingleAsync();
            Assert.Equal("beta", beta.Name);
            Assert.Equal(2.00m, beta.Amount);

            var injection = FormattableStringFactory.Create(
                "SELECT * FROM " + table + " WHERE " + nameColumn + " = {0}",
                "beta' OR 1=1 --");
            Assert.Empty(await context.Entities.FromSql(injection).AsNoTracking().ToListAsync());

            var composed = await context.Entities
                .FromSql(FormattableStringFactory.Create(
                    "SELECT * FROM " + table + " WHERE " + nameColumn + " = {0}",
                    "alpha"))
                .Where(entity => entity.Active)
                .OrderBy(entity => entity.Name)
                .Select(entity => entity.Name)
                .ToListAsync();
            Assert.Equal(["alpha"], composed);

            var scalar = FormattableStringFactory.Create(
                "SELECT " + amountColumn + " AS " + valueAlias + " FROM " + table
                + " WHERE " + nameColumn + " = {0}",
                "beta");
            Assert.Equal(2.00m, await context.Database.SqlQuery<decimal>(scalar).SingleAsync());

            var injectDelete = FormattableStringFactory.Create(
                "DELETE FROM " + table + " WHERE " + nameColumn + " = {0}",
                "gamma' OR 1=1 --");
            Assert.Equal(0, await context.Database.ExecuteSqlInterpolatedAsync(injectDelete));
            Assert.Equal(3, await context.Entities.CountAsync());
            var deleteGamma = FormattableStringFactory.Create(
                "DELETE FROM " + table + " WHERE " + nameColumn + " = {0}",
                "gamma");
            Assert.Equal(1, await context.Database.ExecuteSqlInterpolatedAsync(deleteGamma));
            Assert.Equal(2, await context.Entities.CountAsync());

            var missingTable = QuoteTable(mode, settings.Schema, tableName + "_missing");
#pragma warning disable EF1003 // Table identifier is test-generated and provider-quoted; no user input is concatenated.
            var error = await Assert.ThrowsAnyAsync<Exception>(
                () => context.Database.ExecuteSqlRawAsync("SELECT * FROM " + missingTable));
#pragma warning restore EF1003
            Assert.True(
                Contains<KingbaseConnector.KingbaseException>(error),
                $"Expected a Kingbase driver error, got: {error}");
            Assert.Equal(2, await context.Entities.CountAsync());

            var ids = new[] { first.Id, second.Id };
            var containsSql = context.Entities.Where(entity => ids.Contains(entity.Id)).ToQueryString();
            Assert.Contains(" IN (", containsSql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("ARRAY", containsSql, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(
                ["alpha", "beta"],
                await context.Entities.Where(entity => ids.Contains(entity.Id)).OrderBy(entity => entity.Name)
                    .Select(entity => entity.Name).ToListAsync());
            Assert.Empty(await context.Entities.Where(entity => Array.Empty<int>().Contains(entity.Id)).ToListAsync());
            Assert.Equal(
                ["alpha", "beta"],
                await context.Entities.Where(entity => new[] { first.Id, first.Id, second.Id }.Contains(entity.Id))
                    .OrderBy(entity => entity.Name).Select(entity => entity.Name).ToListAsync());

            string[] codes = ["code-b", "missing"];
            Assert.Equal(
                ["beta"],
                await context.Entities.Where(entity => codes.Contains(entity.Code!)).Select(entity => entity.Name).ToListAsync());
            Guid[] guids = [firstUid, secondUid];
            Assert.Equal(
                ["alpha", "beta"],
                await context.Entities.Where(entity => guids.Contains(entity.Uid)).OrderBy(entity => entity.Name)
                    .Select(entity => entity.Name).ToListAsync());
            DateOnly[] days = [new DateOnly(2024, 1, 1), new DateOnly(2024, 1, 2)];
            Assert.Equal(
                ["alpha", "beta"],
                await context.Entities.Where(entity => days.Contains(entity.Day)).OrderBy(entity => entity.Name)
                    .Select(entity => entity.Name).ToListAsync());
            decimal[] amounts = [1.00m, 2.00m];
            Assert.Equal(
                ["alpha", "beta"],
                await context.Entities.Where(entity => amounts.Contains(entity.Amount)).OrderBy(entity => entity.Name)
                    .Select(entity => entity.Name).ToListAsync());
            DateTime[] created = [first.CreatedAt, second.CreatedAt];
            Assert.Equal(
                ["alpha", "beta"],
                await context.Entities.Where(entity => created.Contains(entity.CreatedAt)).OrderBy(entity => entity.Name)
                    .Select(entity => entity.Name).ToListAsync());
            DateTimeOffset[] offsets = [firstOffset, thirdOffset];
            Assert.Equal(
                "alpha",
                await context.Entities.Where(entity => offsets.Contains(entity.UpdatedAt!.Value))
                    .Select(entity => entity.Name).SingleAsync());
            LiveStatus[] statuses = [LiveStatus.Active, LiveStatus.Suspended];
            Assert.Equal(
                ["alpha", "beta"],
                await context.Entities.Where(entity => statuses.Contains(entity.StatusNumeric)).OrderBy(entity => entity.Name)
                    .Select(entity => entity.Name).ToListAsync());

            var forced = await Assert.ThrowsAsync<InvalidOperationException>(
                () => context.Entities.Where(entity => EF.Parameter(ids).Contains(entity.Id)).ToListAsync());
            Assert.Contains("translate", forced.ToString(), StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    private static LiveEntity NewLiveEntity(string name, Guid uid)
        => new()
        {
            Name = name,
            Active = true,
            Amount = 1.00m,
            CreatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Unspecified),
            UpdatedAt = new DateTimeOffset(2024, 1, 1, 12, 0, 0, TimeSpan.FromHours(8)),
            Uid = uid,
            Payload = [1, 2, 3],
            Count = 1,
            Day = new DateOnly(2024, 1, 1),
            Time = new TimeOnly(1, 1, 1),
            Duration = TimeSpan.FromSeconds(1),
            Version = 1,
            StatusNumeric = LiveStatus.Active,
            StatusText = LiveStatus.Active
        };

    private static string Quote(KingbaseCompatibilityMode mode, string identifier)
        => mode switch
        {
            KingbaseCompatibilityMode.PostgreSql or KingbaseCompatibilityMode.Oracle => "\"" + identifier + "\"",
            KingbaseCompatibilityMode.MySql => "`" + identifier + "`",
            KingbaseCompatibilityMode.SqlServer => "[" + identifier + "]",
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };

    private static string QuoteTable(KingbaseCompatibilityMode mode, string schema, string table)
        => Quote(mode, schema) + "." + Quote(mode, table);

    private static bool Contains<TExpected>(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is TExpected)
            {
                return true;
            }
        }

        return false;
    }
}
