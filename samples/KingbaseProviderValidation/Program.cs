using System;
using System.Linq;
using System.Threading.Tasks;
using Kingbase.EntityFrameworkCore;
using KingbaseSamples;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace KingbaseProviderValidation;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        var stage = "configuration";
        try
        {
            var profile = MigrationProfile.Parse(args);
            Require(profile.Revision == 2, "Execute the sample with model revision 2.");
            var mode = profile.Mode;
            var connection = SampleDatabase.Connection(mode);
            var schema = SampleDatabase.Schema(mode);
            var history = profile.Prefix + "H";
            var journal = profile.Prefix + "J";
            var line = profile.Prefix + "L";
            var tables = new[] { history, journal, line };
            Console.WriteLine($"Kingbase EF Core migration sample ({mode})");

            stage = "connect and validate object scope";
            await SampleDatabase.WithOwnedTables(connection, mode, schema, tables, async owned =>
            {
                await using var before = (profile with { Revision = 1 }).Create(connection, schema);
                await using var after = profile.Create(connection, schema);
                var migrations = after.Database.GetMigrations().ToArray();
                Require(migrations.Length == 2
                    && migrations[0].EndsWith("_InitialJournal", StringComparison.Ordinal)
                    && migrations[1].EndsWith("_AddJournalNotes", StringComparison.Ordinal),
                    "Generate both migrations with Run-Migrations.ps1.");

                stage = "apply initial migration and insert rows";
                var first = migrations[0];
                Require((await before.Database.GetPendingMigrationsAsync()).SequenceEqual(migrations),
                    "Expected two pending migrations.");
                await before.GetService<IMigrator>().MigrateAsync(first, default);
                before.Entries.Add(new Journal { Id = 1, Title = "kept across schema changes" });
                before.Lines.Add(new JournalLine { JournalId = 1, Number = 1, Code = "first-line" });
                await before.SaveChangesAsync();
                before.ChangeTracker.Clear();
                Passed(mode, stage);

                stage = "apply upgrade and verify existing data and new column";
                await after.Database.MigrateAsync();
                var row = await after.Entries.AsNoTracking().SingleAsync();
                Require(row.Title == "kept across schema changes" && row.Notes is null,
                    "Upgrade must preserve the original row.");
                Require(
                    await after.Lines.AsNoTracking().AnyAsync(entry => entry.Code == "first-line" && entry.JournalId == row.Id),
                    "Upgrade must preserve the related row.");
                row.Notes = "stored after upgrade";
                after.Entries.Update(row);
                await after.SaveChangesAsync();
                after.ChangeTracker.Clear();
                Require(
                    await after.Entries.AsNoTracking().AnyAsync(entry => entry.Notes == "stored after upgrade"),
                    "New column must round-trip.");
                Passed(mode, stage);

                stage = "roll back upgrade, preserve row and reapply twice";
                await before.GetService<IMigrator>().MigrateAsync(first, default);
                Require((await before.Database.GetAppliedMigrationsAsync()).SequenceEqual([first]),
                    "Rollback must remove the second history row.");
                Require(
                    await before.Entries.AsNoTracking().AnyAsync(entry => entry.Id == 1 && entry.Title == "kept across schema changes"),
                    "Rollback must preserve the journal row.");
                Require(
                    await before.Lines.AsNoTracking().AnyAsync(entry =>
                        entry.Number == 1 && entry.JournalId == 1 && entry.Code == "first-line"),
                    "Rollback must preserve the related row and relationship.");
                await after.Database.MigrateAsync();
                await after.Database.MigrateAsync();
                Require((await after.Database.GetAppliedMigrationsAsync()).SequenceEqual(migrations),
                    "Reapply must record exactly two migrations.");
                after.ChangeTracker.Clear();
                Require(
                    await after.Entries.AsNoTracking().AnyAsync(entry => entry.Id == 1 && entry.Notes == null),
                    "Reapply must recreate the nullable column.");
                Passed(mode, stage);

                stage = "roll back to zero";
                await after.GetService<IMigrator>().MigrateAsync("0", default);
                Require(!(await after.Database.GetAppliedMigrationsAsync()).Any(), "Expected an empty migration history.");
                Require(
                    !await owned.ExistsAsync(journal) && !await owned.ExistsAsync(line),
                    "Rollback to zero must drop both application tables.");
                Passed(mode, stage);
                stage = "cleanup";
            });

            Passed(mode, stage);
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"FAIL [{stage}] {SampleDatabase.Describe(error)}");
            return 1;
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new SampleFailure(message);
        }
    }

    private static void Passed(KingbaseCompatibilityMode mode, string stage)
        => Console.WriteLine($"PASS {mode} {stage}");
}
