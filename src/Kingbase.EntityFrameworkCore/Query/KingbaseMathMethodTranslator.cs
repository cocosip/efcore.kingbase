using System.Reflection;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Query.SqlExpressions;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kingbase.EntityFrameworkCore.Query;

internal sealed class KingbaseMathMethodTranslator : IMethodCallTranslator
{
    private readonly ISqlExpressionFactory _sqlExpressionFactory;
    private readonly IRelationalTypeMappingSource _typeMappingSource;
    private readonly KingbaseCompatibilityMode _mode;

    public KingbaseMathMethodTranslator(
        ISqlExpressionFactory sqlExpressionFactory,
        IRelationalTypeMappingSource typeMappingSource,
        KingbaseCompatibilityMode mode)
    {
        _sqlExpressionFactory = sqlExpressionFactory;
        _typeMappingSource = typeMappingSource;
        _mode = mode;
    }

    public SqlExpression? Translate(
        SqlExpression? instance,
        MethodInfo method,
        IReadOnlyList<SqlExpression> arguments,
        IDiagnosticsLogger<DbLoggerCategory.Query> logger)
    {
        if (method.DeclaringType == typeof(decimal) && method.Name == nameof(decimal.Round))
        {
            return BankersRound(arguments, method);
        }

        if (instance is not null || method.DeclaringType != typeof(Math))
        {
            return null;
        }

        return method.Name switch
        {
            nameof(Math.Abs) => Unary("ABS", arguments, method),
            nameof(Math.Ceiling) => Unary(
                _mode == KingbaseCompatibilityMode.Oracle || _mode == KingbaseCompatibilityMode.MySql
                    ? "CEIL"
                    : "CEILING",
                arguments,
                method),
            nameof(Math.Floor) => Unary("FLOOR", arguments, method),
            nameof(Math.Truncate) => Truncate(arguments, method),
            nameof(Math.Pow) => Binary(_mode == KingbaseCompatibilityMode.MySql ? "POW" : "POWER", arguments, method),
            nameof(Math.Sqrt) => Unary("SQRT", arguments, method),
            nameof(Math.Round) => BankersRound(arguments, method),
            _ => null
        };
    }

    private SqlExpression? BankersRound(IReadOnlyList<SqlExpression> arguments, MethodInfo method)
    {
        if (arguments.Count != 1
            || arguments[0].Type != typeof(decimal)
            || method.ReturnType != typeof(decimal))
        {
            return null;
        }

        var mapping = _typeMappingSource.FindMapping(typeof(decimal))!;
        var value = _sqlExpressionFactory.ApplyDefaultTypeMapping(arguments[0]);
        var truncated = TruncateExpression(value, mapping);
        var fraction = Abs(_sqlExpressionFactory.Subtract(value, truncated), mapping);
        var integerPart = Abs(truncated, mapping);
        var two = _sqlExpressionFactory.Constant(2m, mapping);
        SqlExpression remainder = _mode is KingbaseCompatibilityMode.Oracle or KingbaseCompatibilityMode.SqlServer
            ? _sqlExpressionFactory.Function(
                "MOD",
                [integerPart, two],
                nullable: true,
                argumentsPropagateNullability: [true, true],
                typeof(decimal),
                mapping)
            : _sqlExpressionFactory.Modulo(integerPart, two, mapping);
        var isTie = _sqlExpressionFactory.AndAlso(
            _sqlExpressionFactory.Equal(fraction, _sqlExpressionFactory.Constant(0.5m, mapping)),
            _sqlExpressionFactory.Equal(remainder, _sqlExpressionFactory.Constant(0m, mapping)));
        var rounded = _sqlExpressionFactory.Function(
            "ROUND",
            [value],
            nullable: true,
            argumentsPropagateNullability: [true],
            typeof(decimal),
            mapping);

        return _sqlExpressionFactory.Case([new CaseWhenClause(isTie, truncated)], rounded);
    }

    private SqlExpression Truncate(IReadOnlyList<SqlExpression> arguments, MethodInfo method)
    {
        var mapping = _typeMappingSource.FindMapping(method.ReturnType)!;
        var value = _sqlExpressionFactory.ApplyDefaultTypeMapping(arguments[0]);
        return TruncateExpression(value, mapping);
    }

    private SqlExpression Abs(SqlExpression value, RelationalTypeMapping mapping)
        => _sqlExpressionFactory.Function(
            "ABS",
            [value],
            nullable: true,
            argumentsPropagateNullability: [true],
            mapping.ClrType,
            mapping);

    private SqlExpression TruncateExpression(SqlExpression value, RelationalTypeMapping mapping)
        => _mode switch
        {
            KingbaseCompatibilityMode.MySql => _sqlExpressionFactory.Function(
                "TRUNC",
                [value],
                nullable: true,
                argumentsPropagateNullability: [true],
                mapping.ClrType,
                mapping),
            KingbaseCompatibilityMode.SqlServer => CastSqlServerTruncation(
                _sqlExpressionFactory.Function(
                    "ROUND",
                    [value, _sqlExpressionFactory.Constant(0), _sqlExpressionFactory.Constant(1)],
                    nullable: true,
                    argumentsPropagateNullability: [true, false, false],
                    mapping.ClrType,
                    mapping),
                mapping),
            _ => _sqlExpressionFactory.Function(
                "TRUNC",
                [value],
                nullable: true,
                argumentsPropagateNullability: [true],
                mapping.ClrType,
                mapping)
        };

    private SqlExpression Unary(string name, IReadOnlyList<SqlExpression> arguments, MethodInfo method)
        => BinaryOrUnary(name, [arguments[0]], method);

    private SqlExpression CastSqlServerTruncation(SqlExpression truncated, RelationalTypeMapping mapping)
        => mapping.ClrType == typeof(decimal)
            ? _sqlExpressionFactory.Convert(truncated, typeof(decimal), mapping)
            : truncated;

    private SqlExpression Binary(string name, IReadOnlyList<SqlExpression> arguments, MethodInfo method)
        => BinaryOrUnary(name, arguments, method);

    private SqlExpression BinaryOrUnary(string name, IReadOnlyList<SqlExpression> arguments, MethodInfo method)
        => _sqlExpressionFactory.Function(
            name,
            arguments,
            nullable: true,
            argumentsPropagateNullability: arguments.Select(_ => true).ToArray(),
            method.ReturnType,
            _typeMappingSource.FindMapping(method.ReturnType));
}
