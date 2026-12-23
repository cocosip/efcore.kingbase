using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Kingbase.EntityFrameworkCore.Metadata.Conventions;
using Kingbase.EntityFrameworkCore.Storage;

namespace Kingbase.EntityFrameworkCore.Metadata;

internal sealed class KingbaseModelValidator : RelationalModelValidator
{
    private readonly KingbaseCompatibilityMode _mode;

    public KingbaseModelValidator(
        ModelValidatorDependencies dependencies,
        RelationalModelValidatorDependencies relationalDependencies,
        KingbaseCompatibilityMode mode)
        : base(dependencies, relationalDependencies)
    {
        _mode = mode;
    }

    public override void Validate(IModel model, IDiagnosticsLogger<DbLoggerCategory.Model.Validation> logger)
    {
        base.Validate(model, logger);
        ValidateKingbaseModel(model, _mode);
    }

    private static void ValidateKingbaseModel(IModel model, KingbaseCompatibilityMode mode)
    {
        foreach (var entityType in model.GetEntityTypes())
        {
            foreach (var property in entityType.GetProperties())
            {
                var mappingMode = property.GetTypeMapping() switch
                {
                    KingbaseTypeMapping mapping => mapping.Mode,
                    KingbaseNativeTypeMapping native => native.Mode,
                    _ => (KingbaseCompatibilityMode?)null
                };
                if (mappingMode is { } actual && actual != mode)
                {
                    throw new InvalidOperationException(
                        $"Type mapping for property '{entityType.DisplayName()}.{property.Name}' was generated for "
                        + $"Kingbase compatibility mode '{actual}', but options select '{mode}'. "
                        + "Regenerate the compiled model for the configured mode.");
                }

                if (property.ClrType == typeof(byte[])
                    && property.IsConcurrencyToken
                    && property.ValueGenerated == ValueGenerated.OnAddOrUpdate
                    && string.IsNullOrEmpty(property.GetComputedColumnSql()))
                {
                    throw new NotSupportedException(
                        $"Property '{entityType.DisplayName()}.{property.Name}' is a rowversion/concurrency token. Provider-generated rowversion columns are not supported; use an application-managed concurrency token instead.");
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
