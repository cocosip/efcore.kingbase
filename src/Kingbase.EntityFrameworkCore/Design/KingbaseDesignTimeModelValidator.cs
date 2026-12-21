using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Kingbase.EntityFrameworkCore.Design;

internal sealed class KingbaseDesignTimeModelValidator : IModelValidator
{
    public void Validate(
        IModel model,
        IDiagnosticsLogger<DbLoggerCategory.Model.Validation> logger)
    {
        // Design-time scaffolding builds a temporary model from the database model and does
        // not query or execute runtime SQL. The database model factory already rejects
        // unsupported types and keyless tables; runtime validation runs against the generated
        // application context.
    }
}

