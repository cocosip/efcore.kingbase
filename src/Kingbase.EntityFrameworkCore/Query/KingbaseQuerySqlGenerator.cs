using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Query.SqlExpressions;

namespace Kingbase.EntityFrameworkCore.Query;

internal sealed class KingbaseQuerySqlGenerator : QuerySqlGenerator
{
    private readonly KingbaseCompatibilityMode _mode;

    public KingbaseQuerySqlGenerator(
        QuerySqlGeneratorDependencies dependencies,
        KingbaseCompatibilityMode mode)
        : base(dependencies)
    {
        _mode = mode;
    }

    protected override Expression VisitSqlFunction(SqlFunctionExpression sqlFunctionExpression)
    {
        if (sqlFunctionExpression.Type == typeof(int)
            && (string.Equals(sqlFunctionExpression.Name, "COUNT", StringComparison.OrdinalIgnoreCase)
                || string.Equals(sqlFunctionExpression.Name, "SUM", StringComparison.OrdinalIgnoreCase)))
        {
            Sql.Append("CAST(");
            var result = base.VisitSqlFunction(sqlFunctionExpression);
            Sql.Append(" AS int)");
            return result;
        }

        if (_mode == KingbaseCompatibilityMode.SqlServer
            && sqlFunctionExpression.Type == typeof(long)
            && string.Equals(sqlFunctionExpression.Name, "COUNT", StringComparison.OrdinalIgnoreCase))
        {
            Sql.Append("CAST(");
            var result = base.VisitSqlFunction(sqlFunctionExpression);
            Sql.Append(" AS bigint)");
            return result;
        }

        return base.VisitSqlFunction(sqlFunctionExpression);
    }

    protected override Expression VisitSqlBinary(SqlBinaryExpression sqlBinary)
    {
        if (_mode == KingbaseCompatibilityMode.SqlServer
            && sqlBinary.Type == typeof(bool)
            && sqlBinary.OperatorType is ExpressionType.Equal or ExpressionType.NotEqual
            && (IsSqlString(sqlBinary.Left) || IsSqlString(sqlBinary.Right)))
        {
            // SQL Server-style comparisons ignore trailing spaces, while .NET string equality does not.
            // KingbaseES SQL Server mode supports CHAR_LENGTH (which preserves trailing spaces), so
            // require equal lengths as well to keep 'a' and 'a ' distinct in either direction.
            var negated = sqlBinary.OperatorType == ExpressionType.NotEqual;
            if (negated)
            {
                Sql.Append("NOT (");
            }

            Sql.Append("((");
            Visit(sqlBinary.Left);
            Sql.Append(") = (");
            Visit(sqlBinary.Right);
            Sql.Append(") AND CHAR_LENGTH((");
            Visit(sqlBinary.Left);
            Sql.Append(")) = CHAR_LENGTH((");
            Visit(sqlBinary.Right);
            Sql.Append(")))");
            if (negated)
            {
                Sql.Append(")");
            }

            return sqlBinary;
        }

        if (sqlBinary.OperatorType == ExpressionType.Add
            && sqlBinary.Type == typeof(string)
            && IsSqlString(sqlBinary.Left)
            && IsSqlString(sqlBinary.Right)
            && _mode != KingbaseCompatibilityMode.SqlServer)
        {
            if (_mode == KingbaseCompatibilityMode.MySql)
            {
                Sql.Append("CONCAT(");
                Visit(sqlBinary.Left);
                Sql.Append(", ");
                Visit(sqlBinary.Right);
                Sql.Append(")");
            }
            else
            {
                Sql.Append("(");
                Visit(sqlBinary.Left);
                Sql.Append(" || ");
                Visit(sqlBinary.Right);
                Sql.Append(")");
            }

            return sqlBinary;
        }

        if (sqlBinary.OperatorType == ExpressionType.Divide
            && sqlBinary.Type == typeof(int)
            && _mode is KingbaseCompatibilityMode.MySql or KingbaseCompatibilityMode.Oracle)
        {
            Sql.Append("CAST(TRUNC(");
            Visit(sqlBinary.Left);
            Sql.Append(" / ");
            Visit(sqlBinary.Right);
            Sql.Append(_mode == KingbaseCompatibilityMode.MySql ? ") AS int)" : ") AS integer)");
            return sqlBinary;
        }

        if (_mode == KingbaseCompatibilityMode.MySql
            && sqlBinary.Type == typeof(int)
            && sqlBinary.OperatorType is ExpressionType.Add or ExpressionType.Subtract
                or ExpressionType.Multiply or ExpressionType.Modulo
                or ExpressionType.And or ExpressionType.Or or ExpressionType.ExclusiveOr)
        {
            Sql.Append("CAST(");
            var result = base.VisitSqlBinary(sqlBinary);
            Sql.Append(" AS int)");
            return result;
        }

        return base.VisitSqlBinary(sqlBinary);
    }

    private static bool IsSqlString(SqlExpression expression)
        => expression.Type == typeof(string)
            && (expression.TypeMapping is not Storage.KingbaseNativeTypeMapping native
                || native.Kind is not (Storage.KingbaseNativeKind.Json or Storage.KingbaseNativeKind.Jsonb));

    protected override Expression VisitSqlUnary(SqlUnaryExpression sqlUnaryExpression)
    {
        if (_mode == KingbaseCompatibilityMode.MySql
            && sqlUnaryExpression.Type == typeof(int)
            && sqlUnaryExpression.OperatorType is ExpressionType.Negate
                or ExpressionType.UnaryPlus or ExpressionType.OnesComplement)
        {
            Sql.Append("CAST(");
            var result = base.VisitSqlUnary(sqlUnaryExpression);
            Sql.Append(" AS int)");
            return result;
        }

        return base.VisitSqlUnary(sqlUnaryExpression);
    }

    protected override Expression VisitUpdate(UpdateExpression updateExpression)
    {
        if (_mode != KingbaseCompatibilityMode.SqlServer)
        {
            return base.VisitUpdate(updateExpression);
        }

        var selectExpression = updateExpression.SelectExpression;
        if (selectExpression is null
            || selectExpression.Offset is not null
            || selectExpression.Limit is not null
            || selectExpression.Having is not null
            || selectExpression.Orderings.Count != 0
            || selectExpression.GroupBy.Count != 0
            || selectExpression.Projection.Count != 0
            || selectExpression.Tables.Count != 1)
        {
            return base.VisitUpdate(updateExpression);
        }

        var helper = Dependencies.SqlGenerationHelper;
        Sql.Append("UPDATE ").Append(helper.DelimitIdentifier(updateExpression.Table.Alias)).AppendLine();
        Sql.Append("SET ");
        for (var index = 0; index < updateExpression.ColumnValueSetters.Count; index++)
        {
            if (index > 0)
            {
                Sql.Append(",").AppendLine();
            }

            var (column, value) = updateExpression.ColumnValueSetters[index];
            Sql.Append(helper.DelimitIdentifier(column.Name)).Append(" = ");
            Visit(value);
        }

        Sql.AppendLine().Append("FROM ");
        Visit(selectExpression.Tables[0]);
        if (selectExpression.Predicate is not null)
        {
            Sql.AppendLine().Append("WHERE ");
            Visit(selectExpression.Predicate);
        }

        return updateExpression;
    }

    protected override void GenerateLimitOffset(SelectExpression selectExpression)
    {
        if (_mode is KingbaseCompatibilityMode.Oracle or KingbaseCompatibilityMode.SqlServer)
        {
            if (_mode == KingbaseCompatibilityMode.SqlServer
                && (selectExpression.Limit is not null || selectExpression.Offset is not null)
                && selectExpression.Orderings.Count == 0)
            {
                Sql.AppendLine().Append("ORDER BY (SELECT 1)");
            }

            GenerateAnsiLimitOffset(selectExpression);
            return;
        }

        if (selectExpression.Limit is not null)
        {
            Sql.AppendLine().Append("LIMIT ");
            Visit(selectExpression.Limit);
        }
        else if (_mode == KingbaseCompatibilityMode.MySql && selectExpression.Offset is not null)
        {
            Sql.AppendLine().Append("LIMIT 9223372036854775807");
        }

        if (selectExpression.Offset is not null)
        {
            Sql.AppendLine().Append("OFFSET ");
            Visit(selectExpression.Offset);
        }
    }

    private void GenerateAnsiLimitOffset(SelectExpression selectExpression)
    {
        if (selectExpression.Limit is null)
        {
            if (selectExpression.Offset is not null)
            {
                Sql.AppendLine().Append("OFFSET ");
                Visit(selectExpression.Offset);
                Sql.Append(" ROWS");
            }

            return;
        }

        if (selectExpression.Offset is not null)
        {
            Sql.AppendLine().Append("OFFSET ");
            Visit(selectExpression.Offset);
            Sql.Append(" ROWS FETCH NEXT ");
            Visit(selectExpression.Limit);
            Sql.Append(" ROWS ONLY");
            return;
        }

        if (_mode == KingbaseCompatibilityMode.SqlServer)
        {
            Sql.AppendLine().Append("OFFSET 0 ROWS FETCH NEXT ");
            Visit(selectExpression.Limit);
            Sql.Append(" ROWS ONLY");
            return;
        }

        Sql.AppendLine().Append("FETCH FIRST ");
        Visit(selectExpression.Limit);
        Sql.Append(" ROWS ONLY");
    }
}
