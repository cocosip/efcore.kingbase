using System.Reflection;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Query.SqlExpressions;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kingbase.EntityFrameworkCore.Query;

internal sealed class KingbaseStringMethodTranslator : IMethodCallTranslator
{
    private static readonly MethodInfo IsNullOrEmptyMethod =
        typeof(string).GetRuntimeMethod(nameof(string.IsNullOrEmpty), [typeof(string)])!;

    private static readonly MethodInfo ContainsMethod =
        typeof(string).GetRuntimeMethod(nameof(string.Contains), [typeof(string)])!;

    private static readonly MethodInfo StartsWithMethod =
        typeof(string).GetRuntimeMethod(nameof(string.StartsWith), [typeof(string)])!;

    private static readonly MethodInfo EndsWithMethod =
        typeof(string).GetRuntimeMethod(nameof(string.EndsWith), [typeof(string)])!;

    private static readonly MethodInfo ToUpperMethod =
        typeof(string).GetRuntimeMethod(nameof(string.ToUpper), Type.EmptyTypes)!;

    private static readonly MethodInfo ToLowerMethod =
        typeof(string).GetRuntimeMethod(nameof(string.ToLower), Type.EmptyTypes)!;

    private static readonly MethodInfo TrimMethod =
        typeof(string).GetRuntimeMethod(nameof(string.Trim), Type.EmptyTypes)!;

    private static readonly MethodInfo TrimStartMethod =
        typeof(string).GetRuntimeMethod(nameof(string.TrimStart), Type.EmptyTypes)!;

    private static readonly MethodInfo TrimEndMethod =
        typeof(string).GetRuntimeMethod(nameof(string.TrimEnd), Type.EmptyTypes)!;

    private static readonly MethodInfo ReplaceMethod =
        typeof(string).GetRuntimeMethod(nameof(string.Replace), [typeof(string), typeof(string)])!;

    private static readonly MethodInfo SubstringOneArgumentMethod =
        typeof(string).GetRuntimeMethod(nameof(string.Substring), [typeof(int)])!;

    private static readonly MethodInfo SubstringTwoArgumentMethod =
        typeof(string).GetRuntimeMethod(nameof(string.Substring), [typeof(int), typeof(int)])!;

    private static readonly MethodInfo IndexOfMethod =
        typeof(string).GetRuntimeMethod(nameof(string.IndexOf), [typeof(string)])!;

    private readonly ISqlExpressionFactory _sqlExpressionFactory;
    private readonly RelationalTypeMapping _stringMapping;
    private readonly RelationalTypeMapping _intMapping;
    private readonly KingbaseCompatibilityMode _mode;

    public KingbaseStringMethodTranslator(
        ISqlExpressionFactory sqlExpressionFactory,
        IRelationalTypeMappingSource typeMappingSource,
        KingbaseCompatibilityMode mode)
    {
        _sqlExpressionFactory = sqlExpressionFactory;
        _stringMapping = typeMappingSource.FindMapping(typeof(string))!;
        _intMapping = typeMappingSource.FindMapping(typeof(int))!;
        _mode = mode;
    }

    public SqlExpression? Translate(
        SqlExpression? instance,
        MethodInfo method,
        IReadOnlyList<SqlExpression> arguments,
        IDiagnosticsLogger<DbLoggerCategory.Query> logger)
    {
        if (method == IsNullOrEmptyMethod)
        {
            var value = arguments[0];
            return _sqlExpressionFactory.OrElse(
                _sqlExpressionFactory.IsNull(value),
                _sqlExpressionFactory.Equal(
                    Length(value),
                    _sqlExpressionFactory.Constant(0)));
        }

        if (instance is null)
        {
            return null;
        }

        if (_mode == KingbaseCompatibilityMode.Oracle
            && (method == TrimMethod
                || method == TrimStartMethod
                || method == TrimEndMethod
                || method == ReplaceMethod
                || method == SubstringOneArgumentMethod
                || method == SubstringTwoArgumentMethod))
        {
            // KingbaseES Oracle compatibility mode maps every empty string result to NULL.
            // Returning NULL where .NET returns "" would silently change query results;
            // leave these overloads untranslated so EF raises its standard translation error.
            return null;
        }

        if (method == ContainsMethod || method == StartsWithMethod || method == EndsWithMethod)
        {
            var pattern = arguments[0];
            if (IsEmptyConstant(pattern))
            {
                return _sqlExpressionFactory.IsNotNull(instance);
            }

            if (method == EndsWithMethod)
            {
                return _sqlExpressionFactory.Equal(EndsWithSuffix(instance, pattern), pattern);
            }

            var position = Position(instance, pattern);
            return method == ContainsMethod
                ? _sqlExpressionFactory.GreaterThan(position, _sqlExpressionFactory.Constant(0))
                : _sqlExpressionFactory.Equal(position, _sqlExpressionFactory.Constant(1));
        }

        if (method == ToUpperMethod)
        {
            return Function("UPPER", [instance], typeof(string), _stringMapping);
        }

        if (method == ToLowerMethod)
        {
            return Function("LOWER", [instance], typeof(string), _stringMapping);
        }

        if (method == TrimMethod)
        {
            return Function(_mode == KingbaseCompatibilityMode.PostgreSql ? "BTRIM" : "TRIM", [instance], typeof(string), _stringMapping);
        }

        if (method == TrimStartMethod)
        {
            return Function("LTRIM", [instance], typeof(string), _stringMapping);
        }

        if (method == TrimEndMethod)
        {
            return Function("RTRIM", [instance], typeof(string), _stringMapping);
        }

        if (method == ReplaceMethod)
        {
            return Function("REPLACE", [instance, arguments[0], arguments[1]], typeof(string), _stringMapping);
        }

        if (method == SubstringOneArgumentMethod || method == SubstringTwoArgumentMethod)
        {
            var start = _sqlExpressionFactory.Add(
                _sqlExpressionFactory.ApplyDefaultTypeMapping(arguments[0]),
                _sqlExpressionFactory.Constant(1));
            var name = _mode is KingbaseCompatibilityMode.PostgreSql or KingbaseCompatibilityMode.Oracle
                ? "SUBSTR"
                : "SUBSTRING";

            if (method == SubstringTwoArgumentMethod)
            {
                return Function(name, [instance, start, arguments[1]], typeof(string), _stringMapping);
            }

            if (_mode == KingbaseCompatibilityMode.SqlServer)
            {
                return Function(name, [instance, start, Length(instance)], typeof(string), _stringMapping);
            }

            return Function(name, [instance, start], typeof(string), _stringMapping);
        }

        if (method == IndexOfMethod)
        {
            if (IsEmptyConstant(arguments[0]))
            {
                return _sqlExpressionFactory.Case(
                    [new CaseWhenClause(_sqlExpressionFactory.IsNull(instance), _sqlExpressionFactory.Constant(null!, _intMapping))],
                    _sqlExpressionFactory.Constant(0));
            }

            return _sqlExpressionFactory.Subtract(
                Position(instance, arguments[0]),
                _sqlExpressionFactory.Constant(1));
        }

        return null;
    }

    private SqlExpression EndsWithSuffix(SqlExpression instance, SqlExpression pattern)
    {
        if (_mode == KingbaseCompatibilityMode.Oracle)
        {
            var negativeLength = _sqlExpressionFactory.Multiply(
                Length(pattern),
                _sqlExpressionFactory.Constant(-1));
            return Function("SUBSTR", [instance, negativeLength], typeof(string), _stringMapping);
        }

        return Function("RIGHT", [instance, Length(pattern)], typeof(string), _stringMapping);
    }

    private SqlExpression Position(SqlExpression instance, SqlExpression pattern)
        => _mode switch
        {
            KingbaseCompatibilityMode.PostgreSql => Function("STRPOS", [instance, pattern], typeof(int), _intMapping),
            KingbaseCompatibilityMode.MySql => Function("LOCATE", [pattern, instance], typeof(int), _intMapping),
            KingbaseCompatibilityMode.Oracle => Function("INSTR", [instance, pattern], typeof(int), _intMapping),
            KingbaseCompatibilityMode.SqlServer => Function("STRPOS", [instance, pattern], typeof(int), _intMapping),
            _ => throw new NotSupportedException($"Unsupported compatibility mode '{_mode}'.")
        };

    private SqlExpression Length(SqlExpression value)
        => Function(LengthFunction, [value], typeof(int), _intMapping);

    private string LengthFunction
        => _mode switch
        {
            KingbaseCompatibilityMode.PostgreSql or KingbaseCompatibilityMode.MySql => "CHAR_LENGTH",
            KingbaseCompatibilityMode.Oracle => "LENGTH",
            KingbaseCompatibilityMode.SqlServer => "CHAR_LENGTH",
            _ => throw new NotSupportedException($"Unsupported compatibility mode '{_mode}'.")
        };

    private SqlExpression Function(
        string name,
        IReadOnlyList<SqlExpression> arguments,
        Type returnType,
        RelationalTypeMapping? mapping)
        => _sqlExpressionFactory.Function(
            name,
            arguments,
            nullable: true,
            argumentsPropagateNullability: arguments.Select(_ => true).ToArray(),
            returnType,
            mapping);

    private static bool IsEmptyConstant(SqlExpression expression)
        => expression is SqlConstantExpression { Value: string { Length: 0 } };
}
