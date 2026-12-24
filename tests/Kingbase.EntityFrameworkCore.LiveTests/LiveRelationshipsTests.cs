using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using KingbaseConnector;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Xunit;

namespace Kingbase.EntityFrameworkCore.LiveTests;

public sealed class RelAuthor
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public List<RelBook> Books { get; set; } = [];
}

public sealed class RelBook
{
    public int Id { get; set; }
    public int AuthorId { get; set; }
    public RelAuthor Author { get; set; } = null!;
    public string Title { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public List<RelTag> Tags { get; set; } = [];
}

public sealed class RelTag
{
    public int Id { get; set; }
    public int BookId { get; set; }
    public RelBook Book { get; set; } = null!;
    public string Label { get; set; } = string.Empty;
}

public sealed class LiveRelationsContext : DbContext
{
    private readonly string _schema;
    private readonly KingbaseCompatibilityMode _mode;

    public LiveRelationsContext(
        DbContextOptions<LiveRelationsContext> options,
        string authorTable,
        string bookTable,
        string tagTable,
        string schema,
        KingbaseCompatibilityMode mode)
        : base(options)
    {
        AuthorTable = authorTable;
        BookTable = bookTable;
        TagTable = tagTable;
        _schema = schema;
        _mode = mode;
    }

    public DbSet<RelAuthor> Authors => Set<RelAuthor>();
    public DbSet<RelBook> Books => Set<RelBook>();
    public DbSet<RelTag> Tags => Set<RelTag>();
    public string AuthorTable { get; }
    public string BookTable { get; }
    public string TagTable { get; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<RelAuthor>(entity =>
        {
            entity.ToTable(AuthorTable);
            entity.HasKey(author => author.Id);
            entity.Property(author => author.Id).ValueGeneratedOnAdd();
            entity.Property(author => author.Name).HasMaxLength(100).IsRequired();
        });
        modelBuilder.Entity<RelBook>(entity =>
        {
            entity.ToTable(BookTable);
            entity.HasKey(book => book.Id);
            entity.Property(book => book.Id).ValueGeneratedOnAdd();
            entity.Property(book => book.Title).HasMaxLength(100).IsRequired();
            entity.Property(book => book.Price).HasPrecision(18, 2);
            entity.HasOne(book => book.Author)
                .WithMany(author => author.Books)
                .HasForeignKey(book => book.AuthorId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<RelTag>(entity =>
        {
            entity.ToTable(TagTable);
            entity.HasKey(tag => tag.Id);
            entity.Property(tag => tag.Id).ValueGeneratedOnAdd();
            entity.Property(tag => tag.Label).HasMaxLength(100).IsRequired();
            entity.HasOne(tag => tag.Book)
                .WithMany(book => book.Tags)
                .HasForeignKey(tag => tag.BookId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }

    public async Task CreateAsync()
    {
        if (!await Database.EnsureCreatedAsync())
        {
            throw new InvalidOperationException("EnsureCreated did not create the unique live-test tables.");
        }
    }

    public async Task CleanupAsync()
    {
        foreach (var table in new[] { TagTable, BookTable, AuthorTable })
        {
            var quoted = _mode switch
            {
                KingbaseCompatibilityMode.PostgreSql or KingbaseCompatibilityMode.Oracle =>
                    $"\"{_schema.Replace("\"", "\"\"")}\".\"{table.Replace("\"", "\"\"")}\"",
                KingbaseCompatibilityMode.MySql =>
                    $"`{_schema.Replace("`", "``")}`.`{table.Replace("`", "``")}`",
                KingbaseCompatibilityMode.SqlServer =>
                    $"[{_schema.Replace("]", "]]")}].[{table.Replace("]", "]]")}]",
                _ => throw new ArgumentOutOfRangeException()
            };
            try
            {
#pragma warning disable EF1003 // Generated identifiers are provider-quoted; no user input is used.
                await Database.ExecuteSqlRawAsync("DROP TABLE " + quoted);
#pragma warning restore EF1003
            }
            catch
            {
                // Cleanup is best-effort after an assertion; these unique tables belong only to this run.
            }
        }
    }
}

public sealed class LiveRelationsModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime)
        => context is LiveRelationsContext relations
            ? (context.GetType(), relations.AuthorTable, relations.BookTable, relations.TagTable, designTime)
            : (context.GetType(), designTime);
}

public sealed class LiveRelationshipsTests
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
    public async Task Include_then_include_tracking_identity_and_filtered_queries(KingbaseCompatibilityMode mode)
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
            options, "RA_" + suffix, "RB_" + suffix, "RC_" + suffix, settings.Schema, mode);
        await context.CreateAsync();
        try
        {
            var ada = new RelAuthor
            {
                Name = "Ada",
                Books =
                [
                    new RelBook
                    {
                        Title = "One",
                        Price = 10m,
                        Tags =
                        [
                            new RelTag { Label = "classic" },
                            new RelTag { Label = "favorite" }
                        ]
                    },
                    new RelBook { Title = "Two", Price = 20m }
                ]
            };
            var bob = new RelAuthor
            {
                Name = "Bob",
                Books = [new RelBook { Title = "Three", Price = 30m }]
            };
            context.Authors.AddRange(ada, bob);
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var loaded = await context.Authors
                .Include(author => author.Books)
                .ThenInclude(book => book.Tags)
                .OrderBy(author => author.Name)
                .ToListAsync();
            Assert.Equal(2, loaded.Count);
            var adaLoaded = loaded[0];
            var bobLoaded = loaded[1];
            Assert.Equal(new[] { "One", "Two" }, adaLoaded.Books.Select(book => book.Title).OrderBy(title => title));
            var one = adaLoaded.Books.Single(book => book.Title == "One");
            Assert.Equal(new[] { "classic", "favorite" }, one.Tags.Select(tag => tag.Label).OrderBy(label => label));
            Assert.Same(adaLoaded, one.Author);
            Assert.Single(bobLoaded.Books);

            var again = await context.Authors
                .Include(author => author.Books)
                .ThenInclude(book => book.Tags)
                .SingleAsync(author => author.Name == "Ada");
            Assert.Same(adaLoaded, again);
            Assert.Equal(2, adaLoaded.Books.Count);
            Assert.Equal(2, one.Tags.Count);

            context.ChangeTracker.Clear();
            var noTracking = await context.Authors
                .AsNoTracking()
                .Include(author => author.Books)
                .ThenInclude(book => book.Tags)
                .OrderBy(author => author.Name)
                .ToListAsync();
            Assert.Empty(context.ChangeTracker.Entries());
            Assert.Equal(2, noTracking[0].Books.Count);
            Assert.Equal(2, noTracking[0].Books.Single(book => book.Title == "One").Tags.Count);

            var filtered = await context.Authors
                .AsNoTracking()
                .Include(author => author.Books.Where(book => book.Price >= 20m))
                .OrderBy(author => author.Name)
                .ToListAsync();
            Assert.Equal(new[] { "Two" }, filtered[0].Books.Select(book => book.Title));
            Assert.Equal(new[] { "Three" }, filtered[1].Books.Select(book => book.Title));

            context.ChangeTracker.Clear();
            var withAuthor = await context.Books
                .Include(book => book.Author)
                .ThenInclude(author => author.Books)
                .SingleAsync(book => book.Title == "Three");
            Assert.Equal("Bob", withAuthor.Author.Name);
            Assert.Single(withAuthor.Author.Books);
            Assert.Same(withAuthor, withAuthor.Author.Books[0]);
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Split_query_with_collection_include_executes_like_single_query(KingbaseCompatibilityMode mode)
    {
        var context = CreateContext(mode);
        await using var _ = context;
        await context.CreateAsync();
        try
        {
            var author = new RelAuthor
            {
                Name = "Ada",
                Books =
                [
                    new RelBook { Title = "One", Price = 10m },
                    new RelBook { Title = "Two", Price = 20m }
                ]
            };
            context.Authors.Add(author);
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var split = await context.Authors
                .AsNoTracking()
                .Include(value => value.Books)
                .AsSplitQuery()
                .ToListAsync();

            Assert.Single(split);
            Assert.Equal(new[] { "One", "Two" }, split[0].Books.Select(book => book.Title).OrderBy(title => title));

            context.ChangeTracker.Clear();
            var splitSync = context.Authors
                .AsNoTracking()
                .Include(value => value.Books)
                .AsSplitQuery()
                .ToList();

            Assert.Single(splitSync);
            Assert.Equal(new[] { "One", "Two" }, splitSync[0].Books.Select(book => book.Title).OrderBy(title => title));
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    private static LiveRelationsContext CreateContext(KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var options = new DbContextOptionsBuilder<LiveRelationsContext>()
            .UseKingbase(settings.ConnectionString, mode)
            .EnableKingbaseSchemaManagement(settings.Schema)
            .ReplaceService<IModelCacheKeyFactory, LiveRelationsModelCacheKeyFactory>()
            .IgnoreManyServiceProvidersWarning()
            .Options;
        return new LiveRelationsContext(
            options, "RA_" + suffix, "RB_" + suffix, "RC_" + suffix, settings.Schema, mode);
    }
}
