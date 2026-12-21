using System.Reflection;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Query.SqlExpressions;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kingbase.EntityFrameworkCore.Query;

internal sealed class KingbaseMemberTranslator : IMemberTranslator
{
    private readonly ISqlExpressionFactory _sqlExpressionFactory;
    private readonly IRelationalTypeMappingSource _typeMappingSource;
    private readonly KingbaseCompatibilityMode _mode;

    public KingbaseMemberTranslator(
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
        MemberInfo member,
        Type returnType,
        IDiagnosticsLogger<DbLoggerCategory.Query> logger)
    {
        if (instance is null)
        {
            return null;
        }

        if (member.DeclaringType == typeof(string) && member.Name == nameof(string.Length))
        {
            if (_mode == KingbaseCompatibilityMode.SqlServer)
            {
                // SQL Server LEN ignores trailing spaces; append a sentinel and subtract it
                // so the translation matches .NET string.Length for the full value.
                var stringMapping = _typeMappingSource.FindMapping(typeof(string))!;
                var length = Function(
                    "LEN",
                    [_sqlExpressionFactory.Add(instance, _sqlExpressionFactory.Constant(".", stringMapping), stringMapping)],
                    typeof(int));
                return _sqlExpressionFactory.Subtract(
                    length,
                    _sqlExpressionFactory.Constant(1, IntMapping),
                    IntMapping);
            }

            return Function(LengthFunction, [instance], typeof(int));
        }

        var temporalType = member.DeclaringType;
        if (temporalType != typeof(DateTime)
            && temporalType != typeof(DateTimeOffset)
            && temporalType != typeof(DateOnly)
            && temporalType != typeof(TimeOnly))
        {
            return null;
        }

        var part = member.Name switch
        {
            nameof(DateTime.Year) => "year",
            nameof(DateTime.Month) => "month",
            nameof(DateTime.Day) => "day",
            nameof(DateTime.Hour) => "hour",
            nameof(DateTime.Minute) => "minute",
            nameof(DateTime.Second) => "second",
            _ => null
        };

        if (part is null)
        {
            return null;
        }

        var operand = temporalType == typeof(DateTimeOffset)
            ? UtcOperand(instance)
            : instance;

        return _mode switch
        {
            KingbaseCompatibilityMode.PostgreSql => ExtractPostgreSql(operand, part),
            KingbaseCompatibilityMode.MySql => Function(part.ToUpperInvariant(), [operand], typeof(int)),
            KingbaseCompatibilityMode.Oracle => ExtractOracle(operand, part),
            KingbaseCompatibilityMode.SqlServer => _sqlExpressionFactory.Function(
                "DATEPART",
                [_sqlExpressionFactory.Constant(part), operand],
                nullable: true,
                argumentsPropagateNullability: [false, true],
                typeof(int),
                IntMapping),
            _ => throw new NotSupportedException($"Unsupported compatibility mode '{_mode}'.")
        };

        SqlExpression ExtractPostgreSql(SqlExpression value, string name)
        {
            var doubleMapping = _typeMappingSource.FindMapping(typeof(double))!;
            return _sqlExpressionFactory.Convert(
                _sqlExpressionFactory.Function(
                    "DATE_PART",
                    [_sqlExpressionFactory.Constant(name), value],
                    nullable: true,
                    argumentsPropagateNullability: [false, true],
                    typeof(double),
                    doubleMapping),
                typeof(int),
                IntMapping);
        }

        SqlExpression ExtractOracle(SqlExpression value, string name)
        {
            var format = name switch
            {
                "year" => "YYYY",
                "month" => "MM",
                "day" => "DD",
                "hour" => "HH24",
                "minute" => "MI",
                _ => "SS"
            };

            return _sqlExpressionFactory.Convert(
                Function("TO_CHAR", [value, _sqlExpressionFactory.Constant(format)], typeof(string)),
                typeof(int),
                IntMapping);
        }
    }

    private RelationalTypeMapping IntMapping => _typeMappingSource.FindMapping(typeof(int))!;

    private string LengthFunction
        => _mode switch
        {
            KingbaseCompatibilityMode.PostgreSql or KingbaseCompatibilityMode.MySql => "CHAR_LENGTH",
            KingbaseCompatibilityMode.Oracle => "LENGTH",
            KingbaseCompatibilityMode.SqlServer => "LEN",
            _ => throw new NotSupportedException($"Unsupported compatibility mode '{_mode}'.")
        };

    private SqlExpression UtcOperand(SqlExpression value)
        => _mode switch
        {
            KingbaseCompatibilityMode.PostgreSql => Function("TIMEZONE", [_sqlExpressionFactory.Constant("UTC"), value], typeof(DateTime)),
            KingbaseCompatibilityMode.Oracle => Function("SYS_EXTRACT_UTC", [value], typeof(DateTime)),
            KingbaseCompatibilityMode.MySql => Function("CONVERT_TZ", [value, _sqlExpressionFactory.Fragment("@@session.time_zone"), _sqlExpressionFactory.Constant("+00:00")], typeof(DateTime)),
            KingbaseCompatibilityMode.SqlServer => Function("SWITCHOFFSET", [value, _sqlExpressionFactory.Constant("+00:00")], typeof(DateTimeOffset)),
            _ => throw new NotSupportedException($"Unsupported compatibility mode '{_mode}'.")
        };

    private SqlExpression Function(
        string name,
        IReadOnlyList<SqlExpression> arguments,
        Type returnType)
        => _sqlExpressionFactory.Function(
            name,
            arguments,
            nullable: true,
            argumentsPropagateNullability: arguments.Select(_ => true).ToArray(),
            returnType,
            _typeMappingSource.FindMapping(returnType));
}
