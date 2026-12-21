using System.Data.Common;
using Kingbase.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Scaffolding;
using Microsoft.Extensions.DependencyInjection;

namespace Kingbase.EntityFrameworkCore.UnitTests;

public sealed class DesignTimeTests
{
    [Theory]
    [InlineData(KingbaseCompatibilityMode.PostgreSql, "PostgreSql")]
    [InlineData(KingbaseCompatibilityMode.Oracle, "Oracle")]
    [InlineData(KingbaseCompatibilityMode.MySql, "MySql")]
    [InlineData(KingbaseCompatibilityMode.SqlServer, "SqlServer")]
    public void Provider_code_generator_emits_the_explicit_mode(
        KingbaseCompatibilityMode mode,
        string driverMode)
    {
        var generator = CreateGenerator();
        var connectionString = TestSupport.ConnectionString + ";Compatibility Mode=" + driverMode;

        var fragment = generator.GenerateUseProvider(connectionString);

        Assert.Equal("UseKingbase", fragment.Method);
        Assert.Equal(connectionString, fragment.Arguments[0]);
        Assert.Equal(mode, fragment.Arguments[1]);
    }

    [Theory]
    [InlineData("Host=localhost;Database=test")]
    [InlineData("Host=localhost;Database=test;Compatibility Mode=Auto")]
    public void Provider_code_generator_rejects_missing_or_automatic_mode(string connectionString)
    {
        var generator = CreateGenerator();

        var exception = Assert.Throws<InvalidOperationException>(() => generator.GenerateUseProvider(connectionString));
        Assert.Contains("Compatibility Mode", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Database_model_factory_rejects_missing_mode_before_connecting()
    {
        var factory = CreateFactory();

        var exception = Assert.Throws<InvalidOperationException>(() => factory.Create(
            "Host=does-not-exist.invalid;Port=1;Database=test;Username=test;SSL Mode=Disable;Pooling=false",
            new DatabaseModelFactoryOptions()));
        Assert.Contains("Compatibility Mode", exception.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentNullException>(() => factory.Create((DbConnection)null!, new DatabaseModelFactoryOptions()));
    }

    [Fact]
    public void Design_time_services_resolve_provider_components()
    {
        var services = new ServiceCollection();
        new KingbaseDesignTimeServices().ConfigureDesignTimeServices(services);
        using var provider = services.BuildServiceProvider();

        Assert.IsType<KingbaseProviderConfigurationCodeGenerator>(
            provider.GetRequiredService<IProviderConfigurationCodeGenerator>());
        Assert.IsType<KingbaseScaffoldingTypeMapper>(
            provider.GetRequiredService<Microsoft.EntityFrameworkCore.Scaffolding.Internal.IScaffoldingTypeMapper>());
    }

    [Fact]
    public void Scaffolding_mapper_keeps_clr_type_and_explicit_store_type()
    {
        var mapper = new KingbaseScaffoldingTypeMapper();
        var info = mapper.FindMapping("number(10,0)", keyOrIndex: true, rowVersion: false, typeof(int));

        Assert.NotNull(info);
        Assert.Equal(typeof(int), info!.ClrType);
        Assert.False(info.IsInferred);
    }

    private static KingbaseProviderConfigurationCodeGenerator CreateGenerator()
        => new(new ProviderCodeGeneratorDependencies([]));

    private static KingbaseDatabaseModelFactory CreateFactory()
        => new(new ThrowingReporter());

    private sealed class ThrowingReporter : Microsoft.EntityFrameworkCore.Design.Internal.IOperationReporter
    {
        public void WriteError(string message) => throw new InvalidOperationException(message);
        public void WriteWarning(string message) => throw new InvalidOperationException(message);
        public void WriteInformation(string message)
        {
        }
        public void WriteVerbose(string message)
        {
        }
    }
}
