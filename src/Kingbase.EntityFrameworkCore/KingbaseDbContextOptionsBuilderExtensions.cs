using System.Data.Common;
using Kingbase.EntityFrameworkCore;
using Kingbase.EntityFrameworkCore.Internal;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace Microsoft.EntityFrameworkCore;

/// <summary>
///     Kingbase provider configuration methods for <see cref="DbContextOptionsBuilder" />.
/// </summary>
public static class KingbaseDbContextOptionsBuilderExtensions
{
    /// <summary>
    ///     Configures the context to connect to KingbaseES with a connection string and an explicit compatibility mode.
    /// </summary>
    public static DbContextOptionsBuilder UseKingbase(
        this DbContextOptionsBuilder optionsBuilder,
        string? connectionString,
        KingbaseCompatibilityMode compatibilityMode)
    {
        ArgumentNullException.ThrowIfNull(optionsBuilder);
        KingbaseConnectionConfiguration.ValidateMode(compatibilityMode);

        var normalized = connectionString is null
            ? null
            : KingbaseConnectionConfiguration.NormalizeProviderConnectionString(connectionString, compatibilityMode);

        var extension = GetOrCreateExtension(optionsBuilder)
            .WithCompatibilityMode(compatibilityMode);
        extension = (KingbaseOptionsExtension)extension.WithConnectionString(normalized);

        ((IDbContextOptionsBuilderInfrastructure)optionsBuilder).AddOrUpdateExtension(extension);
        return optionsBuilder;
    }

    /// <summary>
    ///     Configures the context to connect to KingbaseES with a connection string and an explicit compatibility mode.
    /// </summary>
    public static DbContextOptionsBuilder<TContext> UseKingbase<TContext>(
        this DbContextOptionsBuilder<TContext> optionsBuilder,
        string? connectionString,
        KingbaseCompatibilityMode compatibilityMode)
        where TContext : DbContext
        => (DbContextOptionsBuilder<TContext>)UseKingbase(
            (DbContextOptionsBuilder)optionsBuilder,
            connectionString,
            compatibilityMode);

    /// <summary>
    ///     Configures the context to use a caller-supplied <see cref="KingbaseConnector.KingbaseConnection" />.
    /// </summary>
    public static DbContextOptionsBuilder UseKingbase(
        this DbContextOptionsBuilder optionsBuilder,
        DbConnection connection,
        KingbaseCompatibilityMode compatibilityMode)
    {
        ArgumentNullException.ThrowIfNull(optionsBuilder);
        ArgumentNullException.ThrowIfNull(connection);
        KingbaseConnectionConfiguration.ValidateSuppliedConnection(connection, compatibilityMode);

        var extension = GetOrCreateExtension(optionsBuilder)
            .WithCompatibilityMode(compatibilityMode);
        extension = (KingbaseOptionsExtension)extension.WithConnection(connection);

        ((IDbContextOptionsBuilderInfrastructure)optionsBuilder).AddOrUpdateExtension(extension);
        return optionsBuilder;
    }

    /// <summary>
    ///     Configures the context to use a caller-supplied <see cref="KingbaseConnector.KingbaseConnection" />.
    /// </summary>
    public static DbContextOptionsBuilder<TContext> UseKingbase<TContext>(
        this DbContextOptionsBuilder<TContext> optionsBuilder,
        DbConnection connection,
        KingbaseCompatibilityMode compatibilityMode)
        where TContext : DbContext
        => (DbContextOptionsBuilder<TContext>)UseKingbase(
            (DbContextOptionsBuilder)optionsBuilder,
            connection,
            compatibilityMode);

    /// <summary>
    ///     Opts into provider-managed DDL in one pre-provisioned schema. The provider never creates or drops a schema.
    /// </summary>
    public static DbContextOptionsBuilder EnableKingbaseSchemaManagement(
        this DbContextOptionsBuilder optionsBuilder,
        string schema)
    {
        ArgumentNullException.ThrowIfNull(optionsBuilder);
        KingbaseConnectionConfiguration.ValidateSchema(schema);

        var extension = GetOrCreateExtension(optionsBuilder).WithSchemaManagementScope(schema);
        ((IDbContextOptionsBuilderInfrastructure)optionsBuilder).AddOrUpdateExtension(extension);
        return optionsBuilder;
    }

    /// <summary>
    ///     Opts into provider-managed DDL in one pre-provisioned schema. The provider never creates or drops a schema.
    /// </summary>
    public static DbContextOptionsBuilder<TContext> EnableKingbaseSchemaManagement<TContext>(
        this DbContextOptionsBuilder<TContext> optionsBuilder,
        string schema)
        where TContext : DbContext
        => (DbContextOptionsBuilder<TContext>)EnableKingbaseSchemaManagement(
            (DbContextOptionsBuilder)optionsBuilder,
            schema);

    /// <summary>
    ///     Returns <see langword="true" /> only when the context is configured with the Kingbase provider.
    /// </summary>
    public static bool IsKingbase(this DatabaseFacade databaseFacade)
    {
        ArgumentNullException.ThrowIfNull(databaseFacade);
        try
        {
            return string.Equals(
                databaseFacade.ProviderName,
                typeof(KingbaseDbContextOptionsBuilderExtensions).Assembly.GetName().Name,
                StringComparison.Ordinal);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static KingbaseOptionsExtension GetOrCreateExtension(DbContextOptionsBuilder optionsBuilder)
        => optionsBuilder.Options.FindExtension<KingbaseOptionsExtension>() ?? new KingbaseOptionsExtension();
}
