using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Query.SqlExpressions;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kingbase.EntityFrameworkCore.Query;

internal sealed class KingbaseDateTimeMethodTranslator : IMethodCallTranslator
{
    private readonly ISqlExpressionFactory _sqlExpressionFactory;
    private readonly IRelationalTypeMappingSource _typeMappingSource;
    private readonly KingbaseCompatibilityMode _mode;

    public KingbaseDateTimeMethodTranslator(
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
        if (instance is null || arguments.Count != 1 || method.DeclaringType != instance.Type)
        {
            return null;
        }

        var type = instance.Type;
        var isSupported = type switch
        {
            var t when t == typeof(DateTime) || t == typeof(DateTimeOffset) =>
                method.Name is nameof(DateTime.AddYears) or nameof(DateTime.AddMonths)
                    or nameof(DateTime.AddDays) or nameof(DateTime.AddHours)
                    or nameof(DateTime.AddMinutes) or nameof(DateTime.AddSeconds),
            var t when t == typeof(DateOnly) =>
                method.Name is nameof(DateOnly.AddYears) or nameof(DateOnly.AddMonths)
                    or nameof(DateOnly.AddDays),
            var t when t == typeof(TimeOnly) =>
                method.Name is nameof(TimeOnly.AddHours) or nameof(TimeOnly.AddMinutes),
            _ => false
        };

        if (!isSupported)
        {
            return null;
        }

        var amount = _sqlExpressionFactory.ApplyDefaultTypeMapping(arguments[0]);
        return _mode switch
        {
            KingbaseCompatibilityMode.PostgreSql => AddPostgreSql(instance, amount, method.Name, type),
            KingbaseCompatibilityMode.MySql => AddMySql(instance, amount, method.Name, type),
            KingbaseCompatibilityMode.Oracle => AddOracle(instance, amount, method.Name, type),
            KingbaseCompatibilityMode.SqlServer => AddSqlServer(instance, amount, method.Name, type),
            _ => throw new NotSupportedException($"Unsupported compatibility mode '{_mode}'.")
        };
    }

    private SqlExpression AddPostgreSql(
        SqlExpression instance,
        SqlExpression amount,
        string methodName,
        Type type)
    {
        if (type == typeof(DateOnly) && methodName == nameof(DateOnly.AddDays))
        {
            return new SqlBinaryExpression(
                ExpressionType.Add,
                instance,
                amount,
                type,
                MappingFor(type));
        }

        var operands = Enumerable.Repeat<SqlExpression>(_sqlExpressionFactory.Constant(0), 5).ToArray();
        SqlExpression years = operands[0];
        SqlExpression months = operands[1];
        SqlExpression days = operands[2];
        SqlExpression seconds = _sqlExpressionFactory.Constant(0.0);

        if (methodName == nameof(DateTime.AddYears))
        {
            years = amount;
        }
        else if (methodName == nameof(DateTime.AddMonths))
        {
            months = amount;
        }
        else if (type == typeof(DateOnly))
        {
            days = amount;
        }
        else
        {
            seconds = methodName switch
            {
                nameof(DateTime.AddDays) => Multiply(amount, 86400.0),
                nameof(DateTime.AddHours) => Multiply(amount, 3600.0),
                nameof(DateTime.AddMinutes) => Multiply(amount, 60.0),
                _ => amount
            };
        }

        var interval = _sqlExpressionFactory.Function(
            "MAKE_INTERVAL",
            [years, months, _sqlExpressionFactory.Constant(0), days, _sqlExpressionFactory.Constant(0), _sqlExpressionFactory.Constant(0), seconds],
            nullable: true,
            argumentsPropagateNullability: [false, false, false, false, false, false, true],
            typeof(TimeSpan),
            MappingFor(typeof(TimeSpan)));

        var isOffset = type == typeof(DateTimeOffset);
        var operand = isOffset
            ? Function("TIMEZONE", [_sqlExpressionFactory.Constant("UTC"), instance], typeof(DateTime))
            : instance;
        var resultType = isOffset ? typeof(DateTime) : type;
        SqlExpression result = new SqlBinaryExpression(
            ExpressionType.Add,
            operand,
            interval,
            resultType,
            MappingFor(resultType));

        if (isOffset)
        {
            result = Function("TIMEZONE", [_sqlExpressionFactory.Constant("UTC"), result], typeof(DateTimeOffset));
            return result;
        }

        return type == typeof(DateOnly)
            ? _sqlExpressionFactory.Convert(result, typeof(DateOnly), MappingFor(typeof(DateOnly)))
            : result;
    }

    private SqlExpression AddMySql(
        SqlExpression instance,
        SqlExpression amount,
        string methodName,
        Type type)
    {
        if (methodName == nameof(DateTime.AddYears))
        {
            var result = TimeStampAdd("YEAR", amount, instance, type);
            return type == typeof(DateOnly) ? CastDateOnly(result) : result;
        }

        if (methodName == nameof(DateTime.AddMonths))
        {
            var result = TimeStampAdd("MONTH", amount, instance, type);
            return type == typeof(DateOnly) ? CastDateOnly(result) : result;
        }

        if (type == typeof(DateOnly))
        {
            return CastDateOnly(TimeStampAdd("DAY", amount, instance, typeof(DateTime)));
        }

        if (type == typeof(TimeOnly))
        {
            var timeSeconds = _sqlExpressionFactory.Function(
                "TIME_TO_SEC",
                [instance],
                nullable: true,
                argumentsPropagateNullability: [true],
                typeof(double),
                MappingFor(typeof(double)));
            var offsetSeconds = methodName == nameof(TimeOnly.AddHours)
                ? Multiply(amount, 3600.0)
                : Multiply(amount, 60.0);
            var wrapped = _sqlExpressionFactory.Modulo(
                _sqlExpressionFactory.Add(timeSeconds, offsetSeconds, MappingFor(typeof(double))),
                _sqlExpressionFactory.Constant(86400.0, MappingFor(typeof(double))),
                MappingFor(typeof(double)));
            var interval = _sqlExpressionFactory.Function(
                "MAKE_INTERVAL",
                [
                    _sqlExpressionFactory.Constant(0), _sqlExpressionFactory.Constant(0),
                    _sqlExpressionFactory.Constant(0), _sqlExpressionFactory.Constant(0),
                    _sqlExpressionFactory.Constant(0), _sqlExpressionFactory.Constant(0), wrapped
                ],
                nullable: true,
                argumentsPropagateNullability: [false, false, false, false, false, false, true],
                typeof(TimeSpan),
                MappingFor(typeof(TimeSpan)));
            return new SqlBinaryExpression(
                ExpressionType.Add,
                _sqlExpressionFactory.Constant(new TimeOnly(0, 0), MappingFor(typeof(TimeOnly))),
                interval,
                typeof(TimeOnly),
                MappingFor(typeof(TimeOnly)));
        }

        var seconds = methodName switch
        {
            nameof(DateTime.AddDays) => Multiply(amount, 86400.0),
            nameof(DateTime.AddHours) => Multiply(amount, 3600.0),
            nameof(DateTime.AddMinutes) => Multiply(amount, 60.0),
            _ => amount
        };
        return TimeStampAdd("SECOND", seconds, instance, type);
    }

    private SqlExpression AddOracle(
        SqlExpression instance,
        SqlExpression amount,
        string methodName,
        Type type)
    {
        if (methodName == nameof(DateTime.AddYears))
        {
            return AddOracleMonths(_sqlExpressionFactory.Multiply(amount, _sqlExpressionFactory.Constant(12)), instance, type);
        }

        if (methodName == nameof(DateTime.AddMonths))
        {
            return AddOracleMonths(amount, instance, type);
        }

        if (type == typeof(DateOnly) && methodName == nameof(DateOnly.AddDays))
        {
            return new SqlBinaryExpression(ExpressionType.Add, instance, amount, type, MappingFor(type));
        }

        if (type == typeof(TimeOnly))
        {
            var timeOffsetSeconds = methodName == nameof(TimeOnly.AddHours)
                ? Multiply(amount, 3600.0)
                : Multiply(amount, 60.0);
            var timeInterval = _sqlExpressionFactory.Function(
                "MAKE_INTERVAL",
                [
                    _sqlExpressionFactory.Constant(0), _sqlExpressionFactory.Constant(0),
                    _sqlExpressionFactory.Constant(0), _sqlExpressionFactory.Constant(0),
                    _sqlExpressionFactory.Constant(0), _sqlExpressionFactory.Constant(0), timeOffsetSeconds
                ],
                nullable: true,
                argumentsPropagateNullability: [false, false, false, false, false, false, true],
                typeof(TimeSpan),
                MappingFor(typeof(TimeSpan)));
            return new SqlBinaryExpression(
                ExpressionType.Add,
                instance,
                timeInterval,
                typeof(TimeOnly),
                MappingFor(typeof(TimeOnly)));
        }

        var seconds = methodName switch
        {
            nameof(DateTime.AddDays) => Multiply(amount, 86400.0),
            nameof(DateTime.AddHours) => Multiply(amount, 3600.0),
            nameof(DateTime.AddMinutes) => Multiply(amount, 60.0),
            _ => amount
        };
        var interval = _sqlExpressionFactory.Function(
            "NUMTODSINTERVAL",
            [seconds, _sqlExpressionFactory.Constant("SECOND")],
            nullable: true,
            argumentsPropagateNullability: [true, false],
            typeof(TimeSpan),
            MappingFor(typeof(TimeSpan)));
        var result = new SqlBinaryExpression(ExpressionType.Add, instance, interval, type, MappingFor(type));
        return type == typeof(DateOnly)
            ? _sqlExpressionFactory.Convert(result, typeof(DateOnly), MappingFor(typeof(DateOnly)))
            : result;
    }

    private SqlExpression AddSqlServer(
        SqlExpression instance,
        SqlExpression amount,
        string methodName,
        Type type)
    {
        if (type == typeof(DateTimeOffset))
        {
            return AddPostgreSql(instance, amount, methodName, type);
        }

        if (type == typeof(TimeOnly))
        {
            var offsetSeconds = methodName == nameof(TimeOnly.AddHours)
                ? Multiply(amount, 3600.0)
                : Multiply(amount, 60.0);
            var interval = _sqlExpressionFactory.Function(
                "MAKE_INTERVAL",
                [
                    _sqlExpressionFactory.Constant(0), _sqlExpressionFactory.Constant(0),
                    _sqlExpressionFactory.Constant(0), _sqlExpressionFactory.Constant(0),
                    _sqlExpressionFactory.Constant(0), _sqlExpressionFactory.Constant(0), offsetSeconds
                ],
                nullable: true,
                argumentsPropagateNullability: [false, false, false, false, false, false, true],
                typeof(TimeSpan),
                MappingFor(typeof(TimeSpan)));
            return new SqlBinaryExpression(
                ExpressionType.Add,
                instance,
                interval,
                typeof(TimeOnly),
                MappingFor(typeof(TimeOnly)));
        }

        if (methodName == nameof(DateTime.AddYears))
        {
            var added = DateAdd("year", amount, instance, type);
            if (type == typeof(DateTime) || type == typeof(DateOnly))
            {
                var intMapping = MappingFor(typeof(int));
                var originalMonth = _sqlExpressionFactory.Function(
                    "DATEPART",
                    [_sqlExpressionFactory.Fragment("month"), instance],
                    nullable: true,
                    argumentsPropagateNullability: [false, true],
                    typeof(int),
                    intMapping);
                var addedMonth = _sqlExpressionFactory.Function(
                    "DATEPART",
                    [_sqlExpressionFactory.Fragment("month"), added],
                    nullable: true,
                    argumentsPropagateNullability: [false, true],
                    typeof(int),
                    intMapping);
                var clamped = DateAdd(
                    "day",
                    _sqlExpressionFactory.Constant(-1, intMapping),
                    added,
                    type);
                return _sqlExpressionFactory.Case(
                    [new CaseWhenClause(_sqlExpressionFactory.NotEqual(addedMonth, originalMonth), clamped)],
                    added);
            }

            return added;
        }

        if (methodName == nameof(DateTime.AddMonths))
        {
            return DateAdd("month", amount, instance, type);
        }

        if (type == typeof(DateOnly))
        {
            return DateAdd("day", amount, instance, type);
        }

        var seconds = methodName switch
        {
            nameof(DateTime.AddDays) => Multiply(amount, 86400.0),
            nameof(DateTime.AddHours) => Multiply(amount, 3600.0),
            nameof(DateTime.AddMinutes) => Multiply(amount, 60.0),
            _ => amount
        };
        return AddSqlServerSeconds(instance, seconds, type);
    }

    private SqlExpression AddSqlServerSeconds(SqlExpression instance, SqlExpression seconds, Type type)
    {
        var doubleMapping = MappingFor(typeof(double));
        var intMapping = MappingFor(typeof(int));
        var days = _sqlExpressionFactory.Function(
            "FLOOR",
            [Multiply(seconds, 1.0 / 86400.0)],
            nullable: true,
            argumentsPropagateNullability: [true],
            typeof(double),
            doubleMapping);
        var remaining = _sqlExpressionFactory.Subtract(
            seconds,
            _sqlExpressionFactory.Multiply(days, _sqlExpressionFactory.Constant(86400.0, doubleMapping), doubleMapping),
            doubleMapping);
        var wholeSeconds = _sqlExpressionFactory.Function(
            "FLOOR",
            [remaining],
            nullable: true,
            argumentsPropagateNullability: [true],
            typeof(double),
            doubleMapping);
        var fractional = _sqlExpressionFactory.Subtract(remaining, wholeSeconds, doubleMapping);
        var micros = _sqlExpressionFactory.Function(
            "ROUND",
            [_sqlExpressionFactory.Multiply(fractional, _sqlExpressionFactory.Constant(1_000_000.0, doubleMapping), doubleMapping), _sqlExpressionFactory.Constant(0)],
            nullable: true,
            argumentsPropagateNullability: [true, false],
            typeof(double),
            doubleMapping);

        var step = DateAdd("microsecond", _sqlExpressionFactory.Convert(micros, typeof(int), intMapping), instance, type);
        step = DateAdd("second", _sqlExpressionFactory.Convert(wholeSeconds, typeof(int), intMapping), step, type);
        return DateAdd("day", _sqlExpressionFactory.Convert(days, typeof(int), intMapping), step, type);
    }

    private SqlExpression AddOracleMonths(SqlExpression months, SqlExpression instance, Type type)
    {
        var interval = _sqlExpressionFactory.Function(
            "NUMTOYMINTERVAL",
            [months, _sqlExpressionFactory.Constant("MONTH")],
            nullable: true,
            argumentsPropagateNullability: [true, false],
            typeof(TimeSpan),
            MappingFor(typeof(TimeSpan)));
        var resultType = type == typeof(DateOnly) ? typeof(DateTime) : type;
        SqlExpression result = new SqlBinaryExpression(
            ExpressionType.Add,
            instance,
            interval,
            resultType,
            MappingFor(resultType));
        return type == typeof(DateOnly)
            ? _sqlExpressionFactory.Convert(result, typeof(DateOnly), MappingFor(typeof(DateOnly)))
            : result;
    }

    private SqlExpression TimeStampAdd(string unit, SqlExpression amount, SqlExpression instance, Type type)
    {
        var resultType = type == typeof(DateOnly) ? typeof(DateTime) : type;
        return _sqlExpressionFactory.Function(
            "TIMESTAMPADD",
            [_sqlExpressionFactory.Constant(unit), amount, instance],
            nullable: true,
            argumentsPropagateNullability: [false, true, true],
            resultType,
            MappingFor(resultType));
    }

    private SqlExpression CastDateOnly(SqlExpression value)
        => _sqlExpressionFactory.Convert(value, typeof(DateOnly), MappingFor(typeof(DateOnly)));

    private SqlExpression DateAdd(string unit, SqlExpression amount, SqlExpression instance, Type type)
        => _sqlExpressionFactory.Function(
            "DATEADD",
            [_sqlExpressionFactory.Fragment(unit), amount, instance],
            nullable: true,
            argumentsPropagateNullability: [false, true, true],
            type,
            MappingFor(type));

    private SqlExpression Multiply(SqlExpression expression, double factor)
        => _sqlExpressionFactory.Multiply(
            expression,
            _sqlExpressionFactory.Constant(factor, MappingFor(typeof(double))),
            MappingFor(typeof(double)));

    private SqlExpression Function(string name, IReadOnlyList<SqlExpression> arguments, Type returnType)
        => _sqlExpressionFactory.Function(
            name,
            arguments,
            nullable: true,
            argumentsPropagateNullability: arguments.Select(_ => true).ToArray(),
            returnType,
            MappingFor(returnType));

    private RelationalTypeMapping MappingFor(Type type)
        => _typeMappingSource.FindMapping(type)
            ?? throw new NotSupportedException($"No mapping exists for '{type.Name}'.");
}
