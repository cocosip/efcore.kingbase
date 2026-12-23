using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kingbase.EntityFrameworkCore.Storage;

/// <summary>
///     Marks a query parameter as a primitive collection so EF can expand it to scalar parameters
///     (MultipleParameters mode). It is deliberately not a column store-type mapping and emits no
///     native array SQL; parameter-mode/native-array translation fails in the query translator.
/// </summary>
internal sealed class KingbasePrimitiveCollectionMapping : RelationalTypeMapping
{
    public KingbasePrimitiveCollectionMapping(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)]
        Type clrType,
        RelationalTypeMapping elementTypeMapping)
        : base(
            new RelationalTypeMappingParameters(
                new CoreTypeMappingParameters(clrType, elementMapping: elementTypeMapping),
                "kingbase_collection",
                StoreTypePostfix.None))
    {
    }

    public override Expression GenerateCodeLiteral(object value)
        => throw new NotSupportedException("Primitive collection literals are not supported in P0.");

    protected override RelationalTypeMapping Clone(RelationalTypeMappingParameters parameters)
        => parameters.CoreParameters.ElementTypeMapping is RelationalTypeMapping element
            ? new KingbasePrimitiveCollectionMapping(parameters.CoreParameters.ClrType, element)
            : throw new NotSupportedException("A primitive collection mapping requires an element mapping.");

    protected override string GenerateNonNullSqlLiteral(object value)
        => throw new NotSupportedException(
            "Primitive collections are expanded to scalar parameters by EF Core; native array/collection SQL is not supported in P0.");
}
