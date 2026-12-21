using System;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kingbase.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.TestUtilities;
using Microsoft.Extensions.DependencyInjection;

namespace Kingbase.EntityFrameworkCore.TestUtilities;

public sealed class KingbaseSpecTestHelpers : RelationalTestHelpers
{
    private readonly KingbaseCompatibilityMode _mode;

    public KingbaseSpecTestHelpers(KingbaseCompatibilityMode mode)
    {
        _mode = mode;
        using var context = new DbContext(UseProviderOptions(new DbContextOptionsBuilder()).Options);
        LoggingDefinitions = context.GetService<LoggingDefinitions>();
    }

    public override LoggingDefinitions LoggingDefinitions { get; }

    public override IServiceCollection AddProviderServices(IServiceCollection services)
    {
        var options = UseProviderOptions(new DbContextOptionsBuilder()).Options;
        options.Extensions.Single(extension => extension.Info.IsDatabaseProvider).ApplyServices(services);
        return services;
    }

    public override DbContextOptionsBuilder UseProviderOptions(DbContextOptionsBuilder optionsBuilder)
        => optionsBuilder
            .UseKingbase(
                "Host=does-not-exist.invalid;Port=1;Database=specification_metadata;Username=test;SSL Mode=Disable;Pooling=false",
                _mode)
            .EnableKingbaseSchemaManagement("app")
            .AddInterceptors(NoDatabaseAccess.Instance);

    public sealed class NoDatabaseAccess : DbConnectionInterceptor
    {
        public static NoDatabaseAccess Instance { get; } = new();

        public override InterceptionResult ConnectionOpening(
            DbConnection connection,
            ConnectionEventData eventData,
            InterceptionResult result)
            => throw new InvalidOperationException("Offline specification tests cannot access a database.");

        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(
            DbConnection connection,
            ConnectionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Offline specification tests cannot access a database.");
    }
}
