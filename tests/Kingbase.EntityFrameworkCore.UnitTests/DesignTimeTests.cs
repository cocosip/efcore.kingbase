using System.Data.Common;
using Kingbase.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Design.Internal;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Scaffolding;
using Microsoft.EntityFrameworkCore.Scaffolding.Metadata;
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

    [Fact]
    public void Reverse_engineering_omits_constraints_that_reference_skipped_columns()
    {
        var principal = new DatabaseTable { Schema = "app", Name = "principal" };
        var id = new DatabaseColumn { Table = principal, Name = "Id", StoreType = "integer", IsNullable = false };
        var payload = new DatabaseColumn { Table = principal, Name = "Payload", StoreType = "jsonb", IsNullable = false };
        principal.Columns.Add(id);
        principal.Columns.Add(payload);
        principal.PrimaryKey = new DatabasePrimaryKey { Table = principal, Name = "PK_principal" };
        principal.PrimaryKey.Columns.Add(id);
        principal.PrimaryKey.Columns.Add(payload);
        var danglingUnique = new DatabaseUniqueConstraint { Table = principal, Name = "UQ_payload" };
        danglingUnique.Columns.Add(payload);
        principal.UniqueConstraints.Add(danglingUnique);
        var retainedUnique = new DatabaseUniqueConstraint { Table = principal, Name = "UQ_id" };
        retainedUnique.Columns.Add(id);
        principal.UniqueConstraints.Add(retainedUnique);

        var child = new DatabaseTable { Schema = "app", Name = "child" };
        var childId = new DatabaseColumn { Table = child, Name = "Id", StoreType = "integer", IsNullable = false };
        var parentReference = new DatabaseColumn { Table = child, Name = "ParentId", StoreType = "integer", IsNullable = false };
        var skippedDependent = new DatabaseColumn { Table = child, Name = "Unsupported", StoreType = "jsonb", IsNullable = false };
        child.Columns.Add(childId);
        child.Columns.Add(parentReference);
        child.Columns.Add(skippedDependent);
        var danglingByPrincipal = new DatabaseForeignKey
        {
            Table = child,
            PrincipalTable = principal,
            Name = "FK_child_principal",
            OnDelete = ReferentialAction.Cascade,
        };
        danglingByPrincipal.Columns.Add(parentReference);
        danglingByPrincipal.PrincipalColumns.Add(payload);
        child.ForeignKeys.Add(danglingByPrincipal);
        var danglingByDependent = new DatabaseForeignKey
        {
            Table = child,
            PrincipalTable = principal,
            Name = "FK_child_unsupported",
            OnDelete = ReferentialAction.Restrict,
        };
        danglingByDependent.Columns.Add(skippedDependent);
        danglingByDependent.PrincipalColumns.Add(id);
        child.ForeignKeys.Add(danglingByDependent);
        var retainedForeignKey = new DatabaseForeignKey
        {
            Table = child,
            PrincipalTable = principal,
            Name = "FK_child_id",
            OnDelete = ReferentialAction.Restrict,
        };
        retainedForeignKey.Columns.Add(childId);
        retainedForeignKey.PrincipalColumns.Add(id);
        child.ForeignKeys.Add(retainedForeignKey);

        principal.Columns.Remove(payload);
        child.Columns.Remove(skippedDependent);
        var reporter = new CollectingReporter();

        KingbaseDatabaseModelFactory.RemoveDanglingConstraints(principal, reporter);
        KingbaseDatabaseModelFactory.RemoveDanglingConstraints(child, reporter);

        Assert.Null(principal.PrimaryKey);
        Assert.Same(retainedUnique, Assert.Single(principal.UniqueConstraints));
        Assert.Same(retainedForeignKey, Assert.Single(child.ForeignKeys));
        Assert.Equal(4, reporter.Warnings.Count);
        Assert.Contains(reporter.Warnings, warning => warning.Contains("PK_principal", StringComparison.Ordinal));
        Assert.Contains(reporter.Warnings, warning => warning.Contains("UQ_payload", StringComparison.Ordinal));
        Assert.Contains(reporter.Warnings, warning => warning.Contains("FK_child_principal", StringComparison.Ordinal));
        Assert.Contains(reporter.Warnings, warning => warning.Contains("FK_child_unsupported", StringComparison.Ordinal));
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

    private sealed class CollectingReporter : IOperationReporter
    {
        public List<string> Warnings { get; } = [];
        public void WriteError(string message) => throw new InvalidOperationException(message);
        public void WriteWarning(string message) => Warnings.Add(message);
        public void WriteInformation(string message)
        {
        }
        public void WriteVerbose(string message)
        {
        }
    }
}
