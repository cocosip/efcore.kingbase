using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Kingbase.EntityFrameworkCore.Metadata.Conventions;

namespace Kingbase.EntityFrameworkCore.Metadata;

internal sealed class KingbaseModelValidator : RelationalModelValidator
{
    public KingbaseModelValidator(
        ModelValidatorDependencies dependencies,
        RelationalModelValidatorDependencies relationalDependencies)
        : base(dependencies, relationalDependencies)
    {
    }

    public override void Validate(IModel model, IDiagnosticsLogger<DbLoggerCategory.Model.Validation> logger)
    {
        base.Validate(model, logger);
        ValidateKingbaseModel(model);
    }

    private static void ValidateKingbaseModel(IModel model)
    {
        foreach (var entityType in model.GetEntityTypes())
        {
            if (entityType.FindPrimaryKey() is null)
            {
                throw new InvalidOperationException(
                    $"Entity type '{entityType.DisplayName()}' is keyless. Keyless/query-only mappings are P1 and are not supported in P0.");
            }

            var strategy = entityType.GetMappingStrategy();
            if (strategy is not null
                && !string.Equals(strategy, RelationalAnnotationNames.TphMappingStrategy, StringComparison.Ordinal))
            {
                throw new NotSupportedException(
                    $"Entity type '{entityType.DisplayName()}' uses mapping strategy '{strategy}'. Only TPH inheritance is supported in P0.");
            }

            if (entityType.GetMappingFragments().Any())
            {
                throw new NotSupportedException(
                    $"Entity type '{entityType.DisplayName()}' is split across multiple tables. Entity splitting is not supported in P0.");
            }

            foreach (var property in entityType.GetProperties())
            {
                if (property.ClrType == typeof(byte[])
                    && property.IsConcurrencyToken
                    && property.ValueGenerated == ValueGenerated.OnAddOrUpdate
                    && string.IsNullOrEmpty(property.GetComputedColumnSql()))
                {
                    throw new NotSupportedException(
                        $"Property '{entityType.DisplayName()}.{property.Name}' is a rowversion/concurrency token. Provider-generated rowversion columns are not supported in P0; use an application-managed concurrency token instead.");
                }
            }

            if (entityType.FindPrimaryKey() is { } primaryKey)
            {
                foreach (var property in primaryKey.Properties)
                {
                    if (property.ValueGenerated != ValueGenerated.OnAdd
                        || property.IsForeignKey())
                    {
                        continue;
                    }

                    var generatedStrategy = property.GetValueGenerationStrategy();
                    if (generatedStrategy is KingbaseValueGenerationStrategy.IdentityByDefault)
                    {
                        if (!KingbaseValueGenerationStrategyConvention.SupportsIdentity(property.ClrType))
                        {
                            throw new NotSupportedException(
                                $"Identity generation is not supported for key property '{property.Name}' of type '{property.ClrType.Name}'.");
                        }

                        if (property.FindAnnotation(RelationalAnnotationNames.DefaultValue) is not null
                            || property.FindAnnotation(RelationalAnnotationNames.DefaultValueSql) is not null)
                        {
                            throw new NotSupportedException(
                                $"Key property '{entityType.DisplayName()}.{property.Name}' cannot combine identity generation with a default value.");
                        }
                    }
                    else if (property.ClrType == typeof(ulong))
                    {
                        throw new NotSupportedException(
                            $"Keyless-generated ulong key '{entityType.DisplayName()}.{property.Name}' is not supported: numeric(20,0) cannot be identity. Set ValueGeneratedNever and supply the key.");
                    }
                }
            }
        }
    }
}
