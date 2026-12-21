using System.Text;
using Kingbase.EntityFrameworkCore.Update;
using Microsoft.EntityFrameworkCore.ChangeTracking.Internal;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore.Update;

namespace Kingbase.EntityFrameworkCore.FunctionalTests;

public sealed class UpdateSqlGenerationTests
{
    private const string ConnectionString =
        "Host=does-not-exist.invalid;Port=1;Database=test;Username=test;SSL Mode=Disable;Pooling=false";

    [Theory]
    [InlineData(KingbaseCompatibilityMode.PostgreSql, "RETURNING ")]
    [InlineData(KingbaseCompatibilityMode.Oracle, "RETURNING ")]
    [InlineData(KingbaseCompatibilityMode.MySql, "RETURNING ")]
    [InlineData(KingbaseCompatibilityMode.SqlServer, "OUTPUT INSERTED.")]
    public void Insert_uses_mode_specific_generated_key_readback(
        KingbaseCompatibilityMode mode,
        string expectedReadback)
    {
        using var context = CreateContext(mode);
        var (sql, resultSetMapping) = Generate(context, EntityState.Added);

        Assert.StartsWith("INSERT INTO ", sql, StringComparison.Ordinal);
        Assert.Contains("VALUES (", sql, StringComparison.Ordinal);
        Assert.Contains(expectedReadback, sql, StringComparison.Ordinal);
        Assert.Contains(Quote(mode, "Id"), sql, StringComparison.Ordinal);
        Assert.True(resultSetMapping.HasFlag(ResultSetMapping.HasResultRow));
        if (mode == KingbaseCompatibilityMode.SqlServer)
        {
            Assert.DoesNotContain("RETURNING", sql, StringComparison.OrdinalIgnoreCase);
            Assert.True(
                sql.IndexOf("OUTPUT INSERTED.", StringComparison.Ordinal)
                    < sql.IndexOf("VALUES (", StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData(KingbaseCompatibilityMode.PostgreSql, "RETURNING 1", true)]
    [InlineData(KingbaseCompatibilityMode.Oracle, null, false)]
    [InlineData(KingbaseCompatibilityMode.MySql, null, false)]
    [InlineData(KingbaseCompatibilityMode.SqlServer, "OUTPUT 1", true)]
    public void Update_and_delete_use_mode_specific_readback_and_original_key_predicates(
        KingbaseCompatibilityMode mode,
        string? expectedReadback,
        bool expectsResultRow)
    {
        using var updateContext = CreateContext(mode);
        var (updateSql, updateMapping) = Generate(updateContext, EntityState.Modified);
        Assert.StartsWith("UPDATE ", updateSql, StringComparison.Ordinal);
        Assert.Contains("WHERE ", updateSql, StringComparison.Ordinal);

        using var deleteContext = CreateContext(mode);
        var (deleteSql, deleteMapping) = Generate(deleteContext, EntityState.Deleted);
        Assert.StartsWith("DELETE FROM ", deleteSql, StringComparison.Ordinal);
        Assert.Equal(expectsResultRow, updateMapping.HasFlag(ResultSetMapping.HasResultRow));
        Assert.Equal(expectsResultRow, deleteMapping.HasFlag(ResultSetMapping.HasResultRow));
        if (expectedReadback is null)
        {
            Assert.Equal(ResultSetMapping.NoResults, updateMapping);
            Assert.Equal(ResultSetMapping.NoResults, deleteMapping);
            Assert.DoesNotContain("RETURNING", updateSql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("RETURNING", deleteSql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("OUTPUT", updateSql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("OUTPUT", deleteSql, StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            Assert.Contains(expectedReadback, updateSql, StringComparison.Ordinal);
            Assert.Contains(expectedReadback, deleteSql, StringComparison.Ordinal);
        }

        if (mode == KingbaseCompatibilityMode.SqlServer)
        {
            Assert.DoesNotContain("RETURNING", updateSql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("RETURNING", deleteSql, StringComparison.OrdinalIgnoreCase);
            Assert.True(
                updateSql.IndexOf("OUTPUT 1", StringComparison.Ordinal)
                    < updateSql.IndexOf("WHERE ", StringComparison.Ordinal));
            Assert.True(
                deleteSql.IndexOf("OUTPUT 1", StringComparison.Ordinal)
                    < deleteSql.IndexOf("WHERE ", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Generated_keys_are_marked_identity_by_provider_convention()
    {
        using var context = CreateContext(KingbaseCompatibilityMode.PostgreSql);
        var entityType = context.Model.FindEntityType(typeof(QueryEntity))!;
        var strategy = entityType.FindPrimaryKey()!.Properties[0]
            .FindAnnotation(Kingbase.EntityFrameworkCore.Metadata.KingbaseAnnotationNames.ValueGenerationStrategy)?.Value;

        Assert.Equal(KingbaseValueGenerationStrategy.IdentityByDefault, strategy);
    }

    [Theory]
    [InlineData(KingbaseCompatibilityMode.PostgreSql)]
    [InlineData(KingbaseCompatibilityMode.Oracle)]
    [InlineData(KingbaseCompatibilityMode.MySql)]
    [InlineData(KingbaseCompatibilityMode.SqlServer)]
    public void Insert_without_read_columns_omits_returning_or_output(KingbaseCompatibilityMode mode)
    {
        using var context = new ExplicitKeyContext(new DbContextOptionsBuilder<ExplicitKeyContext>()
            .UseKingbase(ConnectionString, mode)
            .EnableKingbaseSchemaManagement("app")
            .Options);
        var entityEntry = context.Add(new ExplicitKeyEntity { Id = 7, Name = "explicit" });
        var updateEntry = ((IInfrastructure<InternalEntityEntry>)entityEntry).Instance;
        var table = context.Model.GetRelationalModel().FindTable("ExplicitKeys", null)!;
        var nextParameter = 0;
        var command = new ModificationCommand(new ModificationCommandParameters(
            table,
            sensitiveLoggingEnabled: false,
            generateParameterName: () => "@p" + nextParameter++));
        command.AddEntry(updateEntry, mainEntry: true);

        var builder = new StringBuilder();
        var mapping = context.GetService<IUpdateSqlGenerator>().AppendInsertOperation(builder, command, 0);
        var sql = builder.ToString();

        Assert.StartsWith("INSERT INTO ", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("RETURNING", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("OUTPUT", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(ResultSetMapping.NoResults, mapping);
    }

    [Theory]
    [InlineData(KingbaseCompatibilityMode.PostgreSql)]
    [InlineData(KingbaseCompatibilityMode.Oracle)]
    [InlineData(KingbaseCompatibilityMode.MySql)]
    [InlineData(KingbaseCompatibilityMode.SqlServer)]
    public void Insert_reads_generated_key_and_computed_column_for_every_mode(KingbaseCompatibilityMode mode)
    {
        using var context = new ComputedContext(new DbContextOptionsBuilder<ComputedContext>()
            .UseKingbase(ConnectionString, mode)
            .EnableKingbaseSchemaManagement("app")
            .Options);
        var entry = context.Add(new ComputedEntity { Name = "before" });
        var updateEntry = ((IInfrastructure<InternalEntityEntry>)entry).Instance;
        var table = context.Model.GetRelationalModel().FindTable("ComputedEntities", null)!;
        var nextParameter = 0;
        var command = new ModificationCommand(new ModificationCommandParameters(
            table,
            sensitiveLoggingEnabled: false,
            generateParameterName: () => "@p" + nextParameter++));
        command.AddEntry(updateEntry, mainEntry: true);

        var builder = new StringBuilder();
        var mapping = context.GetService<IUpdateSqlGenerator>().AppendInsertOperation(builder, command, 0);
        var sql = builder.ToString();

        Assert.True(mapping.HasFlag(ResultSetMapping.HasResultRow));
        Assert.Contains(Quote(mode, "Id"), sql, StringComparison.Ordinal);
        Assert.Contains(Quote(mode, "UpperName"), sql, StringComparison.Ordinal);
        if (mode == KingbaseCompatibilityMode.SqlServer)
        {
            Assert.Contains("OUTPUT INSERTED.[Id], INSERTED.[UpperName]", sql, StringComparison.Ordinal);
            Assert.True(
                sql.IndexOf("OUTPUT INSERTED.", StringComparison.Ordinal)
                    < sql.IndexOf("VALUES (", StringComparison.Ordinal));
        }
        else
        {
            Assert.Contains("RETURNING ", sql, StringComparison.Ordinal);
        }
    }

    private static QueryContext CreateContext(KingbaseCompatibilityMode mode)
        => new(new DbContextOptionsBuilder<QueryContext>()
            .UseKingbase(ConnectionString, mode)
            .EnableKingbaseSchemaManagement("app")
            .Options);

    private static (string Sql, ResultSetMapping Mapping) Generate(QueryContext context, EntityState state)
    {
        var entity = new QueryEntity
        {
            Id = 7,
            Name = "before",
            Active = true,
            Amount = 12.5m,
            CreatedAt = new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Unspecified),
            Uid = Guid.Parse("11111111-2222-3333-4444-555555555555"),
            Payload = [1, 2, 3],
            Count = 4,
            Day = new DateOnly(2024, 1, 2),
            Time = new TimeOnly(3, 4, 5),
            Duration = TimeSpan.FromSeconds(2)
        };
        var entityEntry = context.Add(entity);
        entity.Name = "after";
        entityEntry.State = state;
        context.ChangeTracker.DetectChanges();
        var updateEntry = ((IInfrastructure<InternalEntityEntry>)entityEntry).Instance;

        var table = context.Model.GetRelationalModel().FindTable("Entities", null)!;
        var nextParameter = 0;
        var command = new ModificationCommand(new ModificationCommandParameters(
            table,
            sensitiveLoggingEnabled: false,
            generateParameterName: () => "@p" + nextParameter++));
        command.AddEntry(updateEntry, mainEntry: true);

        var generator = context.GetService<IUpdateSqlGenerator>();
        var builder = new StringBuilder();
        var mapping = state switch
        {
            EntityState.Added => generator.AppendInsertOperation(builder, command, 0),
            EntityState.Modified => generator.AppendUpdateOperation(builder, command, 0),
            EntityState.Deleted => generator.AppendDeleteOperation(builder, command, 0),
            _ => throw new ArgumentOutOfRangeException(nameof(state))
        };
        return (builder.ToString(), mapping);
    }

    private static string Quote(KingbaseCompatibilityMode mode, string identifier)
        => mode switch
        {
            KingbaseCompatibilityMode.PostgreSql or KingbaseCompatibilityMode.Oracle => "\"" + identifier + "\"",
            KingbaseCompatibilityMode.MySql => "`" + identifier + "`",
            KingbaseCompatibilityMode.SqlServer => "[" + identifier + "]",
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };

    private sealed class ExplicitKeyEntity
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;
    }

    private sealed class ExplicitKeyContext : DbContext
    {
        public ExplicitKeyContext(DbContextOptions<ExplicitKeyContext> options)
            : base(options)
        {
        }

        public DbSet<ExplicitKeyEntity> ExplicitKeys => Set<ExplicitKeyEntity>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<ExplicitKeyEntity>().HasKey(entity => entity.Id);
            modelBuilder.Entity<ExplicitKeyEntity>().Property(entity => entity.Id).ValueGeneratedNever();
        }
    }

    private sealed class ComputedEntity
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public string? UpperName { get; set; }
    }

    private sealed class ComputedContext : DbContext
    {
        public ComputedContext(DbContextOptions<ComputedContext> options)
            : base(options)
        {
        }

        public DbSet<ComputedEntity> ComputedEntities => Set<ComputedEntity>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
            => modelBuilder.Entity<ComputedEntity>()
                .Property(entity => entity.UpperName)
                .HasComputedColumnSql("UPPER(Name)");
    }
}
