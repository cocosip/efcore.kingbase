using KingbaseConnector;
using Kingbase.EntityFrameworkCore.Internal;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Scaffolding;

namespace Kingbase.EntityFrameworkCore.Design;

internal sealed class KingbaseProviderConfigurationCodeGenerator : ProviderCodeGenerator
{
    public KingbaseProviderConfigurationCodeGenerator(ProviderCodeGeneratorDependencies dependencies)
        : base(dependencies)
    {
    }

    public override MethodCallCodeFragment GenerateUseProvider(string connectionString)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionString);
        KingbaseConnectionStringBuilder builder;
        try
        {
            builder = new KingbaseConnectionStringBuilder(connectionString);
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException)
        {
            throw new ArgumentException("The Kingbase connection string is invalid.", nameof(connectionString), exception);
        }

        var mode = KingbaseConnectionConfiguration.ParseExplicitMode(builder);
        return new MethodCallCodeFragment("UseKingbase", connectionString, mode);
    }

    public override MethodCallCodeFragment GenerateUseProvider(
        string connectionString,
        MethodCallCodeFragment? providerOptions)
        => GenerateUseProvider(connectionString);

    public override MethodCallCodeFragment? GenerateProviderOptions() => null;

    public override MethodCallCodeFragment? GenerateContextOptions() => null;
}

