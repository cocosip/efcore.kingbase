namespace Kingbase.EntityFrameworkCore.FunctionalTests;

public sealed class Blog
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public int? AuthorId { get; set; }
    public Author? Author { get; set; }
    public List<Post> Posts { get; set; } = [];
}

public sealed class Post
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public int BlogId { get; set; }
    public Blog? Blog { get; set; }
}

public sealed class Author
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public List<Blog> Blogs { get; set; } = [];
}

public sealed class RelationalQueryContext : DbContext
{
    public RelationalQueryContext(DbContextOptions<RelationalQueryContext> options)
        : base(options)
    {
    }

    public DbSet<Blog> Blogs => Set<Blog>();
    public DbSet<Post> Posts => Set<Post>();
    public DbSet<Author> Authors => Set<Author>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Blog>(entity =>
        {
            entity.ToTable("Blogs");
            entity.Property(blog => blog.Title).HasMaxLength(200).IsRequired();
            entity.HasOne(blog => blog.Author).WithMany(author => author.Blogs).HasForeignKey(blog => blog.AuthorId);
        });
        modelBuilder.Entity<Post>(entity =>
        {
            entity.ToTable("Posts");
            entity.Property(post => post.Title).HasMaxLength(200).IsRequired();
            entity.HasOne(post => post.Blog).WithMany(blog => blog.Posts).HasForeignKey(post => post.BlogId);
        });
        modelBuilder.Entity<Author>(entity =>
        {
            entity.ToTable("Authors");
            entity.Property(author => author.Name).HasMaxLength(100).IsRequired();
        });
    }
}

public sealed class RelationalQueryTests
{
    private const string ConnectionString =
        "Host=does-not-exist.invalid;Port=1;Database=test;Username=test;SSL Mode=Disable;Pooling=false";

    public static IEnumerable<object[]> Modes()
    {
        yield return new object[] { KingbaseCompatibilityMode.PostgreSql };
        yield return new object[] { KingbaseCompatibilityMode.Oracle };
        yield return new object[] { KingbaseCompatibilityMode.MySql };
        yield return new object[] { KingbaseCompatibilityMode.SqlServer };
    }

    private static RelationalQueryContext Create(KingbaseCompatibilityMode mode)
        => new(new DbContextOptionsBuilder<RelationalQueryContext>()
            .UseKingbase(ConnectionString, mode)
            .Options);

    private static string QuotedBlogs(KingbaseCompatibilityMode mode)
        => mode switch
        {
            KingbaseCompatibilityMode.PostgreSql or KingbaseCompatibilityMode.Oracle => "\"Blogs\"",
            KingbaseCompatibilityMode.MySql => "`Blogs`",
            KingbaseCompatibilityMode.SqlServer => "[Blogs]",
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };

    [Theory]
    [MemberData(nameof(Modes))]
    public void Joins_include_correlated_predicates_grouping_and_set_operations_translate(
        KingbaseCompatibilityMode mode)
    {
        using var context = Create(mode);

        var joined = context.Blogs
            .Where(blog => blog.Posts.Any(post => post.Title.Contains("x"))
                && blog.Posts.All(post => post.Id > 0)
                && blog.Author != null
                && blog.Author.Name != "")
            .Include(blog => blog.Author)
            .Include(blog => blog.Posts)
            .OrderBy(blog => blog.Id)
            .Skip(1)
            .Take(5)
            .ToQueryString();
        Assert.Contains("JOIN", joined, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("EXISTS", joined, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ORDER BY", joined, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(QuotedBlogs(mode), joined, StringComparison.Ordinal);

        var grouped = context.Posts
            .GroupBy(post => post.BlogId)
            .Select(group => new
            {
                group.Key,
                Count = group.Count(),
                MaxId = group.Max(post => post.Id),
                Total = group.Sum(post => post.Id)
            })
            .OrderBy(row => row.Key)
            .ToQueryString();
        Assert.Contains("GROUP BY", grouped, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("COUNT(*)", grouped, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("MAX(", grouped, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("SUM(", grouped, StringComparison.OrdinalIgnoreCase);

        var union = context.Authors
            .Select(author => author.Name)
            .Union(context.Blogs.Select(blog => blog.Title))
            .OrderBy(name => name)
            .ToQueryString();
        Assert.Contains("UNION", union, StringComparison.OrdinalIgnoreCase);

        var distinct = context.Blogs.Select(blog => blog.Title).Distinct().ToQueryString();
        Assert.Contains("DISTINCT", distinct, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Split_queries_and_query_tags_emit_expected_sql_without_connecting(
        KingbaseCompatibilityMode mode)
    {
        using var context = Create(mode);

        var split = context.Blogs
            .Include(blog => blog.Posts)
            .AsSplitQuery()
            .TagWith("kingbase-query-tag")
            .Where(blog => blog.Id > 0)
            .ToQueryString();
        Assert.Contains("kingbase-query-tag", split, StringComparison.Ordinal);
        Assert.Contains("SELECT", split, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(QuotedBlogs(mode), split, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Raw_sql_query_composition_keeps_primitives_parameterized(KingbaseCompatibilityMode mode)
    {
        using var context = Create(mode);
        var expectedId = 7;
        FormattableString rawSql = mode switch
        {
            KingbaseCompatibilityMode.PostgreSql or KingbaseCompatibilityMode.Oracle =>
                $"SELECT * FROM \"Blogs\" WHERE \"Id\" = {expectedId}",
            KingbaseCompatibilityMode.MySql =>
                $"SELECT * FROM `Blogs` WHERE `Id` = {expectedId}",
            KingbaseCompatibilityMode.SqlServer =>
                $"SELECT * FROM [Blogs] WHERE [Id] = {expectedId}",
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };

        var sql = context.Blogs
            .FromSql(rawSql)
            .Where(blog => blog.Title.StartsWith("a"))
            .OrderBy(blog => blog.Id)
            .ToQueryString();

        Assert.Contains("@p0", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("= 7", sql, StringComparison.Ordinal);
        Assert.Contains("WHERE", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(QuotedBlogs(mode), sql, StringComparison.Ordinal);
    }
}
