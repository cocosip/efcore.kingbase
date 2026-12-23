using System.Data.Common;
using Kingbase.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design.Internal;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Scaffolding;
using Microsoft.EntityFrameworkCore.Scaffolding.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Xunit;

namespace Kingbase.EntityFrameworkCore.LiveTests;

public sealed class LiveDesignTimeMetadataTests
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
    public async Task Metadata_factory_recovers_table_column_key_index_identity_default_computed_and_skips_unsupported(
        KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var parentTable = "lfd_p_" + suffix;
        var childTable = "lfd_c_" + suffix;
        var options = new DbContextOptionsBuilder<ReverseModelContext>()
            .UseKingbase(settings.ConnectionString, mode)
            .EnableKingbaseSchemaManagement(settings.Schema)
            .EnableServiceProviderCaching(false)
            .IgnoreManyServiceProvidersWarning()
            .Options;
        await using var context = new ReverseModelContext(options, parentTable, childTable, mode);
        var helper = context.GetService<ISqlGenerationHelper>();
        var created = false;
        try
        {
            await context.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();
            created = true;

            var parent = helper.DelimitIdentifier(parentTable, settings.Schema);
            var unsupported = helper.DelimitIdentifier("UnsupportedJson");
#pragma warning disable EF1003 // Test-generated identifiers are provider-quoted.
            var addColumn = mode == KingbaseCompatibilityMode.SqlServer ? " ADD " : " ADD COLUMN ";
            await context.Database.ExecuteSqlRawAsync(
                "ALTER TABLE " + parent + addColumn + unsupported + " json");
#pragma warning restore EF1003

            var reporter = new CollectingReporter();
            var factory = new KingbaseDatabaseModelFactory(reporter);
            var model = factory.Create(
                settings.ConnectionString,
                new DatabaseModelFactoryOptions([parentTable, childTable], [settings.Schema]));

            var parentModel = Assert.Single(model.Tables, table => table.Name == parentTable);
            var childModel = Assert.Single(model.Tables, table => table.Name == childTable);
            Assert.Equal(settings.Schema, parentModel.Schema);
            Assert.Equal("Parent fixture", parentModel.Comment);

            Assert.NotNull(parentModel.PrimaryKey);
            Assert.Equal("Id", Assert.Single(parentModel.PrimaryKey.Columns).Name);

            var id = Assert.Single(parentModel.Columns, column => column.Name == "Id");
            Assert.Equal(ValueGenerated.OnAdd, id.ValueGenerated);
            Assert.False(id.IsNullable);

            var code = Assert.Single(parentModel.Columns, column => column.Name == "Code");
            Assert.False(code.IsNullable);
            Assert.Contains("20", code.StoreType, StringComparison.Ordinal);
            var unique = Assert.Single(parentModel.UniqueConstraints);
            Assert.Equal("Code", Assert.Single(unique.Columns).Name);

            var name = Assert.Single(parentModel.Columns, column => column.Name == "Name");
            Assert.True(name.IsNullable);
            Assert.Equal("Display name", name.Comment);
            Assert.False(name.IsStored ?? false);

            var active = Assert.Single(parentModel.Columns, column => column.Name == "Active");
            Assert.NotNull(active.DefaultValueSql);
            Assert.Contains("true", active.DefaultValueSql, StringComparison.OrdinalIgnoreCase);
            var createdAt = Assert.Single(parentModel.Columns, column => column.Name == "CreatedAt");
            Assert.NotNull(createdAt.DefaultValueSql);
            Assert.Contains("CURRENT_TIMESTAMP", createdAt.DefaultValueSql, StringComparison.OrdinalIgnoreCase);

            var amount = Assert.Single(parentModel.Columns, column => column.Name == "Amount");
            Assert.Contains("12,2", amount.StoreType, StringComparison.Ordinal);

            if (mode != KingbaseCompatibilityMode.SqlServer)
            {
                var computed = Assert.Single(parentModel.Columns, column => column.Name == "ComputedTotal");
                Assert.True(computed.IsStored);
                Assert.Equal(ValueGenerated.OnAddOrUpdate, computed.ValueGenerated);
                Assert.Contains("Amount", computed.ComputedColumnSql, StringComparison.OrdinalIgnoreCase);
            }
            else
            {
                Assert.DoesNotContain(parentModel.Columns, column => column.Name == "ComputedTotal");
            }

            Assert.DoesNotContain(parentModel.Columns, column => column.Name == "UnsupportedJson");
            Assert.Contains(
                reporter.Warnings,
                warning => warning.Contains("UnsupportedJson", StringComparison.Ordinal)
                    && warning.Contains("unsupported type", StringComparison.OrdinalIgnoreCase));

            var nameIndex = Assert.Single(parentModel.Indexes, index => index.Columns.Count == 1
                && index.Columns[0].Name == "Name");
            Assert.False(nameIndex.IsUnique);

            Assert.Equal("Id", Assert.Single(childModel.PrimaryKey!.Columns).Name);
            var foreignKey = Assert.Single(childModel.ForeignKeys);
            Assert.Equal(parentModel, foreignKey.PrincipalTable);
            Assert.Equal("ParentId", Assert.Single(foreignKey.Columns).Name);
            Assert.Equal("Id", Assert.Single(foreignKey.PrincipalColumns).Name);
            Assert.Single(childModel.Indexes, index => index.Columns.Count == 1
                && index.Columns[0].Name == "ParentId");
        }
        finally
        {
            if (created)
            {
                await DropTableAsync(context, helper, childTable, settings.Schema);
                await DropTableAsync(context, helper, parentTable, settings.Schema);
            }
        }
    }

    private static async Task DropTableAsync(
        ReverseModelContext context,
        ISqlGenerationHelper helper,
        string table,
        string schema)
    {
        var sql = "DROP TABLE " + helper.DelimitIdentifier(table, schema);
        await context.Database.ExecuteSqlRawAsync(sql);
    }

    private sealed class CollectingReporter : IOperationReporter
    {
        public List<string> Warnings { get; } = [];

        public void WriteError(string message) => throw new InvalidOperationException(message);

        public void WriteWarning(string message) => Warnings.Add(message);

        public void WriteInformation(string message)
        {
        }

        public void WriteVerbose(string message)
        {
        }
    }

    private sealed class ParentRow
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string? Name { get; set; }
        public bool Active { get; set; }
        public decimal Amount { get; set; }
        public DateTime CreatedAt { get; set; }
        public decimal? ComputedTotal { get; set; }
    }

    private sealed class ChildRow
    {
        public int Id { get; set; }
        public int ParentId { get; set; }
        public string Label { get; set; } = string.Empty;
    }

    private sealed class ReverseModelContext(
        DbContextOptions<ReverseModelContext> options,
        string parentTable,
        string childTable,
        KingbaseCompatibilityMode mode) : DbContext(options)
    {
        public DbSet<ParentRow> Parents => Set<ParentRow>();
        public DbSet<ChildRow> Children => Set<ChildRow>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<ParentRow>(entity =>
            {
                entity.ToTable(parentTable, table => table.HasComment("Parent fixture"));
                entity.HasKey(row => row.Id);
                entity.Property(row => row.Id).ValueGeneratedOnAdd();
                entity.Property(row => row.Code).HasMaxLength(20).IsRequired();
                entity.HasAlternateKey(row => row.Code);
                entity.Property(row => row.Name).HasMaxLength(40).HasComment("Display name");
                entity.Property(row => row.Active).HasDefaultValue(true);
                entity.Property(row => row.Amount).HasPrecision(12, 2);
                entity.Property(row => row.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
                if (mode != KingbaseCompatibilityMode.SqlServer)
                {
                    var computedSql = mode == KingbaseCompatibilityMode.MySql
                        ? "`Amount` * 2"
                        : "\"Amount\" * 2";
                    entity.Property(row => row.ComputedTotal).HasComputedColumnSql(computedSql, stored: true);
                }
                else
                {
                    entity.Ignore(row => row.ComputedTotal);
                }

                entity.HasIndex(row => row.Name);
            });

            modelBuilder.Entity<ChildRow>(entity =>
            {
                entity.ToTable(childTable);
                entity.HasKey(row => row.Id);
                entity.Property(row => row.Id).ValueGeneratedOnAdd();
                entity.Property(row => row.Label).HasMaxLength(50).IsRequired();
                entity.HasOne<ParentRow>()
                    .WithMany()
                    .HasForeignKey(row => row.ParentId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasIndex(row => row.ParentId);
            });
        }
    }
}
