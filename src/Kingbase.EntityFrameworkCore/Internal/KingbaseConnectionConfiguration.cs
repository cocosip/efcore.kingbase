using System.Data.Common;
using KingbaseConnector;

namespace Kingbase.EntityFrameworkCore.Internal;

internal static class KingbaseConnectionConfiguration
{
    internal static void ValidateMode(KingbaseCompatibilityMode mode)
    {
        if (mode is not (KingbaseCompatibilityMode.PostgreSql
            or KingbaseCompatibilityMode.Oracle
            or KingbaseCompatibilityMode.MySql
            or KingbaseCompatibilityMode.SqlServer))
        {
            throw new ArgumentOutOfRangeException(
                nameof(mode),
                mode,
                "The compatibility mode is not defined by KingbaseCompatibilityMode.");
        }
    }

    internal static KingbaseConnector.KingbaseCompatibilityMode ToDriverMode(KingbaseCompatibilityMode mode)
        => mode switch
        {
            KingbaseCompatibilityMode.PostgreSql => KingbaseConnector.KingbaseCompatibilityMode.PostgreSql,
            KingbaseCompatibilityMode.Oracle => KingbaseConnector.KingbaseCompatibilityMode.Oracle,
            KingbaseCompatibilityMode.MySql => KingbaseConnector.KingbaseCompatibilityMode.MySql,
            KingbaseCompatibilityMode.SqlServer => KingbaseConnector.KingbaseCompatibilityMode.SqlServer,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "The compatibility mode is not defined.")
        };

    internal static string NormalizeProviderConnectionString(
        string connectionString,
        KingbaseCompatibilityMode mode)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        ValidateMode(mode);

        KingbaseConnectionStringBuilder builder;
        try
        {
            builder = new KingbaseConnectionStringBuilder(connectionString);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException)
        {
            throw new ArgumentException(
                "The Kingbase connection string is invalid.",
                nameof(connectionString),
                ex);
        }

        var driverMode = ToDriverMode(mode);
        if (builder.CompatibilityMode is not KingbaseConnector.KingbaseCompatibilityMode.Auto
            && builder.CompatibilityMode != driverMode)
        {
            throw new ArgumentException(
                $"The connection string configures a compatibility mode that conflicts with the selected provider mode '{mode}'.",
                nameof(connectionString));
        }

        builder.CompatibilityMode = driverMode;
        return builder.ConnectionString;
    }

    internal static void ValidateSuppliedConnection(
        DbConnection connection,
        KingbaseCompatibilityMode mode)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ValidateMode(mode);

        if (connection is not KingbaseConnection)
        {
            throw new ArgumentException(
                "UseKingbase(DbConnection, ...) requires a KingbaseConnector.KingbaseConnection.",
                nameof(connection));
        }

        KingbaseConnectionStringBuilder builder;
        try
        {
            builder = new KingbaseConnectionStringBuilder(connection.ConnectionString);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException)
        {
            throw new ArgumentException(
                "The supplied KingbaseConnection has an invalid connection string.",
                nameof(connection),
                ex);
        }

        if (builder.CompatibilityMode == KingbaseConnector.KingbaseCompatibilityMode.Auto)
        {
            throw new ArgumentException(
                $"A caller-supplied KingbaseConnection must configure an explicit Compatibility Mode matching the selected provider mode '{mode}'.",
                nameof(connection));
        }

        if (builder.CompatibilityMode != ToDriverMode(mode))
        {
            throw new ArgumentException(
                $"The supplied KingbaseConnection configures a compatibility mode that conflicts with the selected provider mode '{mode}'.",
                nameof(connection));
        }
    }

    internal static void ValidateSchema(string schema)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);
        if (schema.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("The schema name cannot contain NUL.", nameof(schema));
        }
    }

    internal static KingbaseCompatibilityMode ParseExplicitMode(
        KingbaseConnectionStringBuilder builder)
        => builder.CompatibilityMode switch
        {
            KingbaseConnector.KingbaseCompatibilityMode.PostgreSql => KingbaseCompatibilityMode.PostgreSql,
            KingbaseConnector.KingbaseCompatibilityMode.Oracle => KingbaseCompatibilityMode.Oracle,
            KingbaseConnector.KingbaseCompatibilityMode.MySql => KingbaseCompatibilityMode.MySql,
            KingbaseConnector.KingbaseCompatibilityMode.SqlServer => KingbaseCompatibilityMode.SqlServer,
            _ => throw new InvalidOperationException(
                "Design-time tooling requires the connection string to contain an explicit Compatibility Mode=PostgreSql|Oracle|MySql|SqlServer value. Missing or Auto mode is not accepted because generated code needs a fixed mode.")
        };
}
