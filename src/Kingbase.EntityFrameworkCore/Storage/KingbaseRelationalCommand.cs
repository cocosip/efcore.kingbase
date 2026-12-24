using System.Data;
using System.Data.Common;
using System.Text;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kingbase.EntityFrameworkCore.Storage;

internal sealed class KingbaseRelationalCommandBuilderFactory : RelationalCommandBuilderFactory
{
    private readonly KingbaseCompatibilityMode _mode;

    public KingbaseRelationalCommandBuilderFactory(
        RelationalCommandBuilderDependencies dependencies,
        KingbaseCompatibilityMode mode)
        : base(dependencies)
    {
        Dependencies = dependencies;
        _mode = mode;
    }

    private new RelationalCommandBuilderDependencies Dependencies { get; }

    public override IRelationalCommandBuilder Create()
        => new KingbaseRelationalCommandBuilder(Dependencies, _mode);

    private sealed class KingbaseRelationalCommandBuilder : RelationalCommandBuilder
    {
        private readonly RelationalCommandBuilderDependencies _dependencies;
        private readonly KingbaseCompatibilityMode _mode;

        public KingbaseRelationalCommandBuilder(
            RelationalCommandBuilderDependencies dependencies,
            KingbaseCompatibilityMode mode)
            : base(dependencies)
        {
            _dependencies = dependencies;
            _mode = mode;
        }

        public override IRelationalCommand Build()
        {
            var command = (RelationalCommand)base.Build();
            return new KingbaseRelationalCommand(
                _dependencies,
                command.CommandText,
                command.LogCommandText,
                command.Parameters,
                _mode);
        }
    }
}

internal sealed class KingbaseRelationalCommand : RelationalCommand
{
    internal const string StoredProcedureMarker = "/*kingbase:stored-procedure";
    private readonly KingbaseCompatibilityMode _mode;

    public KingbaseRelationalCommand(
        RelationalCommandBuilderDependencies dependencies,
        string commandText,
        string logCommandText,
        IReadOnlyList<IRelationalParameter> parameters,
        KingbaseCompatibilityMode mode)
        : base(dependencies, commandText, logCommandText, parameters)
    {
        _mode = mode;
    }

    public override DbCommand CreateDbCommand(
        RelationalCommandParameterObject parameterObject,
        Guid commandId,
        DbCommandMethod commandMethod)
    {
        if (parameterObject.Context is { } context)
        {
            ValidateContextModel(context, _mode);
        }

        var command = base.CreateDbCommand(parameterObject, commandId, commandMethod);
        var text = command.CommandText;
        if (!text.StartsWith(StoredProcedureMarker, StringComparison.Ordinal))
        {
            return command;
        }

        var commentEnd = text.IndexOf("*/", StringComparison.Ordinal);
        if (commentEnd < 0)
        {
            return command;
        }

        var mappings = text.Substring(
            StoredProcedureMarker.Length,
            commentEnd - StoredProcedureMarker.Length);
        foreach (var mapping in mappings.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = mapping.IndexOf('=');
            if (equals <= 0)
            {
                continue;
            }

            var runtimeName = Uri.UnescapeDataString(mapping[..equals]);
            var storeName = Uri.UnescapeDataString(mapping[(equals + 1)..]);
            foreach (DbParameter parameter in command.Parameters)
            {
                var name = parameter.ParameterName.TrimStart('@', ':');
                if (string.Equals(name, runtimeName, StringComparison.Ordinal))
                {
                    parameter.ParameterName = parameter.ParameterName.StartsWith('@')
                        ? "@" + storeName
                        : storeName;
                }
            }
        }

        var call = text.Substring(commentEnd + 2).TrimStart();
        if (!call.StartsWith("CALL ", StringComparison.OrdinalIgnoreCase))
        {
            return command;
        }

        var open = call.IndexOf('(');
        if (open < 0)
        {
            return command;
        }

        command.CommandText = ParseRoutineName(call.Substring(5, open - 5));
        command.CommandType = CommandType.StoredProcedure;
        return command;
    }

    private static void ValidateContextModel(DbContext context, KingbaseCompatibilityMode mode)
    {
        if (context.Model.FindAnnotation(Metadata.KingbaseAnnotationNames.CompatibilityMode)?.Value is string generatedModeText
            && Enum.TryParse<KingbaseCompatibilityMode>(generatedModeText, ignoreCase: true, out var generatedMode)
            && generatedMode != mode)
        {
            throw new InvalidOperationException(
                $"Compiled model '{context.Model}' was generated for Kingbase compatibility mode "
                + $"'{generatedMode}', but options select '{mode}'. "
                + "Regenerate the compiled model for the configured mode.");
        }

        foreach (var entityType in context.Model.GetEntityTypes())
        {
            foreach (var property in entityType.GetProperties())
            {
                var actual = property.GetTypeMapping() switch
                {
                    KingbaseTypeMapping mapping => mapping.Mode,
                    KingbaseNativeTypeMapping native => native.Mode,
                    _ => (KingbaseCompatibilityMode?)null
                };
                if (actual is { } mappingMode && mappingMode != mode)
                {
                    throw new InvalidOperationException(
                        $"Type mapping for property '{entityType.DisplayName()}.{property.Name}' was generated for "
                        + $"Kingbase compatibility mode '{mappingMode}', but options select '{mode}'. "
                        + "Regenerate the compiled model for the configured mode.");
                }
            }
        }
    }

    private static string ParseRoutineName(string text)
    {
        var parts = new List<string>();
        var current = new StringBuilder();
        var index = 0;
        while (index < text.Length)
        {
            var character = text[index];
            if (character == '.' || char.IsWhiteSpace(character))
            {
                index++;
                continue;
            }

            if (character is '"' or '`' or '[')
            {
                var close = character switch { '"' => '"', '`' => '`', _ => ']' };
                index++;
                var value = new StringBuilder();
                while (index < text.Length)
                {
                    if (text[index] == close)
                    {
                        if (index + 1 < text.Length && text[index + 1] == close)
                        {
                            value.Append(close);
                            index += 2;
                            continue;
                        }

                        index++;
                        break;
                    }

                    value.Append(text[index++]);
                }

                parts.Add(value.ToString());
                continue;
            }

            while (index < text.Length && text[index] != '.')
            {
                current.Append(text[index++]);
            }

            parts.Add(current.ToString().Trim());
            current.Clear();
        }

        if (parts.Count is < 1 or > 2)
        {
            throw new InvalidOperationException("A stored procedure routine name must have one or two parts.");
        }

        return string.Join(".", parts);
    }
}
