using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kingbase.EntityFrameworkCore.Query;

internal sealed class KingbaseMemberTranslatorProvider : RelationalMemberTranslatorProvider
{
    public KingbaseMemberTranslatorProvider(
        RelationalMemberTranslatorProviderDependencies dependencies,
        IRelationalTypeMappingSource typeMappingSource,
        KingbaseCompatibilityMode mode)
        : base(dependencies)
        => AddTranslators(
        [
            new KingbaseMemberTranslator(dependencies.SqlExpressionFactory, typeMappingSource, mode)
        ]);
}

