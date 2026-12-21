using Kingbase.EntityFrameworkCore.Design;
using Kingbase.EntityFrameworkCore.Internal;
using Microsoft.Extensions.DependencyInjection;

[assembly: Microsoft.EntityFrameworkCore.Design.DesignTimeProviderServices("Kingbase.EntityFrameworkCore.Design.KingbaseDesignTimeServices")]

namespace Kingbase.EntityFrameworkCore.Design;

/// <summary>
///     Registers the provider's EF Core design-time services for migrations and reverse engineering.
/// </summary>
public sealed class KingbaseDesignTimeServices : Microsoft.EntityFrameworkCore.Design.IDesignTimeServices
{
    /// <summary>
    ///     Adds the Kingbase provider's design-time services to the service collection.
    /// </summary>
    /// <param name="serviceCollection">The design-time service collection.</param>
    public void ConfigureDesignTimeServices(IServiceCollection serviceCollection)
    {
        ArgumentNullException.ThrowIfNull(serviceCollection);

        // Mode-neutral design-time shell: provider SQL/type behavior is selected per scaffold
        // connection by KingbaseDatabaseModelFactory and KingbaseProviderConfigurationCodeGenerator.
        serviceCollection.AddEntityFrameworkKingbase(
            KingbaseCompatibilityMode.PostgreSql,
            schema: null,
            designTime: true);

#pragma warning disable EF1001 // The design services builder is EF's required provider extension point.
        new Microsoft.EntityFrameworkCore.Design.EntityFrameworkRelationalDesignServicesBuilder(serviceCollection)
            .TryAdd<
                Microsoft.EntityFrameworkCore.Scaffolding.IDatabaseModelFactory,
                KingbaseDatabaseModelFactory>()
            .TryAdd<
                Microsoft.EntityFrameworkCore.Scaffolding.IProviderConfigurationCodeGenerator,
                KingbaseProviderConfigurationCodeGenerator>()
            .TryAddCoreServices();
#pragma warning restore EF1001
#pragma warning disable EF1001 // IScaffoldingTypeMapper is the design-time extension point for provider-specific type interpretation.
        serviceCollection.AddSingleton<
            Microsoft.EntityFrameworkCore.Scaffolding.Internal.IScaffoldingTypeMapper,
            KingbaseScaffoldingTypeMapper>();
#pragma warning restore EF1001
    }
}
