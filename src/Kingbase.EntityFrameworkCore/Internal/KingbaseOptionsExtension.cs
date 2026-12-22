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
    }

    public KingbaseCompatibilityMode CompatibilityMode { get; private set; } =
        KingbaseCompatibilityMode.PostgreSql;

    public string? SchemaManagementScope { get; private set; }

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

        if (MaxBatchSize > 1)
        {
            throw new InvalidOperationException(
                "Kingbase EF Core P0 executes one modification command per batch. MaxBatchSize greater than 1 is not supported.");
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
            return hash.ToHashCode();
        }

        public override bool ShouldUseSameServiceProvider(DbContextOptionsExtensionInfo other)
            => other is ExtensionInfo extensionInfo
                && Extension.CompatibilityMode == extensionInfo.Extension.CompatibilityMode
                && string.Equals(
                    Extension.SchemaManagementScope,
                    extensionInfo.Extension.SchemaManagementScope,
                    StringComparison.Ordinal)
                && Extension.MaxBatchSize == extensionInfo.Extension.MaxBatchSize;

        public override void PopulateDebugInfo(IDictionary<string, string> debugInfo)
        {
            debugInfo["Kingbase:CompatibilityMode"] = Extension.CompatibilityMode.ToString();
            if (Extension.SchemaManagementScope is { } schema)
            {
                debugInfo["Kingbase:SchemaManagementScope"] = schema;
            }
        }
    }
}
