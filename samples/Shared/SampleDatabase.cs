using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using KingbaseConnector;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Mode = Kingbase.EntityFrameworkCore.KingbaseCompatibilityMode;

namespace KingbaseSamples;

internal static class SampleDatabase
{
    internal static string ModeName(Mode mode) => mode switch
    {
        Mode.PostgreSql => "PostgreSql",
        Mode.Oracle => "Oracle",
        Mode.MySql => "MySql",
        Mode.SqlServer => "SqlServer",
        _ => throw new ArgumentOutOfRangeException(nameof(mode))
    };

    internal static string Connection(Mode mode)
    {
        var modeName = ModeName(mode);
        var key = $"ConnectionStrings:Kingbase{modeName}";
        var configured = Configuration()[key];
        if (string.IsNullOrWhiteSpace(configured))
        {
            throw new SampleFailure($"Missing User Secret '{key}'.");
        }

        var builder = new KingbaseConnectionStringBuilder(configured);
        if (builder.CompatibilityMode == KingbaseCompatibilityMode.Auto
            || !string.Equals(builder.CompatibilityMode.ToString(), modeName, StringComparison.OrdinalIgnoreCase))
        {
            throw new SampleFailure(
                $"User Secret '{key}' must carry explicit Compatibility Mode={modeName} matching --mode.");
        }

        return configured;
    }

    internal static string? TrySchema(Mode mode)
    {
        var configuration = Configuration();
        var modeName = ModeName(mode);
        return configuration[$"Kingbase:Schema:{modeName}"] ?? configuration["Kingbase:Schema"];
    }

    internal static string Schema(Mode mode)
        => TrySchema(mode)
            ?? throw new SampleFailure(
                $"Missing User Secret 'Kingbase:Schema:{ModeName(mode)}' or 'Kingbase:Schema'.");

    internal static string NewPrefix()
        => "kfs_" + Guid.NewGuid().ToString("N")[..20];

    internal static string Describe(Exception error)
    {
        if (error is AggregateException multiple)
        {
            return string.Join(" | ", multiple.InnerExceptions.Select(Describe));
        }

        if (error is SampleFailure or CheckFailedException)
        {
            return error.Message;
        }

        var details = new List<string>();
        for (Exception? current = error; current is not null; current = current.InnerException)
        {
            details.Add(current is KingbaseException driver
                ? $"{current.GetType().Name} (SQLSTATE {driver.SqlState})"
                : current.GetType().Name);
        }

        return string.Join(" / ", details);
    }

    internal static async Task WithOwnedTables(
        string connection,
        Mode mode,
        string schema,
        string[] creationOrderNames,
        Func<OwnedTables, Task> run)
    {
        await using var catalog = new DbContext(new DbContextOptionsBuilder().UseKingbase(connection, mode).Options);
        var helper = catalog.GetService<ISqlGenerationHelper>();
        var scopeSql = "SELECT current_schema() AS " + helper.DelimitIdentifier("Value");
        var sessionSchema = (await catalog.Database.SqlQueryRaw<string>(scopeSql).ToListAsync()).SingleOrDefault()
            ?? throw new SampleFailure("Select a database or schema with a configured current_schema() before running the sample.");
        if (!string.Equals(sessionSchema, schema, StringComparison.Ordinal))
        {
            throw new SampleFailure(
                $"Session current schema '{sessionSchema}' does not match configured Kingbase:Schema '{schema}'. No sample table was created.");
        }

        var owned = new OwnedTables(catalog, helper);
        foreach (var name in creationOrderNames)
        {
            if (await owned.ExistsAsync(name))
            {
                throw new SampleFailure($"Sample object {name} already exists. Use a fresh prefix.");
            }
        }

        Exception? primaryFailure = null;
        try
        {
            await run(owned);
        }
        catch (Exception error)
        {
            primaryFailure = error;
            throw;
        }
        finally
        {
            var cleanupFailures = new List<Exception>();
            foreach (var name in creationOrderNames.Reverse())
            {
                try
                {
                    if (await owned.ExistsAsync(name))
                    {
#pragma warning disable EF1003 // Identifiers are generated KFS_ sample names quoted by the provider helper.
                        await catalog.Database.ExecuteSqlRawAsync("DROP TABLE " + helper.DelimitIdentifier(name));
#pragma warning restore EF1003
                    }

                    if (await owned.ExistsAsync(name))
                    {
                        throw new SampleFailure("Table still exists after cleanup.");
                    }
                }
                catch (Exception error)
                {
                    cleanupFailures.Add(new SampleFailure($"Cleanup failed for {name}: {Describe(error)}"));
                }
            }

            if (cleanupFailures.Count != 0)
            {
                if (primaryFailure is not null)
                {
                    cleanupFailures.Insert(0, primaryFailure);
                }

                throw new AggregateException(cleanupFailures);
            }
        }
    }

    private static IConfigurationRoot Configuration()
        => new ConfigurationBuilder().AddUserSecrets<OwnedTables>(optional: true).Build();
}

internal sealed class OwnedTables(DbContext catalog, ISqlGenerationHelper helper)
{
    internal async Task<bool> ExistsAsync(string name)
    {
        var value = helper.DelimitIdentifier("Value");
#pragma warning disable EF1003 // The catalog statement is fixed metadata SQL with a bound object-name parameter.
        var sql = "SELECT c.relname AS " + value
            + " FROM pg_catalog.pg_class c"
            + " JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace"
            + " WHERE n.nspname = current_schema()"
            + " AND c.relkind IN ('r', 'p')"
            + " AND c.relname = {0}";
        return (await catalog.Database.SqlQueryRaw<string>(sql, name).ToListAsync()).Count != 0;
#pragma warning restore EF1003
    }
}

internal sealed class SampleFailure(string message) : Exception(message);

internal sealed class CheckFailedException(string message) : Exception(message);
