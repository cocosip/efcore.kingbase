#pragma warning disable EF1001 // Design-time scaffolding contracts are EF internal APIs by design.
using Microsoft.EntityFrameworkCore.Scaffolding.Internal;

namespace Kingbase.EntityFrameworkCore.Design;

internal sealed class KingbaseScaffoldingTypeMapper : IScaffoldingTypeMapper
{
    public TypeScaffoldingInfo? FindMapping(
        string storeType,
        bool keyOrIndex,
        bool rowVersion,
        Type? clrType = null)
    {
        // The database model factory has already resolved the provider-specific CLR type.
        // Never infer that the CLR type fully describes the store type: the generated model
        // always keeps an explicit HasColumnType so mode-specific facets survive scaffolding.
        return clrType is null
            ? null
            : new TypeScaffoldingInfo(
                clrType,
                inferred: false,
                scaffoldUnicode: null,
                scaffoldMaxLength: null,
                scaffoldFixedLength: null,
                scaffoldPrecision: null,
                scaffoldScale: null);
    }
}
#pragma warning restore EF1001

