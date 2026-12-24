using System;
using System.Linq;
using System.Text.RegularExpressions;
using Kingbase.EntityFrameworkCore;
using KingbaseSamples;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Mode = Kingbase.EntityFrameworkCore.KingbaseCompatibilityMode;

namespace KingbaseProviderValidation;

public sealed class Journal
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Notes { get; set; }
}

public sealed class JournalLine
{
    public int JournalId { get; set; }
    public int Number { get; set; }
    public string Code { get; set; } = string.Empty;
}

public sealed class JournalContext : DbContext
{
    private readonly MigrationProfile _profile;

    internal JournalContext(DbContextOptions<JournalContext> options, MigrationProfile profile)
        : base(options)
    {
        _profile = profile;
    }

    public DbSet<Journal> Entries => Set<Journal>();

    public DbSet<JournalLine> Lines => Set<JournalLine>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        var journal = model.Entity<Journal>().ToTable(_profile.Prefix + "J");
        journal.HasKey(entry => entry.Id);
        journal.Property(entry => entry.Id).ValueGeneratedNever();
        journal.Property(entry => entry.Title).HasMaxLength(60).IsRequired();
        if (_profile.Revision == 1)
        {
            journal.Ignore(entry => entry.Notes);
        }
        else
        {
            journal.Property(entry => entry.Notes).HasMaxLength(80);
        }

        var line = model.Entity<JournalLine>().ToTable(_profile.Prefix + "L");
        line.HasKey(entry => new { entry.JournalId, entry.Number });
        line.Property(entry => entry.Number).ValueGeneratedNever();
        line.Property(entry => entry.Code).HasMaxLength(24).IsRequired();
        line.HasIndex(entry => entry.Code).IsUnique();
        line.HasOne<Journal>().WithMany().HasForeignKey(entry => entry.JournalId);
    }
}

public sealed class JournalFactory : IDesignTimeDbContextFactory<JournalContext>
{
    public JournalContext CreateDbContext(string[] args)
    {
        var profile = MigrationProfile.Parse(args);
        var schema = SampleDatabase.TrySchema(profile.Mode) ?? "sample";
        var connection = "Host=offline.invalid;Port=1;Database=test;Username=test;SSL Mode=Disable;Pooling=false;Compatibility Mode="
            + profile.Mode;
        return profile.Create(connection, schema);
    }
}

internal sealed record MigrationProfile(Mode Mode, string Prefix, int Revision)
{
    internal static MigrationProfile Parse(string[] args)
    {
        if (!args.Contains("--mode", StringComparer.Ordinal)
            && Environment.GetEnvironmentVariable("KINGBASE_SAMPLE_MODE") is { Length: > 0 } environmentMode
            && Environment.GetEnvironmentVariable("KINGBASE_SAMPLE_PREFIX") is { Length: > 0 } environmentPrefix)
        {
            // dotnet ef migrations bundle does not forward design-time `--` arguments.
            args = ["--mode", environmentMode, "--prefix", environmentPrefix];
        }

        Mode? mode = null;
        string? prefix = null;
        var revision = 2;
        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--mode" when index + 1 < args.Length:
                    var name = args[++index];
                    mode = name.Equals("PostgreSql", StringComparison.OrdinalIgnoreCase) ? Mode.PostgreSql
                        : name.Equals("Oracle", StringComparison.OrdinalIgnoreCase) ? Mode.Oracle
                        : name.Equals("MySql", StringComparison.OrdinalIgnoreCase) ? Mode.MySql
                        : name.Equals("SqlServer", StringComparison.OrdinalIgnoreCase) ? Mode.SqlServer
                        : null;
                    break;
                case "--prefix" when index + 1 < args.Length:
                    prefix = args[++index];
                    break;
                case "--revision" when index + 1 < args.Length && int.TryParse(args[index + 1], out revision):
                    index++;
                    break;
                default:
                    throw new SampleFailure("Invalid migration sample option. Run Run-Migrations.ps1 -Help.");
            }
        }

        if (mode is null || prefix is null || !Regex.IsMatch(prefix, "\\Akfs_[0-9a-f]{20}\\z") || revision is not (1 or 2))
        {
            throw new SampleFailure(
                "Provide PostgreSql, Oracle, MySql or SqlServer, a lowercase kfs_ sample prefix and model revision 1 or 2. Run Run-Migrations.ps1 -Help.");
        }

        return new MigrationProfile(mode.Value, prefix, revision);
    }

    internal JournalContext Create(string connection, string schema)
    {
        var builder = new DbContextOptionsBuilder<JournalContext>()
            .EnableServiceProviderCaching(false)
            .UseKingbase(connection, Mode)
            .EnableKingbaseSchemaManagement(schema);
        // EF's relational options extension is used from this standalone sample only to give the
        // sample its own history table; remove it if the provider later exposes a public option.
        var relational = builder.Options.Extensions.OfType<RelationalOptionsExtension>().Single();
        var customHistory = relational
            .WithMigrationsHistoryTableName(Prefix + "H")
            .WithMigrationsHistoryTableSchema(schema);
        ((IDbContextOptionsBuilderInfrastructure)builder).AddOrUpdateExtension(customHistory);
        return new JournalContext(builder.Options, this);
    }
}
