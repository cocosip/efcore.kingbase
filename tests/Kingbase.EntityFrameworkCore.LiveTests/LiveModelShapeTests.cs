using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Xunit;

namespace Kingbase.EntityFrameworkCore.LiveTests;

public sealed class LiveModelShapeTests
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
    public async Task Owned_many_to_many_skip_navigation_and_tph_roundtrip(KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var options = new DbContextOptionsBuilder<ModelShapeContext>()
            .UseKingbase(settings.ConnectionString, mode)
            .EnableKingbaseSchemaManagement(settings.Schema)
            .ReplaceService<IModelCacheKeyFactory, ModelShapeModelCacheKeyFactory>()
            .IgnoreManyServiceProvidersWarning()
            .Options;
        await using var context = new ModelShapeContext(options, settings.Schema, mode, suffix);
        await context.CreateAsync();
        try
        {
            var topicAlpha = new ModelTopic { Label = "alpha-" + suffix };
            var topicBeta = new ModelTopic { Label = "beta-" + suffix };
            var ownerOne = new ModelOwner
            {
                Name = "owner-one-" + suffix,
                Address = new ModelAddress { Street = "Street 1", City = "Shanghai" },
                Profile = new ModelProfile { Bio = "bio-one-" + suffix },
                Phones =
                [
                    new ModelPhone { Id = 1, Number = "111" },
                    new ModelPhone { Id = 2, Number = "222" }
                ],
                Topics = [topicAlpha, topicBeta]
            };
            var ownerTwo = new ModelOwner
            {
                Name = "owner-two-" + suffix,
                Address = new ModelAddress { Street = "Street 2", City = "Nanjing" },
                Profile = new ModelProfile { Bio = "bio-two-" + suffix },
                Phones = [new ModelPhone { Id = 1, Number = "333" }],
                Topics = [topicAlpha]
            };
            context.Owners.AddRange(ownerOne, ownerTwo);
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var ownedProjection = await context.Owners
                .Where(owner => owner.Address.City == "Shanghai")
                .Select(owner => new { owner.Name, owner.Address.Street })
                .SingleAsync();
            Assert.Equal("owner-one-" + suffix, ownedProjection.Name);
            Assert.Equal("Street 1", ownedProjection.Street);

            var loadedOwnerOne = await context.Owners
                .Include(owner => owner.Phones)
                .Include(owner => owner.Profile)
                .SingleAsync(owner => owner.Name == "owner-one-" + suffix);
            Assert.Equal(["111", "222"], loadedOwnerOne.Phones.OrderBy(phone => phone.Id).Select(phone => phone.Number));
            Assert.Equal("bio-one-" + suffix, loadedOwnerOne.Profile!.Bio);

            loadedOwnerOne.Address.City = "Suzhou";
            loadedOwnerOne.Profile!.Bio = "bio-one-updated-" + suffix;
            loadedOwnerOne.Phones.Remove(loadedOwnerOne.Phones.Single(phone => phone.Id == 2));
            loadedOwnerOne.Phones.Add(new ModelPhone { Id = 3, Number = "444" });
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var reloadedOwnerOne = await context.Owners
                .Include(owner => owner.Phones)
                .Include(owner => owner.Topics)
                .Include(owner => owner.Profile)
                .SingleAsync(owner => owner.Name == "owner-one-" + suffix);
            Assert.Equal("Suzhou", reloadedOwnerOne.Address.City);
            Assert.Equal("bio-one-updated-" + suffix, reloadedOwnerOne.Profile!.Bio);
            Assert.Equal(["111", "444"], reloadedOwnerOne.Phones.OrderBy(phone => phone.Id).Select(phone => phone.Number));
            Assert.Equal(
                ["alpha-" + suffix, "beta-" + suffix],
                reloadedOwnerOne.Topics.OrderBy(topic => topic.Label).Select(topic => topic.Label));

            var ownerNamesByTopic = await context.Topics
                .Where(topic => topic.Label == "alpha-" + suffix)
                .Select(topic => topic.Owners.OrderBy(owner => owner.Name).Select(owner => owner.Name).ToList())
                .SingleAsync();
            Assert.Equal(["owner-one-" + suffix, "owner-two-" + suffix], ownerNamesByTopic);
            Assert.Equal(1, await context.Owners.CountAsync(owner => owner.Topics.Any(topic => topic.Label == "beta-" + suffix)));

            var topicGamma = new ModelTopic { Label = "gamma-" + suffix };
            reloadedOwnerOne.Topics.Remove(reloadedOwnerOne.Topics.Single(topic => topic.Label == "beta-" + suffix));
            reloadedOwnerOne.Topics.Add(topicGamma);
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var ownerOneTopicLabels = await context.Owners
                .Where(owner => owner.Name == "owner-one-" + suffix)
                .SelectMany(owner => owner.Topics)
                .OrderBy(label => label.Label)
                .Select(topic => topic.Label)
                .ToListAsync();
            Assert.Equal(["alpha-" + suffix, "gamma-" + suffix], ownerOneTopicLabels);
            Assert.Equal(3, await context.Topics.CountAsync());
            Assert.Empty(
                (await context.Topics.Include(topic => topic.Owners).SingleAsync(topic => topic.Label == "beta-" + suffix))
                    .Owners);

            var circle = new ModelCircle { Name = "circle-" + suffix, Radius = 3.25m };
            var square = new ModelSquare { Name = "square-" + suffix, Side = 4.5m };
            context.Shapes.AddRange(circle, square);
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var loadedCircle = await context.Shapes.OfType<ModelCircle>().SingleAsync();
            Assert.Equal(3.25m, loadedCircle.Radius);
            Assert.Equal(1, await context.Shapes.OfType<ModelSquare>().CountAsync());
            var materialized = await context.Shapes.OrderBy(shape => shape.Id).ToListAsync();
            Assert.Collection(
                materialized,
                shape => Assert.Equal(3.25m, Assert.IsType<ModelCircle>(shape).Radius),
                shape => Assert.Equal(4.5m, Assert.IsType<ModelSquare>(shape).Side));
            var filteredCircles = await context.Shapes
                .OfType<ModelCircle>()
                .Where(item => item.Radius > 4m)
                .ToListAsync();
            Assert.Empty(filteredCircles);
            loadedCircle.Radius = 5.75m;
            loadedCircle.Name = "circle-updated-" + suffix;
            var loadedSquare = materialized.OfType<ModelSquare>().Single();
            loadedSquare.Name = "square-updated-" + suffix;
            loadedSquare.Side = 6.5m;
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            Assert.Equal(5.75m, (await context.Shapes.OfType<ModelCircle>().SingleAsync()).Radius);
            Assert.Equal(6.5m, (await context.Shapes.OfType<ModelSquare>().SingleAsync()).Side);
            Assert.Equal(1, await context.Shapes.OfType<ModelCircle>().CountAsync(item => item.Radius > 5m));
            Assert.Equal("circle-updated-" + suffix, (await context.Shapes.OfType<ModelCircle>().SingleAsync()).Name);

            var trackedOwnerOne = await context.Owners
                .Include(owner => owner.Phones)
                .Include(owner => owner.Profile)
                .SingleAsync(owner => owner.Name == "owner-one-" + suffix);
            context.Owners.Remove(trackedOwnerOne);
            context.Shapes.RemoveRange(await context.Shapes.ToListAsync());
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            Assert.Equal(1, await context.Owners.CountAsync());
            Assert.Equal(0, await context.Shapes.CountAsync());
            Assert.Equal(1L, await CountRowsAsync(context, context.PhoneTable));
            Assert.Equal(1L, await CountRowsAsync(context, context.ProfileTable));
            Assert.Equal(1L, await CountRowsAsync(context, context.OwnerTopicTable));
            Assert.Equal(3, await context.Topics.CountAsync());
            Assert.Equal(
                "333",
                (await context.Owners.Include(owner => owner.Phones).Include(owner => owner.Profile).SingleAsync()).Phones.Single().Number);
            Assert.Equal(
                "bio-two-" + suffix,
                (await context.Owners.Include(owner => owner.Profile).SingleAsync()).Profile!.Bio);

            var remainingOwner = await context.Owners.Include(owner => owner.Phones).Include(owner => owner.Profile).SingleAsync();
            context.Owners.Remove(remainingOwner);
            context.Topics.RemoveRange(await context.Topics.ToListAsync());
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();
            Assert.Equal(0, await context.Owners.CountAsync());
            Assert.Equal(0, await context.Topics.CountAsync());
            Assert.Equal(0L, await CountRowsAsync(context, context.PhoneTable));
            Assert.Equal(0L, await CountRowsAsync(context, context.ProfileTable));
            Assert.Equal(0L, await CountRowsAsync(context, context.OwnerTopicTable));
            Assert.Equal(0L, await CountRowsAsync(context, context.ShapeTable));
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    private static async Task<long> CountRowsAsync(ModelShapeContext context, string table)
    {
#pragma warning disable EF1003 // The table identifier is test-generated and provider-quoted; no user input is concatenated.
        var sql = "SELECT COUNT(*) AS " + context.Quote("Value") + " FROM " + context.QuoteTable(table);
        return context.Mode == KingbaseCompatibilityMode.SqlServer
            ? await context.Database.SqlQueryRaw<int>(sql).SingleAsync()
            : await context.Database.SqlQueryRaw<long>(sql).SingleAsync();
#pragma warning restore EF1003
    }
}

public sealed class ModelAddress
{
    public string Street { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
}

public sealed class ModelPhone
{
    public int Id { get; set; }
    public string Number { get; set; } = string.Empty;
}

public sealed class ModelOwner
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public ModelAddress Address { get; set; } = new();
    public ModelProfile? Profile { get; set; }
    public List<ModelPhone> Phones { get; set; } = [];
    public List<ModelTopic> Topics { get; set; } = [];
}

public sealed class ModelProfile
{
    public int Id { get; set; }
    public string Bio { get; set; } = string.Empty;
    public int OwnerId { get; set; }
    public ModelOwner Owner { get; set; } = null!;
}

public sealed class ModelTopic
{
    public int Id { get; set; }
    public string Label { get; set; } = string.Empty;
    public List<ModelOwner> Owners { get; set; } = [];
}

public class ModelShape
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public sealed class ModelCircle : ModelShape
{
    public decimal Radius { get; set; }
}

public sealed class ModelSquare : ModelShape
{
    public decimal Side { get; set; }
}

public sealed class ModelShapeContext : DbContext
{
    private readonly string _suffix;

    public ModelShapeContext(
        DbContextOptions<ModelShapeContext> options,
        string schema,
        KingbaseCompatibilityMode mode,
        string suffix)
        : base(options)
    {
        Schema = schema;
        Mode = mode;
        _suffix = suffix;
        ShapeTable = "MS" + suffix;
        OwnerTable = "MO" + suffix;
        PhoneTable = "MP" + suffix;
        ProfileTable = "MQ" + suffix;
        TopicTable = "MT" + suffix;
        OwnerTopicTable = "MJ" + suffix;
    }

    public DbSet<ModelShape> Shapes => Set<ModelShape>();
    public DbSet<ModelOwner> Owners => Set<ModelOwner>();
    public DbSet<ModelProfile> Profiles => Set<ModelProfile>();
    public DbSet<ModelTopic> Topics => Set<ModelTopic>();
    public string Schema { get; }
    public KingbaseCompatibilityMode Mode { get; }
    public string ShapeTable { get; }
    public string OwnerTable { get; }
    public string PhoneTable { get; }
    public string ProfileTable { get; }
    public string TopicTable { get; }
    public string OwnerTopicTable { get; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ModelShape>(entity =>
        {
            entity.ToTable(ShapeTable);
            entity.HasKey(shape => shape.Id);
            entity.Property(shape => shape.Id).ValueGeneratedOnAdd();
            entity.Property(shape => shape.Name).HasMaxLength(100).IsRequired();
            entity.Property<string>("kind").HasMaxLength(16).IsRequired();
            entity.HasDiscriminator<string>("kind")
                .HasValue<ModelCircle>("circle")
                .HasValue<ModelSquare>("square");
        });
        modelBuilder.Entity<ModelCircle>().Property(circle => circle.Radius).HasPrecision(18, 2);
        modelBuilder.Entity<ModelSquare>().Property(square => square.Side).HasPrecision(18, 2);

        modelBuilder.Entity<ModelOwner>(entity =>
        {
            entity.ToTable(OwnerTable);
            entity.HasKey(owner => owner.Id);
            entity.Property(owner => owner.Id).ValueGeneratedOnAdd();
            entity.Property(owner => owner.Name).HasMaxLength(100).IsRequired();
            entity.OwnsOne(owner => owner.Address, address =>
            {
                address.Property(item => item.Street).HasMaxLength(100).IsRequired();
                address.Property(item => item.City).HasMaxLength(100).IsRequired();
            });
            entity.OwnsMany(owner => owner.Phones, phones =>
            {
                phones.ToTable(PhoneTable);
                phones.WithOwner().HasForeignKey("OwnerId");
                phones.Property(phone => phone.Id).ValueGeneratedNever();
                phones.Property(phone => phone.Number).HasMaxLength(30).IsRequired();
                phones.HasKey("OwnerId", nameof(ModelPhone.Id));
            });
            entity.HasOne(owner => owner.Profile)
                .WithOne(profile => profile.Owner)
                .HasForeignKey<ModelProfile>(profile => profile.OwnerId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(owner => owner.Topics)
                .WithMany(topic => topic.Owners)
                .UsingEntity(join => join.ToTable(OwnerTopicTable));
        });
        modelBuilder.Entity<ModelTopic>(entity =>
        {
            entity.ToTable(TopicTable);
            entity.HasKey(topic => topic.Id);
            entity.Property(topic => topic.Id).ValueGeneratedOnAdd();
            entity.Property(topic => topic.Label).HasMaxLength(80).IsRequired();
        });
        modelBuilder.Entity<ModelProfile>(entity =>
        {
            entity.ToTable(ProfileTable);
            entity.HasKey(profile => profile.Id);
            entity.Property(profile => profile.Id).ValueGeneratedOnAdd();
            entity.Property(profile => profile.Bio).HasMaxLength(100).IsRequired();
        });
    }

    public string Quote(string identifier)
        => Mode switch
        {
            KingbaseCompatibilityMode.PostgreSql or KingbaseCompatibilityMode.Oracle =>
                $"\"{identifier.Replace("\"", "\"\"", StringComparison.Ordinal)}\"",
            KingbaseCompatibilityMode.MySql =>
                $"`{identifier.Replace("`", "``", StringComparison.Ordinal)}`",
            KingbaseCompatibilityMode.SqlServer =>
                $"[{identifier.Replace("]", "]]", StringComparison.Ordinal)}]",
            _ => throw new ArgumentOutOfRangeException(nameof(identifier))
        };

    public string QuoteTable(string table)
        => Mode switch
        {
            KingbaseCompatibilityMode.PostgreSql or KingbaseCompatibilityMode.Oracle =>
                $"{Quote(Schema)}.{Quote(table)}",
            KingbaseCompatibilityMode.MySql =>
                $"{Quote(Schema)}.{Quote(table)}",
            KingbaseCompatibilityMode.SqlServer =>
                $"{Quote(Schema)}.{Quote(table)}",
            _ => throw new ArgumentOutOfRangeException(nameof(table))
        };

    public async Task CreateAsync()
    {
        if (!await Database.EnsureCreatedAsync())
        {
            throw new InvalidOperationException("EnsureCreated did not create the unique live-test tables.");
        }
    }

    public async Task CleanupAsync()
    {
        foreach (var table in new[] { ProfileTable, PhoneTable, OwnerTopicTable, OwnerTable, TopicTable, ShapeTable })
        {
            try
            {
#pragma warning disable EF1003 // Identifiers are test-generated and provider-quoted.
                await Database.ExecuteSqlRawAsync("DROP TABLE " + QuoteTable(table));
#pragma warning restore EF1003
            }
            catch
            {
                // Best-effort cleanup of this test's unique tables after a failed assertion.
            }
        }
    }
}

public sealed class ModelShapeModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime)
        => context is ModelShapeContext shape
            ? (context.GetType(), shape.ShapeTable, shape.OwnerTable, shape.PhoneTable, shape.ProfileTable, shape.TopicTable, shape.OwnerTopicTable, designTime)
            : (context.GetType(), designTime);
}
