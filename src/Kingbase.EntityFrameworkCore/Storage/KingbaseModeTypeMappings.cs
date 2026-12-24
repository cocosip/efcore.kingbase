using System.Data;
using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kingbase.EntityFrameworkCore.Storage;

/// <summary>Type mapping emitted by compiled models for PostgreSQL compatibility mode.</summary>
public sealed class KingbasePostgreSqlTypeMapping : KingbaseTypeMapping
{
    /// <summary>Template instance required by EF Core compiled-model code generation.</summary>
    public static KingbasePostgreSqlTypeMapping Default { get; } =
        new(typeof(string), new KingbaseStoreType("text", "text"), System.Data.DbType.String, unicode: true);

    internal KingbasePostgreSqlTypeMapping(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)]
        Type clrType,
        KingbaseStoreType spec,
        DbType dbType,
        int? size = null,
        int? precision = null,
        int? scale = null,
        bool fixedLength = false,
        bool unicode = false)
        : base(clrType, spec, dbType, size, precision, scale, fixedLength, unicode, KingbaseCompatibilityMode.PostgreSql)
    {
    }

    private KingbasePostgreSqlTypeMapping(
        RelationalTypeMappingParameters parameters,
        KingbaseStoreType spec)
        : base(parameters, spec, KingbaseCompatibilityMode.PostgreSql)
    {
    }

    private protected override RelationalTypeMapping CloneCore(
        RelationalTypeMappingParameters parameters,
        KingbaseStoreType spec)
        => new KingbasePostgreSqlTypeMapping(parameters, spec);
}

/// <summary>Type mapping emitted by compiled models for Oracle compatibility mode.</summary>
public sealed class KingbaseOracleTypeMapping : KingbaseTypeMapping
{
    /// <summary>Template instance required by EF Core compiled-model code generation.</summary>
    public static KingbaseOracleTypeMapping Default { get; } =
        new(typeof(string), new KingbaseStoreType("text", "text"), System.Data.DbType.String, unicode: true);

    internal KingbaseOracleTypeMapping(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)]
        Type clrType,
        KingbaseStoreType spec,
        DbType dbType,
        int? size = null,
        int? precision = null,
        int? scale = null,
        bool fixedLength = false,
        bool unicode = false)
        : base(clrType, spec, dbType, size, precision, scale, fixedLength, unicode, KingbaseCompatibilityMode.Oracle)
    {
    }

    private KingbaseOracleTypeMapping(
        RelationalTypeMappingParameters parameters,
        KingbaseStoreType spec)
        : base(parameters, spec, KingbaseCompatibilityMode.Oracle)
    {
    }

    private protected override RelationalTypeMapping CloneCore(
        RelationalTypeMappingParameters parameters,
        KingbaseStoreType spec)
        => new KingbaseOracleTypeMapping(parameters, spec);
}

/// <summary>Type mapping emitted by compiled models for MySQL compatibility mode.</summary>
public sealed class KingbaseMySqlTypeMapping : KingbaseTypeMapping
{
    /// <summary>Template instance required by EF Core compiled-model code generation.</summary>
    public static KingbaseMySqlTypeMapping Default { get; } =
        new(typeof(string), new KingbaseStoreType("text", "text"), System.Data.DbType.String, unicode: true);

    internal KingbaseMySqlTypeMapping(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)]
        Type clrType,
        KingbaseStoreType spec,
        DbType dbType,
        int? size = null,
        int? precision = null,
        int? scale = null,
        bool fixedLength = false,
        bool unicode = false)
        : base(clrType, spec, dbType, size, precision, scale, fixedLength, unicode, KingbaseCompatibilityMode.MySql)
    {
    }

    private KingbaseMySqlTypeMapping(
        RelationalTypeMappingParameters parameters,
        KingbaseStoreType spec)
        : base(parameters, spec, KingbaseCompatibilityMode.MySql)
    {
    }

    private protected override RelationalTypeMapping CloneCore(
        RelationalTypeMappingParameters parameters,
        KingbaseStoreType spec)
        => new KingbaseMySqlTypeMapping(parameters, spec);
}

/// <summary>Type mapping emitted by compiled models for SQL Server compatibility mode.</summary>
public sealed class KingbaseSqlServerTypeMapping : KingbaseTypeMapping
{
    /// <summary>Template instance required by EF Core compiled-model code generation.</summary>
    public static KingbaseSqlServerTypeMapping Default { get; } =
        new(typeof(string), new KingbaseStoreType("text", "text"), System.Data.DbType.String, unicode: true);

    internal KingbaseSqlServerTypeMapping(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)]
        Type clrType,
        KingbaseStoreType spec,
        DbType dbType,
        int? size = null,
        int? precision = null,
        int? scale = null,
        bool fixedLength = false,
        bool unicode = false)
        : base(clrType, spec, dbType, size, precision, scale, fixedLength, unicode, KingbaseCompatibilityMode.SqlServer)
    {
    }

    private KingbaseSqlServerTypeMapping(
        RelationalTypeMappingParameters parameters,
        KingbaseStoreType spec)
        : base(parameters, spec, KingbaseCompatibilityMode.SqlServer)
    {
    }

    private protected override RelationalTypeMapping CloneCore(
        RelationalTypeMappingParameters parameters,
        KingbaseStoreType spec)
        => new KingbaseSqlServerTypeMapping(parameters, spec);
}

