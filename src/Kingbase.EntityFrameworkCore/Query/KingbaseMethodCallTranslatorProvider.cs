using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kingbase.EntityFrameworkCore.Query;

internal sealed class KingbaseMethodCallTranslatorProvider : RelationalMethodCallTranslatorProvider
{
    public KingbaseMethodCallTranslatorProvider(
        RelationalMethodCallTranslatorProviderDependencies dependencies,
        IRelationalTypeMappingSource typeMappingSource,
        KingbaseCompatibilityMode mode)
        : base(dependencies)
        => AddTranslators(
        [
            new KingbaseStringMethodTranslator(dependencies.SqlExpressionFactory, typeMappingSource, mode),
            new KingbaseMathMethodTranslator(dependencies.SqlExpressionFactory, typeMappingSource, mode),
            new KingbaseDateTimeMethodTranslator(dependencies.SqlExpressionFactory, typeMappingSource, mode),
            new KingbaseDbFunctionsTranslator(dependencies.SqlExpressionFactory, typeMappingSource)
        ]);
}
