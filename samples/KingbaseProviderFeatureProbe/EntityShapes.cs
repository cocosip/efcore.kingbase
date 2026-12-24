using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Mode = Kingbase.EntityFrameworkCore.KingbaseCompatibilityMode;

namespace KingbaseProviderFeatureProbe;

internal static partial class Scenarios
{
    internal enum Shape
    {
        Relationships,
        Ownership,
        Tph,
        Usage
    }

    internal sealed record Step(string Name, Shape Model, Func<Context, bool, Action<string>, Task> Run);

    internal static IReadOnlyList<Step> Steps { get; } =
    [
        new("relationships-and-keys", Shape.Relationships, CheckRelationships),
        new("owned-and-computed", Shape.Ownership, CheckOwnership),
        new("inheritance-tph", Shape.Tph, CheckInheritance),
        .. GetUsageSteps()
    ];

    internal static string[] TableSuffixes(Shape shape) => shape switch
    {
        Shape.Relationships => ["M", "B", "T", "W", "J"],
        Shape.Ownership => ["P", "N"],
        Shape.Tph => ["A"],
        Shape.Usage => ["R"],
        _ => throw new ArgumentOutOfRangeException(nameof(shape))
    };

    internal static Context Create(
        DbContextOptions<Context> options,
        string root,
        Shape shape,
        Mode mode)
        => new(options, root, shape, mode);

    internal sealed class Context : DbContext
    {
        private readonly string _root;
        private readonly Shape _shape;

        public Context(
            DbContextOptions<Context> options,
            string root,
            Shape shape,
            Mode mode)
            : base(options)
        {
            _root = root;
            _shape = shape;
            Mode = mode;
        }

        public int Workspace { get; set; } = 1;

        public string Root => _root;

        public Mode Mode { get; }

        public string Quote(string identifier)
            => Mode switch
            {
                Mode.PostgreSql or Mode.Oracle =>
                    "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"",
                Mode.MySql =>
                    "`" + identifier.Replace("`", "``", StringComparison.Ordinal) + "`",
                Mode.SqlServer =>
                    "[" + identifier.Replace("]", "]]", StringComparison.Ordinal) + "]",
                _ => throw new ArgumentOutOfRangeException(nameof(identifier))
            };

        protected override void OnModelCreating(ModelBuilder model)
        {
            switch (_shape)
            {
                case Shape.Relationships:
                    ConfigureRelationships(model, _root);
                    break;
                case Shape.Ownership:
                    ConfigureOwnership(model, _root, Mode);
                    break;
                case Shape.Tph:
                    ConfigureInheritance(model, _root);
                    break;
                case Shape.Usage:
                    ConfigureUsage(model, _root, this);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(_shape));
            }
        }
    }

    private static void ConfigureRelationships(ModelBuilder model, string root)
    {
        var member = model.Entity<SampleMember>().ToTable(root + "M");
        member.HasKey(row => row.Id);
        member.Property(row => row.Id).ValueGeneratedOnAdd();
        member.Property(row => row.Code).HasMaxLength(24).IsRequired();
        member.HasAlternateKey(row => row.Code);
        member.HasOne(row => row.Manager).WithMany()
            .HasForeignKey(row => row.ManagerId)
            .OnDelete(DeleteBehavior.Restrict);
        member.HasOne(row => row.Badge).WithOne()
            .HasForeignKey<SampleBadge>(row => row.MemberId)
            .OnDelete(DeleteBehavior.Cascade);

        var badge = model.Entity<SampleBadge>().ToTable(root + "B");
        badge.HasKey(row => row.Id);
        badge.Property(row => row.Id).ValueGeneratedOnAdd();
        badge.Property(row => row.Text).HasMaxLength(40).IsRequired();

        var tag = model.Entity<SampleTag>().ToTable(root + "T");
        tag.HasKey(row => row.Id);
        tag.Property(row => row.Id).ValueGeneratedNever();
        tag.Property(row => row.Name).HasMaxLength(40).IsRequired();

        var item = model.Entity<SampleWorkItem>().ToTable(root + "W");
        item.HasKey(row => new { row.Area, row.Number });
        item.Property(row => row.Area).HasMaxLength(24).IsRequired();
        item.Property(row => row.Number).ValueGeneratedNever();
        item.Property(row => row.ReporterCode).HasMaxLength(24).IsRequired();
        item.Property(row => row.AssigneeCode).HasMaxLength(24);
        item.HasOne(row => row.Reporter).WithMany()
            .HasPrincipalKey(row => row.Code)
            .HasForeignKey(row => row.ReporterCode)
            .OnDelete(DeleteBehavior.Restrict);
        item.HasOne(row => row.Assignee).WithMany()
            .HasPrincipalKey(row => row.Code)
            .HasForeignKey(row => row.AssigneeCode)
            .OnDelete(DeleteBehavior.Restrict);
        item.HasMany(row => row.Tags).WithMany()
            .UsingEntity(join => join.ToTable(root + "J"));
    }

    private static void ConfigureOwnership(ModelBuilder model, string root, Mode mode)
    {
        var document = model.Entity<SampleDocument>().ToTable(root + "P");
        document.HasKey(row => row.Id);
        document.Property(row => row.Id).ValueGeneratedOnAdd();
        document.Property(row => row.Title).HasMaxLength(60).IsRequired();
        document.Property(row => row.Body).HasMaxLength(120).IsRequired();
        document.Property(row => row.StatusText).HasConversion<string>().HasMaxLength(16).IsRequired();
        document.Property(row => row.StatusNumeric).HasConversion<int>();
        document.Property(row => row.Amount).HasPrecision(12, 2);
        document.Property(row => row.Active).HasDefaultValue(true).HasSentinel(false);
        document.Property(row => row.Score).HasDefaultValue(10);
        document.Property(row => row.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
        document.Property(row => row.Version).ValueGeneratedNever().IsConcurrencyToken();
        document.OwnsOne(row => row.Address, address =>
        {
            address.Property(value => value.City).HasMaxLength(40).IsRequired();
            address.Property(value => value.Street).HasMaxLength(80).IsRequired();
        });
        document.OwnsMany(row => row.Notes, notes =>
        {
            notes.ToTable(root + "N");
            notes.WithOwner().HasForeignKey("DocumentId");
            notes.Property(note => note.Number).ValueGeneratedNever();
            notes.Property(note => note.Text).HasMaxLength(80).IsRequired();
            notes.HasKey("DocumentId", nameof(SampleNote.Number));
        });
        if (mode == Mode.SqlServer)
        {
            document.Ignore(row => row.ComputedTotal);
        }
        else
        {
            var multiply = mode == Mode.MySql ? "`Amount` * 2" : "\"Amount\" * 2";
            document.Property(row => row.ComputedTotal)
                .HasPrecision(12, 2)
                .HasComputedColumnSql(multiply, stored: true);
        }
    }

    private static void ConfigureInheritance(ModelBuilder model, string root)
    {
        var asset = model.Entity<SampleAsset>().ToTable(root + "A");
        asset.HasKey(row => row.Id);
        asset.Property(row => row.Id).ValueGeneratedNever();
        asset.Property(row => row.Name).HasMaxLength(60).IsRequired();
        asset.Property<string>("kind").HasMaxLength(16).IsRequired();
        asset.HasDiscriminator<string>("kind")
            .HasValue<SampleMachine>("machine")
            .HasValue<SampleVehicle>("vehicle");
        model.Entity<SampleMachine>().Property(row => row.Serial).HasMaxLength(40).IsRequired();
    }

    private static async Task CheckRelationships(Context context, bool useAsync, Action<string> stage)
    {
        stage("insert generated keys and relationships");
        var owner = new SampleMember { Code = "owner", Badge = new SampleBadge { Text = "lead" } };
        var assignee = new SampleMember { Code = "assignee", Manager = owner };
        var tag = new SampleTag { Id = Guid.NewGuid(), Name = "urgent" };
        var otherTag = new SampleTag { Id = Guid.NewGuid(), Name = "manual" };
        var item = new SampleWorkItem
        {
            Area = "support",
            Number = 3,
            Reporter = owner,
            Assignee = assignee,
            Tags = [tag]
        };
        var second = new SampleWorkItem { Area = "support", Number = 4, Reporter = owner };
        context.AddRange(owner, assignee, tag, otherTag, item, second);
        await Save(context, useAsync);

        Assert.True(owner.Id > 0 && assignee.Id > 0, "Expected generated member keys.");
        Assert.NotEqual(owner.Id, assignee.Id);
        Assert.Equal(owner.Id, owner.Badge.MemberId, "Expected the one-to-one dependent FK to use the owner key.");
        Assert.True(owner.Badge.Id > 0, "Expected a generated badge key.");
        Assert.Equal(owner.Id, assignee.ManagerId);
        context.ChangeTracker.Clear();

        stage("read shared key, optional foreign key, self-reference and join");
        var rows = await Read(
            context.Set<SampleWorkItem>()
                .Include(row => row.Reporter).ThenInclude(row => row.Badge)
                .Include(row => row.Assignee).ThenInclude(row => row!.Manager)
                .Include(row => row.Tags)
                .AsSplitQuery()
                .OrderBy(row => row.Number),
            useAsync);
        Assert.Equal(2, rows.Count);
        var first = rows[0];
        Assert.Equal(("support", 3), (first.Area, first.Number));
        Assert.Equal("lead", first.Reporter.Badge?.Text);
        Assert.Equal("assignee", first.Assignee?.Code);
        Assert.Same(first.Reporter, first.Assignee?.Manager);
        Assert.Equal(tag.Id, Assert.Single(first.Tags).Id);
        Assert.Null(rows[1].Assignee);
        Assert.Empty(rows[1].Tags);

        stage("update relationships and many-to-many links");
        first.Assignee = null;
        first.Tags.Clear();
        var replacement = Assert.Single(
            await Read(context.Set<SampleTag>().Where(row => row.Id == otherTag.Id), useAsync));
        first.Tags.Add(replacement);
        await Save(context, useAsync);
        context.ChangeTracker.Clear();

        var updated = Assert.Single(
            await Read(
                context.Set<SampleWorkItem>()
                    .Where(row => row.Number == 3)
                    .Include(row => row.Tags),
                useAsync));
        Assert.Null(updated.AssigneeCode);
        Assert.Equal(otherTag.Id, Assert.Single(updated.Tags).Id);

        stage("delete composite-key rows and verify join cleanup");
        var secondLoaded = Assert.Single(
            await Read(context.Set<SampleWorkItem>().Where(row => row.Number == 4), useAsync));
        context.Remove(updated);
        context.Remove(secondLoaded);
        await Save(context, useAsync);
        context.ChangeTracker.Clear();

        Assert.Empty(await Read(context.Set<SampleWorkItem>(), useAsync));
        Assert.Equal(2, (await Read(context.Set<SampleTag>(), useAsync)).Count);
    }

    private static async Task CheckOwnership(Context context, bool useAsync, Action<string> stage)
    {
        stage("insert owned values, enum conversions and computed values");
        var document = new SampleDocument
        {
            Title = "document",
            Body = "initial",
            StatusText = DocumentState.Draft,
            StatusNumeric = DocumentState.Draft,
            Amount = 12.50m,
            Version = 1,
            Address = new SampleAddress { City = "Shanghai", Street = "Nanjing Road" },
            Notes =
            [
                new SampleNote { Number = 1, Text = "first" },
                new SampleNote { Number = 2, Text = "second" }
            ]
        };
        var bare = new SampleDocument
        {
            Title = "bare",
            Body = "body",
            StatusText = DocumentState.Published,
            StatusNumeric = DocumentState.Published,
            Amount = 3.00m,
            Version = 1,
            Address = new SampleAddress { City = "Beijing", Street = "Main Street" }
        };
        context.AddRange(document, bare);
        await Save(context, useAsync);

        Assert.True(document.Id > 0, "Expected a generated document key.");
        Assert.True(document.Active, "Expected the default Active value to be read back.");
        Assert.Equal(10, document.Score, "Expected the default Score value to be read back.");
        Assert.True(
            document.CreatedAt > new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Unspecified),
            "Expected the default CreatedAt value to be read back.");
        if (context.Mode != Mode.SqlServer)
        {
            Assert.Equal<decimal?>(25.00m, document.ComputedTotal);
        }

        Assert.Equal(DocumentState.Draft, document.StatusText);
        Assert.Equal(DocumentState.Draft, document.StatusNumeric);
        context.ChangeTracker.Clear();

        stage("read owned reference and collection");
        var read = Assert.Single(
            await Read(
                context.Set<SampleDocument>()
                    .Include(row => row.Notes)
                    .Where(row => row.Id == document.Id),
                useAsync));
        Assert.Equal(
            ("document", "initial", DocumentState.Draft, DocumentState.Draft, 12.50m),
            (read.Title, read.Body, read.StatusText, read.StatusNumeric, read.Amount));
        Assert.Equal("Shanghai", read.Address.City);
        Assert.Equal("Nanjing Road", read.Address.Street);
        Assert.Equal(2, read.Notes.Count);
        Assert.Equal("first", read.Notes.Single(note => note.Number == 1).Text);
        Assert.Equal("second", read.Notes.Single(note => note.Number == 2).Text);
        if (context.Mode != Mode.SqlServer)
        {
            Assert.Equal<decimal?>(25.00m, read.ComputedTotal);
        }

        stage("update owned values and replace an owned collection row");
        read.Title = "renamed";
        read.Body = "revised";
        read.StatusText = DocumentState.Published;
        read.StatusNumeric = DocumentState.Published;
        read.Amount = 20.00m;
        read.Version = 2;
        read.Address.City = "Hangzhou";
        read.Address.Street = "West Lake Road";
        read.Notes.Remove(read.Notes.Single(note => note.Number == 1));
        read.Notes.Add(new SampleNote { Number = 3, Text = "third" });
        await Save(context, useAsync);
        context.ChangeTracker.Clear();

        var changed = Assert.Single(
            await Read(
                context.Set<SampleDocument>()
                    .Include(row => row.Notes)
                    .Where(row => row.Id == document.Id),
                useAsync));
        Assert.Equal(
            ("renamed", "revised", DocumentState.Published, DocumentState.Published, 20.00m),
            (changed.Title, changed.Body, changed.StatusText, changed.StatusNumeric, changed.Amount));
        Assert.Equal("Hangzhou", changed.Address.City);
        Assert.Equal("West Lake Road", changed.Address.Street);
        Assert.Equal(2, changed.Notes.Count);
        Assert.Equal("second", changed.Notes.Single(note => note.Number == 2).Text);
        Assert.Equal("third", changed.Notes.Single(note => note.Number == 3).Text);
        if (context.Mode != Mode.SqlServer)
        {
            Assert.Equal<decimal?>(40.00m, changed.ComputedTotal);
        }

        stage("delete the owner and verify owned collection cleanup");
        context.Remove(changed);
        await Save(context, useAsync);
        context.ChangeTracker.Clear();
        var remaining = Assert.Single(await Read(context.Set<SampleDocument>(), useAsync));
        Assert.Equal("bare", remaining.Title);
        context.Remove(remaining);
        await Save(context, useAsync);
        context.ChangeTracker.Clear();
        Assert.Empty(await Read(context.Set<SampleDocument>(), useAsync));
    }

    private static async Task CheckInheritance(Context context, bool useAsync, Action<string> stage)
    {
        stage("insert concrete TPH types with assigned keys");
        context.AddRange(
            new SampleMachine { Id = 10, Name = "printer", Serial = "A-1" },
            new SampleVehicle { Id = 20, Name = "truck", Capacity = 5 });
        await Save(context, useAsync);
        context.ChangeTracker.Clear();

        stage("query through the base type and update and delete derived rows");
        var assets = await Read(context.Set<SampleAsset>().OrderBy(row => row.Id), useAsync);
        Assert.Equal(2, assets.Count);
        Assert.Equal((10, "printer", "A-1"), (assets[0].Id, assets[0].Name, Assert.IsType<SampleMachine>(assets[0]).Serial));
        Assert.Equal((20, "truck", 5), (assets[1].Id, assets[1].Name, Assert.IsType<SampleVehicle>(assets[1]).Capacity));
        Assert.IsType<SampleMachine>(assets[0]).Serial = "A-2";
        context.Remove(assets[1]);
        await Save(context, useAsync);
        context.ChangeTracker.Clear();

        var remaining = Assert.Single(await Read(context.Set<SampleAsset>(), useAsync));
        Assert.Equal("A-2", Assert.IsType<SampleMachine>(remaining).Serial);
        Assert.Empty(await Read(context.Set<SampleVehicle>(), useAsync));
    }

    private static Task Save(Context context, bool useAsync)
        => useAsync ? context.SaveChangesAsync() : Task.FromResult(context.SaveChanges());

    private static Task<List<TEntity>> Read<TEntity>(IQueryable<TEntity> query, bool useAsync)
        => useAsync ? query.ToListAsync() : Task.FromResult(query.ToList());
}

public sealed class SampleMember
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public int? ManagerId { get; set; }
    public SampleMember? Manager { get; set; }
    public SampleBadge Badge { get; set; } = null!;
}

public sealed class SampleBadge
{
    public int Id { get; set; }
    public int MemberId { get; set; }
    public string Text { get; set; } = string.Empty;
}

public sealed class SampleTag
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public sealed class SampleWorkItem
{
    public string Area { get; set; } = string.Empty;
    public int Number { get; set; }
    public string ReporterCode { get; set; } = string.Empty;
    public SampleMember Reporter { get; set; } = null!;
    public string? AssigneeCode { get; set; }
    public SampleMember? Assignee { get; set; }
    public List<SampleTag> Tags { get; set; } = [];
}

public enum DocumentState
{
    Draft,
    Published
}

public sealed class SampleDocument
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public DocumentState StatusText { get; set; }
    public DocumentState StatusNumeric { get; set; }
    public decimal Amount { get; set; }
    public decimal? ComputedTotal { get; set; }
    public bool Active { get; set; }
    public int Score { get; set; }
    public DateTime CreatedAt { get; set; }
    public int Version { get; set; }
    public SampleAddress Address { get; set; } = new();
    public List<SampleNote> Notes { get; set; } = [];
}

public sealed class SampleAddress
{
    public string City { get; set; } = string.Empty;
    public string Street { get; set; } = string.Empty;
}

public sealed class SampleNote
{
    public int Number { get; set; }
    public string Text { get; set; } = string.Empty;
}

public abstract class SampleAsset
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public sealed class SampleMachine : SampleAsset
{
    public string Serial { get; set; } = string.Empty;
}

public sealed class SampleVehicle : SampleAsset
{
    public int Capacity { get; set; }
}
