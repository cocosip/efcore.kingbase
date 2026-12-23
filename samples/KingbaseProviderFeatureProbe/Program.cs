using System;
using System.Linq;
using System.Threading.Tasks;
using Kingbase.EntityFrameworkCore;
using KingbaseSamples;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Mode = Kingbase.EntityFrameworkCore.KingbaseCompatibilityMode;

namespace KingbaseProviderFeatureProbe;

internal static class Program
{
    private const string Usage =
        "Options: --list | [--mode all|postgresql|oracle|mysql|sqlserver] [--only text] [--dry-run] [--sync] [--help]";

    private static async Task<int> Main(string[] args)
    {
        var modeFilter = "all";
        var only = "";
        var list = false;
        var dryRun = false;
        var useAsync = true;
        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--list": list = true; break;
                case "--dry-run": dryRun = true; break;
                case "--sync": useAsync = false; break;
                case "--mode" when index + 1 < args.Length:
                    modeFilter = args[++index].ToLowerInvariant();
                    break;
                case "--only" when index + 1 < args.Length:
                    only = args[++index];
                    break;
                case "--help": Console.WriteLine(Usage); return 0;
                default: Console.Error.WriteLine(Usage); return 2;
            }
        }

        var modes = Enum.GetValues<Mode>()
            .Where(mode => modeFilter == "all"
                || mode.ToString().Equals(modeFilter, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        var steps = Scenarios.Steps
            .Where(step => step.Name.Contains(only, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (modes.Length == 0 || steps.Length == 0)
        {
            Console.Error.WriteLine("Select a valid mode and at least one matching scenario. Use --list to see scenario names.");
            return 2;
        }

        if (list)
        {
            foreach (var step in steps)
            {
                Console.WriteLine(step.Name);
            }

            return 0;
        }

        Console.WriteLine($"Kingbase EF Core feature sample ({(dryRun ? "offline DDL" : useAsync ? "live async" : "live sync")})");
        var passed = 0;
        var failed = 0;
        foreach (var mode in modes)
        foreach (var step in steps)
        {
            var stage = "connection and schema";
            try
            {
                var root = SampleDatabase.NewPrefix();
                var tableNames = Scenarios.TableSuffixes(step.Model)
                    .Select(suffix => root + suffix)
                    .ToArray();
                if (dryRun)
                {
                    stage = "generate DDL";
                    var options = new DbContextOptionsBuilder<Scenarios.Context>()
                        .UseKingbase(OfflineConnection(mode), mode)
                        .EnableKingbaseSchemaManagement("sample")
                        .EnableServiceProviderCaching(false)
                        .Options;
                    await using var context = Scenarios.Create(options, root, step.Model, mode);
                    var sql = context.Database.GenerateCreateScript();
                    foreach (var name in tableNames)
                    {
                        Assert.True(
                            sql.Contains(name, StringComparison.Ordinal),
                            $"Create script did not contain table {name}.");
                    }
                }
                else
                {
                    var connection = SampleDatabase.Connection(mode);
                    var schema = SampleDatabase.Schema(mode);
                    await SampleDatabase.WithOwnedTables(connection, mode, schema, tableNames, async owned =>
                    {
                        var options = new DbContextOptionsBuilder<Scenarios.Context>()
                            .UseKingbase(connection, mode)
                            .EnableKingbaseSchemaManagement(schema)
                            .EnableServiceProviderCaching(false)
                            .Options;
                        await using var context = Scenarios.Create(options, root, step.Model, mode);
                        var creator = context.GetService<IRelationalDatabaseCreator>();
                        stage = "create tables";
                        if (useAsync)
                        {
                            await creator.CreateTablesAsync();
                        }
                        else
                        {
                            creator.CreateTables();
                        }

                        foreach (var name in tableNames)
                        {
                            Assert.True(
                                await owned.ExistsAsync(name),
                                $"Table {name} was not observed in the catalog after CreateTables.");
                        }

                        await step.Run(context, useAsync, value => stage = value);
                        stage = "cleanup";
                    });
                }

                Console.WriteLine($"PASS {mode} {step.Name}");
                passed++;
            }
            catch (Exception error)
            {
                var description = error is SampleFailure or CheckFailedException
                    ? error.Message
                    : SampleDatabase.Describe(error);
                Console.Error.WriteLine($"FAIL {mode} {step.Name} [{stage}] {description}");
                failed++;
            }
        }

        Console.WriteLine($"{passed} passed, {failed} failed");
        return failed == 0 ? 0 : 1;
    }

    private static string OfflineConnection(Mode mode)
        => "Host=offline.invalid;Port=1;Database=test;Username=test;SSL Mode=Disable;Pooling=false;Compatibility Mode="
            + mode;
}
