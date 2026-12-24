using Kingbase.EntityFrameworkCore.Metadata.Conventions;
using Kingbase.EntityFrameworkCore.Metadata;
using Kingbase.EntityFrameworkCore.Diagnostics;
using Kingbase.EntityFrameworkCore.Design;
using Kingbase.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Design;
using Kingbase.EntityFrameworkCore.Query;
using Kingbase.EntityFrameworkCore.Storage;
using Kingbase.EntityFrameworkCore.Update;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata.Conventions.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore.Update;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore.ValueGeneration;
using Kingbase.EntityFrameworkCore.ValueGeneration;

namespace Kingbase.EntityFrameworkCore.Internal;

internal static class KingbaseServiceCollectionExtensions
{
    internal static IServiceCollection AddEntityFrameworkKingbase(
        this IServiceCollection services,
        KingbaseCompatibilityMode mode,
        string? schema,
        bool designTime = false)
    {
        ArgumentNullException.ThrowIfNull(services);

        var builder = new EntityFrameworkRelationalServicesBuilder(services)
            .TryAdd<LoggingDefinitions, KingbaseLoggingDefinitions>()
            .TryAdd<IDatabaseProvider, DatabaseProvider<KingbaseOptionsExtension>>()
            .TryAdd<IRelationalAnnotationProvider, KingbaseAnnotationProvider>()
            .TryAdd<IRelationalTypeMappingSource>(
                provider => new KingbaseTypeMappingSource(
                    provider.GetRequiredService<TypeMappingSourceDependencies>(),
                    provider.GetRequiredService<RelationalTypeMappingSourceDependencies>(),
                    mode))
            .TryAdd<ISqlGenerationHelper>(
                provider => new KingbaseSqlGenerationHelper(
                    provider.GetRequiredService<RelationalSqlGenerationHelperDependencies>(),
                    mode))
            .TryAdd<IRelationalConnection, KingbaseRelationalConnection>()
            .TryAdd<IUpdateSqlGenerator>(
                provider => new KingbaseUpdateSqlGenerator(
                    provider.GetRequiredService<UpdateSqlGeneratorDependencies>()))
            .TryAdd<IModificationCommandBatchFactory, KingbaseModificationCommandBatchFactory>()
            .TryAdd<IRelationalCommandBuilderFactory>(
                provider => new KingbaseRelationalCommandBuilderFactory(
                    provider.GetRequiredService<RelationalCommandBuilderDependencies>(),
                    mode))
            .TryAdd<IExecutionStrategyFactory, KingbaseExecutionStrategyFactory>()
            .TryAdd<IRelationalDatabaseCreator>(
                provider => new KingbaseDatabaseCreator(
                    provider.GetRequiredService<RelationalDatabaseCreatorDependencies>(),
                    new KingbaseSchemaGuard(provider.GetRequiredService<IRelationalConnection>(), mode, schema),
                    mode))
            .TryAdd<IMigrationsSqlGenerator>(
                provider => new KingbaseMigrationsSqlGenerator(
                    provider.GetRequiredService<MigrationsSqlGeneratorDependencies>(),
                    new KingbaseSchemaGuard(provider.GetRequiredService<IRelationalConnection>(), mode, schema),
                    mode))
            .TryAdd<IMigrationCommandExecutor, KingbaseMigrationCommandExecutor>()
            .TryAdd<IHistoryRepository>(
                provider => new KingbaseHistoryRepository(
                    provider.GetRequiredService<HistoryRepositoryDependencies>(),
                    new KingbaseSchemaGuard(provider.GetRequiredService<IRelationalConnection>(), mode, schema),
                    mode,
                    schema,
                    provider.GetRequiredService<IRelationalTypeMappingSource>()))
            .TryAdd<IQuerySqlGeneratorFactory>(
                provider => new KingbaseQuerySqlGeneratorFactory(
                    provider.GetRequiredService<QuerySqlGeneratorDependencies>(),
                    mode))
            .TryAdd<IQueryCompilationContextFactory>(
                provider => new KingbaseQueryCompilationContextFactory(
                    provider.GetRequiredService<QueryCompilationContextDependencies>(),
                    provider.GetRequiredService<RelationalQueryCompilationContextDependencies>()))
            .TryAdd<IModelCacheKeyFactory>(
                provider => new KingbaseModelCacheKeyFactory(
                    provider.GetRequiredService<ModelCacheKeyFactoryDependencies>(),
                    mode))
            .TryAdd<IMethodCallTranslatorProvider>(
                provider => new KingbaseMethodCallTranslatorProvider(
                    provider.GetRequiredService<RelationalMethodCallTranslatorProviderDependencies>(),
                    provider.GetRequiredService<IRelationalTypeMappingSource>(),
                    mode))
            .TryAdd<IMemberTranslatorProvider>(
                provider => new KingbaseMemberTranslatorProvider(
                    provider.GetRequiredService<RelationalMemberTranslatorProviderDependencies>(),
                    provider.GetRequiredService<IRelationalTypeMappingSource>(),
                    mode))
            .TryAdd<IProviderConventionSetBuilder>(
                provider => new KingbaseConventionSetBuilder(
                    provider.GetRequiredService<ProviderConventionSetBuilderDependencies>(),
                    provider.GetRequiredService<RelationalConventionSetBuilderDependencies>(),
                    mode))
            .TryAdd<IValueGeneratorSelector>(
                provider => new KingbaseValueGeneratorSelector(
                    provider.GetRequiredService<ValueGeneratorSelectorDependencies>(),
                    provider.GetRequiredService<IRelationalConnection>(),
                    provider.GetRequiredService<ISqlGenerationHelper>(),
                    schema));

        if (designTime)
        {
            builder.TryAdd<IModelValidator, KingbaseDesignTimeModelValidator>();
        }
        else
        {
            builder.TryAdd<IModelValidator>(
                provider => new KingbaseModelValidator(
                    provider.GetRequiredService<ModelValidatorDependencies>(),
                    provider.GetRequiredService<RelationalModelValidatorDependencies>(),
                    mode));
        }

        builder.TryAddCoreServices();
        return services;
    }
}
