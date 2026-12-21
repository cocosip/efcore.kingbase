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

    protected override void GenerateLimitOffset(SelectExpression selectExpression)
    {
        if (_mode is KingbaseCompatibilityMode.Oracle or KingbaseCompatibilityMode.SqlServer)
        {
            GenerateAnsiLimitOffset(selectExpression);
            return;
        }

        if (selectExpression.Limit is not null)
        {
            Sql.AppendLine().Append("LIMIT ");
            Visit(selectExpression.Limit);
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
