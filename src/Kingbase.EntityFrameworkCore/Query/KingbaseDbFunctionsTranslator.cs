using System.Reflection;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Query.SqlExpressions;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kingbase.EntityFrameworkCore.Query;

internal sealed class KingbaseDbFunctionsTranslator : IMethodCallTranslator
{
    private static readonly MethodInfo ConcatWsTwo = typeof(KingbaseDbFunctionsExtensions)
        .GetMethod(nameof(KingbaseDbFunctionsExtensions.KingbaseConcatWs), [typeof(DbFunctions), typeof(string), typeof(string), typeof(string)])!;

    private static readonly MethodInfo ConcatWsThree = typeof(KingbaseDbFunctionsExtensions)
        .GetMethod(nameof(KingbaseDbFunctionsExtensions.KingbaseConcatWs), [typeof(DbFunctions), typeof(string), typeof(string), typeof(string), typeof(string)])!;

    private static readonly MethodInfo Left = typeof(KingbaseDbFunctionsExtensions)
        .GetMethod(nameof(KingbaseDbFunctionsExtensions.KingbaseLeft), [typeof(DbFunctions), typeof(string), typeof(int)])!;

    private static readonly MethodInfo SplitPart = typeof(KingbaseDbFunctionsExtensions)
        .GetMethod(nameof(KingbaseDbFunctionsExtensions.KingbaseSplitPart), [typeof(DbFunctions), typeof(string), typeof(string), typeof(int)])!;

    private readonly ISqlExpressionFactory _sqlExpressionFactory;
    private readonly RelationalTypeMapping _stringMapping;

    public KingbaseDbFunctionsTranslator(
        ISqlExpressionFactory sqlExpressionFactory,
        IRelationalTypeMappingSource typeMappingSource)
    {
        _sqlExpressionFactory = sqlExpressionFactory;
        _stringMapping = typeMappingSource.FindMapping(typeof(string))!;
    }

    public SqlExpression? Translate(
        SqlExpression? instance,
        MethodInfo method,
        IReadOnlyList<SqlExpression> arguments,
        IDiagnosticsLogger<DbLoggerCategory.Query> logger)
    {
        if (method.DeclaringType != typeof(KingbaseDbFunctionsExtensions))
        {
            return null;
        }

        var actual = arguments.Count == method.GetParameters().Length
            ? arguments.Skip(1).ToArray()
            : arguments.ToArray();

        if (method == ConcatWsTwo || method == ConcatWsThree)
        {
            var sqlArguments = actual
                .Select(argument => _sqlExpressionFactory.ApplyDefaultTypeMapping(argument))
                .ToArray();
            return Function(
                "concat_ws",
                sqlArguments,
                nullable: true,
                propagateNullability: sqlArguments.Select((_, index) => index == 0).ToArray());
        }

        if (method == Left)
        {
            return Function(
                "left",
                actual.Select(argument => _sqlExpressionFactory.ApplyDefaultTypeMapping(argument)).ToArray(),
                nullable: true,
                propagateNullability: [true, true]);
        }

        if (method == SplitPart)
        {
            return Function(
                "split_part",
                actual.Select(argument => _sqlExpressionFactory.ApplyDefaultTypeMapping(argument)).ToArray(),
                nullable: true,
                propagateNullability: [true, true, true]);
        }

        return null;
    }

    private SqlExpression Function(
        string name,
        SqlExpression[] arguments,
        bool nullable,
        bool[] propagateNullability)
        => _sqlExpressionFactory.Function(
            name,
            arguments,
            nullable,
            propagateNullability,
            typeof(string),
            _stringMapping);
}
