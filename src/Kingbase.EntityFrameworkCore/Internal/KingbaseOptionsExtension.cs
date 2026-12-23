using System.Globalization;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Kingbase.EntityFrameworkCore.Internal;

internal sealed class KingbaseOptionsExtension : RelationalOptionsExtension
{
    private DbContextOptionsExtensionInfo? _info;

    public KingbaseOptionsExtension()
    {
    }

    private KingbaseOptionsExtension(KingbaseOptionsExtension copyFrom)
        : base(copyFrom)
    {
        CompatibilityMode = copyFrom.CompatibilityMode;
        SchemaManagementScope = copyFrom.SchemaManagementScope;
        RetryMaxCount = copyFrom.RetryMaxCount;
        RetryMaxDelay = copyFrom.RetryMaxDelay;
    }

    public KingbaseCompatibilityMode CompatibilityMode { get; private set; } =
        KingbaseCompatibilityMode.PostgreSql;

    public string? SchemaManagementScope { get; private set; }

    public int RetryMaxCount { get; private set; }

    public TimeSpan RetryMaxDelay { get; private set; } = TimeSpan.FromSeconds(30);

    public override DbContextOptionsExtensionInfo Info => _info ??= new ExtensionInfo(this);

    public KingbaseOptionsExtension WithCompatibilityMode(KingbaseCompatibilityMode mode)
    {
        KingbaseConnectionConfiguration.ValidateMode(mode);
        return new KingbaseOptionsExtension(this) { CompatibilityMode = mode };
    }

    public KingbaseOptionsExtension WithSchemaManagementScope(string schema)
    {
        KingbaseConnectionConfiguration.ValidateSchema(schema);
        return new KingbaseOptionsExtension(this) { SchemaManagementScope = schema };
    }

    public KingbaseOptionsExtension WithRetryOnFailure(int maxRetryCount, TimeSpan maxRetryDelay)
    {
        if (maxRetryCount is < 1 or > 10)
        {
            throw new ArgumentOutOfRangeException(nameof(maxRetryCount), "Retry count must be between 1 and 10.");
        }

        if (maxRetryDelay < TimeSpan.Zero || maxRetryDelay > TimeSpan.FromSeconds(30))
        {
            throw new ArgumentOutOfRangeException(nameof(maxRetryDelay), "Retry delay must be between zero and 30 seconds.");
        }

        return new KingbaseOptionsExtension(this) { RetryMaxCount = maxRetryCount, RetryMaxDelay = maxRetryDelay };
    }

    protected override RelationalOptionsExtension Clone() => new KingbaseOptionsExtension(this);

    public override void ApplyServices(IServiceCollection services)
        => services.AddEntityFrameworkKingbase(CompatibilityMode, SchemaManagementScope);

    public override void Validate(IDbContextOptions options)
    {
        KingbaseConnectionConfiguration.ValidateMode(CompatibilityMode);
        if (ConnectionString is null && Connection is null)
        {
            throw new InvalidOperationException(
                "A Kingbase connection was not configured. Call UseKingbase with a connection string or a KingbaseConnection.");
        }

        if (MaxBatchSize is <= 0 or > 1000)
        {
            throw new InvalidOperationException("Kingbase MaxBatchSize must be between 1 and 1000.");
        }

        if (RetryMaxCount is < 0 or > 10 || RetryMaxDelay < TimeSpan.Zero || RetryMaxDelay > TimeSpan.FromSeconds(30))
        {
            throw new InvalidOperationException("Kingbase retry options are out of range.");
        }

        if (options.FindExtension<CoreOptionsExtension>()?.Model is { } compiledModel)
        {
            foreach (var property in compiledModel.GetEntityTypes().SelectMany(entity => entity.GetProperties()))
            {
                if (property.GetTypeMapping() is Storage.KingbaseTypeMapping mapping
                    && mapping.Mode != CompatibilityMode)
                {
                    throw new InvalidOperationException(
                        $"Compiled model '{compiledModel}' was generated for Kingbase compatibility mode "
                        + $"'{mapping.Mode}', but options select '{CompatibilityMode}'. "
                        + "Regenerate the compiled model for the configured mode.");
                }
            }
        }
    }

    private sealed class ExtensionInfo : RelationalExtensionInfo
    {
        public ExtensionInfo(IDbContextOptionsExtension extension)
            : base(extension)
        {
        }

        private new KingbaseOptionsExtension Extension => (KingbaseOptionsExtension)base.Extension;

        public override bool IsDatabaseProvider => true;

        public override string LogFragment
        {
            get
            {
                var fragment = $"using Kingbase ({Extension.CompatibilityMode}) ";
                return Extension.SchemaManagementScope is { } schema
                    ? fragment + $"schema scope {schema} "
                    : fragment;
            }
        }

        public override int GetServiceProviderHashCode()
        {
            var hash = new HashCode();
            hash.Add(Extension.CompatibilityMode);
            hash.Add(Extension.SchemaManagementScope, StringComparer.Ordinal);
            hash.Add(Extension.MaxBatchSize ?? 0);
            hash.Add(Extension.RetryMaxCount);
            hash.Add(Extension.RetryMaxDelay);
            return hash.ToHashCode();
        }

        public override bool ShouldUseSameServiceProvider(DbContextOptionsExtensionInfo other)
            => other is ExtensionInfo extensionInfo
                && Extension.CompatibilityMode == extensionInfo.Extension.CompatibilityMode
                && string.Equals(
                    Extension.SchemaManagementScope,
                    extensionInfo.Extension.SchemaManagementScope,
                    StringComparison.Ordinal)
                && Extension.MaxBatchSize == extensionInfo.Extension.MaxBatchSize
                && Extension.RetryMaxCount == extensionInfo.Extension.RetryMaxCount
                && Extension.RetryMaxDelay == extensionInfo.Extension.RetryMaxDelay;

        public override void PopulateDebugInfo(IDictionary<string, string> debugInfo)
        {
            debugInfo["Kingbase:CompatibilityMode"] = Extension.CompatibilityMode.ToString();
            if (Extension.SchemaManagementScope is { } schema)
            {
                debugInfo["Kingbase:SchemaManagementScope"] = schema;
            }

            debugInfo["Kingbase:RetryMaxCount"] = Extension.RetryMaxCount.ToString(CultureInfo.InvariantCulture);
            debugInfo["Kingbase:RetryMaxDelay"] = Extension.RetryMaxDelay.ToString("c", CultureInfo.InvariantCulture);
            if (Extension.MaxBatchSize is { } maxBatchSize)
            {
                debugInfo["Kingbase:MaxBatchSize"] = maxBatchSize.ToString(CultureInfo.InvariantCulture);
            }
        }
    }
}
