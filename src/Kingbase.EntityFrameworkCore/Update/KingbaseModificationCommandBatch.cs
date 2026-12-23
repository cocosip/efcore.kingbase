using System.Data;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore.Update;

namespace Kingbase.EntityFrameworkCore.Update;

internal sealed class KingbaseModificationCommandBatch : AffectedCountModificationCommandBatch
{
    public KingbaseModificationCommandBatch(
        ModificationCommandBatchFactoryDependencies dependencies,
        int maxBatchSize = 1)
        : base(dependencies, maxBatchSize)
    {
    }

    internal new int MaxBatchSize => base.MaxBatchSize;

    protected override void AddParameters(IReadOnlyModificationCommand modificationCommand)
    {
        if (modificationCommand.StoreStoredProcedure is not null)
        {
            base.AddParameters(modificationCommand);
            return;
        }

        foreach (var columnModification in modificationCommand.ColumnModifications)
        {
            // EF emits `WHERE "column" IS NULL` when a nullable concurrency token's original value is
            // null, so the original-placeholder parameter is never referenced in SQL. KingbaseConnector
            // rejects unused binding parameters, so add only the current-value parameter for that column.
            if (columnModification.UseOriginalValueParameter && columnModification.OriginalValue is null)
            {
                if (columnModification.UseCurrentValueParameter)
                {
                    AddCurrentValueParameter(columnModification);
                }

                continue;
            }

            AddParameter(columnModification);
        }
    }

    private void AddCurrentValueParameter(IColumnModification columnModification)
    {
        var name = columnModification.ParameterName!;
        RelationalCommandBuilder.AddParameter(
            name,
            Dependencies.SqlGenerationHelper.GenerateParameterName(name),
            columnModification.TypeMapping!,
            columnModification.IsNullable,
            ParameterDirection.Input);
        ParameterValues.Add(name, columnModification.Value);
    }
}
