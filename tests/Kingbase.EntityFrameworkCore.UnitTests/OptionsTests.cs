using System.Data.Common;
using System.Reflection;
using Kingbase.EntityFrameworkCore.Internal;
using KingbaseConnector;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Kingbase.EntityFrameworkCore.UnitTests;

public sealed class OptionsTests
{
    [Theory]
    [InlineData(KingbaseCompatibilityMode.PostgreSql, "PostgreSql")]
    [InlineData(KingbaseCompatibilityMode.Oracle, "Oracle")]
    [InlineData(KingbaseCompatibilityMode.MySql, "MySql")]
    [InlineData(KingbaseCompatibilityMode.SqlServer, "SqlServer")]
    public void Provider_connection_string_normalizes_omitted_mode_and_preserves_other_settings(
        KingbaseCompatibilityMode mode,
        string expectedDriverMode)
    {
        var builder = new DbContextOptionsBuilder<TestContext>()
            .UseKingbase(
                "Host=localhost;Port=54321;Database=test;Username=test;SSL Mode=Disable;Pooling=false;Application Name=unit;Compatibility Mode=Auto",
                mode);

        var extension = TestSupport.Extension(builder.Options);
        var parsed = new KingbaseConnectionStringBuilder(extension.ConnectionString!);

        Assert.Equal(expectedDriverMode, parsed.CompatibilityMode.ToString());
        Assert.Equal("Disable", parsed.SslMode.ToString());
        Assert.False(parsed.Pooling);
        Assert.Equal("unit", parsed.ApplicationName);
        Assert.Equal(mode, extension.CompatibilityMode);
    }

    [Theory]
    [InlineData(KingbaseCompatibilityMode.PostgreSql, "Oracle")]
    [InlineData(KingbaseCompatibilityMode.Oracle, "PostgreSql")]
    [InlineData(KingbaseCompatibilityMode.MySql, "SqlServer")]
    [InlineData(KingbaseCompatibilityMode.SqlServer, "MySql")]
    public void Conflicting_connection_string_mode_is_rejected_without_connecting(
        KingbaseCompatibilityMode mode,
        string conflictingDriverMode)
    {
        var connectionString =
            $"Host=localhost;Port=54321;Database=test;Username=test;Compatibility Mode={conflictingDriverMode}";

        var exception = Assert.Throws<ArgumentException>(
            () => new DbContextOptionsBuilder<TestContext>().UseKingbase(connectionString, mode));

        Assert.DoesNotContain(connectionString, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Undefined_mode_and_invalid_inputs_fail_before_use()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new DbContextOptionsBuilder<TestContext>().UseKingbase(TestSupport.ConnectionString, (KingbaseCompatibilityMode)999));
        Assert.Throws<ArgumentNullException>(
            () => KingbaseDbContextOptionsBuilderExtensions.UseKingbase(
                null!,
                TestSupport.ConnectionString,
                KingbaseCompatibilityMode.PostgreSql));
        Assert.Throws<ArgumentNullException>(
            () => new DbContextOptionsBuilder<TestContext>().EnableKingbaseSchemaManagement(null!));
        Assert.Throws<ArgumentException>(
            () => new DbContextOptionsBuilder<TestContext>().EnableKingbaseSchemaManagement(" "));
        Assert.Throws<ArgumentException>(
            () => new DbContextOptionsBuilder<TestContext>().EnableKingbaseSchemaManagement("bad\0schema"));
    }

    [Fact]
    public void Supplied_connection_requires_matching_explicit_mode_and_is_not_rewritten()
    {
        const string oracleConnection =
            "Host=localhost;Port=54321;Database=test;Username=test;Compatibility Mode=Oracle;SSL Mode=Disable";
        using var connection = new KingbaseConnection(oracleConnection);
        var driverCanonicalConnectionString = connection.ConnectionString;

        var builder = new DbContextOptionsBuilder<TestContext>()
            .UseKingbase(connection, KingbaseCompatibilityMode.Oracle);
        var extension = TestSupport.Extension(builder.Options);

        Assert.Same(connection, extension.Connection);
        Assert.Equal(driverCanonicalConnectionString, connection.ConnectionString);
        Assert.False(extension.IsConnectionOwned);

        Assert.Throws<ArgumentException>(
            () => new DbContextOptionsBuilder<TestContext>().UseKingbase(connection, KingbaseCompatibilityMode.PostgreSql));
        var autoConnection = new KingbaseConnection(
            "Host=localhost;Port=54321;Database=test;Username=test;Compatibility Mode=Auto");
        Assert.Throws<ArgumentException>(
            () => new DbContextOptionsBuilder<TestContext>().UseKingbase(autoConnection, KingbaseCompatibilityMode.PostgreSql));
        autoConnection.Dispose();

        var otherConnection = new OtherConnection();
        Assert.Throws<ArgumentException>(
            () => new DbContextOptionsBuilder<TestContext>().UseKingbase(otherConnection, KingbaseCompatibilityMode.PostgreSql));
    }

    [Fact]
    public void Provider_identity_and_service_provider_identity_separate_modes_and_schema_scope()
    {
        using var context = new TestContext(TestSupport.Options(KingbaseCompatibilityMode.PostgreSql, "app"));
        using var otherSchema = new TestContext(TestSupport.Options(KingbaseCompatibilityMode.PostgreSql, "other"));
        using var oracle = new TestContext(TestSupport.Options(KingbaseCompatibilityMode.Oracle, "app"));
        using var noProvider = new DbContext(new DbContextOptionsBuilder().Options);

        Assert.True(context.Database.IsKingbase());
        Assert.False(noProvider.Database.IsKingbase());

        var info = TestSupport.Extension(context.GetService<IDbContextOptions>()).Info;
        var otherInfo = TestSupport.Extension(otherSchema.GetService<IDbContextOptions>()).Info;
        var oracleInfo = TestSupport.Extension(oracle.GetService<IDbContextOptions>()).Info;

        Assert.NotEqual(info.GetServiceProviderHashCode(), otherInfo.GetServiceProviderHashCode());
        Assert.NotEqual(info.GetServiceProviderHashCode(), oracleInfo.GetServiceProviderHashCode());
        Assert.False(info.ShouldUseSameServiceProvider(otherInfo));
        Assert.False(info.ShouldUseSameServiceProvider(oracleInfo));
        Assert.False(oracleInfo.ShouldUseSameServiceProvider(info));
    }

    [Fact]
    public void Model_cache_key_includes_mode_and_preserves_base_key()
    {
        using var postgres = new TestContext(TestSupport.Options(KingbaseCompatibilityMode.PostgreSql));
        using var oracle = new TestContext(TestSupport.Options(KingbaseCompatibilityMode.Oracle));
        var factory = postgres.GetService<IModelCacheKeyFactory>();
        var key = factory.Create(postgres, designTime: false);
        var designTimeKey = factory.Create(postgres, designTime: true);
        var oracleFactory = oracle.GetService<IModelCacheKeyFactory>();

        Assert.NotEqual(key, designTimeKey);
        Assert.NotEqual(key, oracleFactory.Create(oracle, designTime: false));
        Assert.Equal(key, factory.Create(postgres, designTime: false));
    }

    [Fact]
    public void Max_batch_size_above_one_is_rejected()
    {
        var builder = new DbContextOptionsBuilder<TestContext>()
            .UseKingbase(TestSupport.ConnectionString, KingbaseCompatibilityMode.PostgreSql);
        var extension = (KingbaseOptionsExtension)TestSupport.Extension(builder.Options).WithMaxBatchSize(2);
        ((IDbContextOptionsBuilderInfrastructure)builder).AddOrUpdateExtension(extension);

        var exception = Assert.Throws<InvalidOperationException>(() =>
        {
            using var context = new TestContext(builder.Options);
            _ = context.Model;
        });
        Assert.Contains("MaxBatchSize", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Configuration_performs_no_network_io_even_for_unresolvable_host()
    {
        var options = new DbContextOptionsBuilder<TestContext>()
            .UseKingbase(
                "Host=does-not-exist.invalid;Port=54321;Database=test;Username=test;SSL Mode=Disable",
                KingbaseCompatibilityMode.MySql)
            .Options;

        using var context = new TestContext(options);
        Assert.Equal(KingbaseCompatibilityMode.MySql, TestSupport.Extension(context.GetService<IDbContextOptions>()).CompatibilityMode);
    }

    private sealed class OtherConnection : DbConnection
    {
        [System.Diagnostics.CodeAnalysis.AllowNull]
        public override string ConnectionString { get; set; } = "Host=localhost";
        public override string Database => "test";
        public override string DataSource => "localhost";
        public override string ServerVersion => "0";
        public override System.Data.ConnectionState State => System.Data.ConnectionState.Closed;
        public override void ChangeDatabase(string databaseName) => throw new NotSupportedException();
        public override void Close() { }
        public override void Open() => throw new NotSupportedException();
        protected override DbTransaction BeginDbTransaction(System.Data.IsolationLevel isolationLevel) => throw new NotSupportedException();
        protected override DbCommand CreateDbCommand() => throw new NotSupportedException();
    }
}
