#pragma warning disable EF1001 // Database model factory is the provider's design-time reverse-engineering extension point.
using System.Data;
using System.Data.Common;
using System.Globalization;
using KingbaseConnector;
using Kingbase.EntityFrameworkCore.Internal;
using Microsoft.EntityFrameworkCore.Design.Internal;
using Microsoft.EntityFrameworkCore.Metadata.Internal;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Scaffolding;
using Microsoft.EntityFrameworkCore.Scaffolding.Metadata;

namespace Kingbase.EntityFrameworkCore.Design;

internal sealed class KingbaseDatabaseModelFactory : IDatabaseModelFactory
{
    private readonly IOperationReporter _reporter;

    public KingbaseDatabaseModelFactory(IOperationReporter reporter)
        => _reporter = reporter;

    public DatabaseModel Create(string connectionString, DatabaseModelFactoryOptions options)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionString);
        ArgumentNullException.ThrowIfNull(options);

        KingbaseConnectionStringBuilder builder;
        try
        {
            builder = new KingbaseConnectionStringBuilder(connectionString);
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException)
        {
            throw new ArgumentException("The Kingbase connection string is invalid.", nameof(connectionString), exception);
        }

        _ = ParseExplicitMode(builder);
        using var connection = new KingbaseConnection(connectionString);
        return Create(connection, options);
    }

    public DatabaseModel Create(DbConnection connection, DatabaseModelFactoryOptions options)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(options);
        if (connection is not KingbaseConnection)
        {
            throw new ArgumentException("Scaffolding requires a KingbaseConnector.KingbaseConnection.", nameof(connection));
        }

        KingbaseConnectionStringBuilder builder;
        try
        {
            builder = new KingbaseConnectionStringBuilder(connection.ConnectionString);
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException)
        {
            throw new ArgumentException("The supplied KingbaseConnection has an invalid connection string.", nameof(connection), exception);
        }

        var mode = ParseExplicitMode(builder);
        var opened = connection.State == ConnectionState.Closed;
        if (opened)
        {
            connection.Open();
        }

        try
        {
            return ReadModel(connection, mode, options);
        }
        finally
        {
            if (opened)
            {
                connection.Close();
            }
        }
    }

    private static KingbaseCompatibilityMode ParseExplicitMode(KingbaseConnectionStringBuilder builder)
        => builder.CompatibilityMode switch
        {
            KingbaseConnector.KingbaseCompatibilityMode.PostgreSql => KingbaseCompatibilityMode.PostgreSql,
            KingbaseConnector.KingbaseCompatibilityMode.Oracle => KingbaseCompatibilityMode.Oracle,
            KingbaseConnector.KingbaseCompatibilityMode.MySql => KingbaseCompatibilityMode.MySql,
            KingbaseConnector.KingbaseCompatibilityMode.SqlServer => KingbaseCompatibilityMode.SqlServer,
            _ => throw new InvalidOperationException(
                "Scaffolding requires the connection string to contain an explicit Compatibility Mode=PostgreSql|Oracle|MySql|SqlServer value. Missing or Auto mode is not accepted because scaffold output needs a fixed mode.")
        };

    private DatabaseModel ReadModel(
        DbConnection connection,
        KingbaseCompatibilityMode mode,
        DatabaseModelFactoryOptions options)
    {
        var requestedSchemas = options.Schemas.Where(value => !string.IsNullOrEmpty(value)).ToList();
        if (requestedSchemas.Count == 0)
        {
            requestedSchemas.Add(ReadCurrentSchema(connection, mode));
        }

        var tableFilter = new HashSet<string>(options.Tables, StringComparer.Ordinal);
        var model = new DatabaseModel
        {
            DatabaseName = connection.Database,
            DefaultSchema = requestedSchemas.Count == 1 ? requestedSchemas[0] : null
        };
        var tables = new Dictionary<(string Schema, string Name), DatabaseTable>();
        var columnInfo = new Dictionary<(DatabaseTable Table, string Name), ColumnMetadata>();

        ReadTables(connection, mode, requestedSchemas, tableFilter, tables);
        ReadColumns(connection, mode, requestedSchemas, tables, columnInfo);
        ReadPrimaryAndUniqueConstraints(connection, requestedSchemas, tables);
        ReadIndexes(connection, mode, requestedSchemas, tables);
        ReadForeignKeys(connection, requestedSchemas, tables);
        ReadCheckConstraints(connection, requestedSchemas, tables);
        ReadSequences(connection, requestedSchemas, model);

        foreach (var table in tables.Values)
        {
            model.Tables.Add(table);
            table.Database = model;
            var keyColumns = table.PrimaryKey is null
                ? new HashSet<string>(StringComparer.Ordinal)
                : new HashSet<string>(table.PrimaryKey.Columns.Select(column => column.Name), StringComparer.Ordinal);
            foreach (var column in table.Columns.ToList())
            {
                var metadata = columnInfo[(table, column.Name)];
                var (clrType, storeType) = ResolveType(mode, metadata, keyColumns.Contains(column.Name));
                if (clrType is null || storeType is null)
                {
                    _reporter.WriteWarning(
                        $"Column '{table.Schema}.{table.Name}.{column.Name}' has unsupported type '{metadata.UdtName ?? metadata.DataType}' and was skipped.");
                    table.Columns.Remove(column);
                    continue;
                }

                column.StoreType = storeType;
                column[ScaffoldingAnnotationNames.ClrType] = clrType;
            }
        }

        foreach (var table in tables.Values)
        {
            RemoveDanglingConstraints(table, _reporter);
            foreach (var index in table.Indexes.ToList())
            {
                if (index.Columns.Any(column => !table.Columns.Contains(column)))
                {
                    table.Indexes.Remove(index);
                }
            }
        }

        return model;
    }

    internal static void RemoveDanglingConstraints(DatabaseTable table, IOperationReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(reporter);
        if (table.PrimaryKey is { } primaryKey
            && primaryKey.Columns.Any(column => !table.Columns.Contains(column)))
        {
            table.PrimaryKey = null;
            reporter.WriteWarning(
                $"Primary key '{table.Schema}.{table.Name}.{primaryKey.Name}' references a skipped column and was omitted.");
        }

        foreach (var unique in table.UniqueConstraints.ToList())
        {
            if (unique.Columns.Any(column => !table.Columns.Contains(column)))
            {
                table.UniqueConstraints.Remove(unique);
                reporter.WriteWarning(
                    $"Unique constraint '{table.Schema}.{table.Name}.{unique.Name}' references a skipped column and was omitted.");
            }
        }

        foreach (var foreignKey in table.ForeignKeys.ToList())
        {
            var principal = foreignKey.PrincipalTable;
            if (foreignKey.Columns.Any(column => !table.Columns.Contains(column))
                || principal is null
                || foreignKey.PrincipalColumns.Any(column => !principal.Columns.Contains(column)))
            {
                table.ForeignKeys.Remove(foreignKey);
                reporter.WriteWarning(
                    $"Foreign key '{table.Schema}.{table.Name}.{foreignKey.Name}' references a skipped column and was omitted.");
            }
        }
    }

    private static void ReadTables(
        DbConnection connection,
        KingbaseCompatibilityMode mode,
        IReadOnlyList<string> schemas,
        HashSet<string> tableFilter,
        Dictionary<(string Schema, string Name), DatabaseTable> tables)
    {
        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT n.nspname, c.relname, d.description, c.relkind::text "
            + "FROM pg_catalog.pg_class c "
            + "JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace "
            + "LEFT JOIN pg_catalog.pg_description d ON d.objoid = c.oid AND d.objsubid = 0 "
            + "WHERE c.relkind IN ('r', 'p', 'v') AND n.nspname IN (" + AddSchemaParameters(command, schemas) + ") "
            + "ORDER BY n.nspname, c.relname";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var schema = reader.GetString(0);
            var name = reader.GetString(1);
            if (tableFilter.Count > 0 && !tableFilter.Contains(name) && !tableFilter.Contains(schema + "." + name))
            {
                continue;
            }

            var comment = GetNullableString(reader, 2);
            var relkind = reader.GetString(3);
            tables[(schema, name)] = relkind == "v"
                ? new DatabaseView
                {
                    Schema = schema,
                    Name = name,
                    Comment = comment
                }
                : new DatabaseTable
            {
                Schema = schema,
                Name = name,
                Comment = comment
            };
        }
    }

    private static void ReadColumns(
        DbConnection connection,
        KingbaseCompatibilityMode mode,
        IReadOnlyList<string> schemas,
        Dictionary<(string Schema, string Name), DatabaseTable> tables,
        Dictionary<(DatabaseTable Table, string Name), ColumnMetadata> columnInfo)
    {
        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT n.nspname, c.relname, a.attname, t.typname, a.atttypmod, a.attnotnull, "
            + "pg_catalog.pg_get_expr(ad.adbin, ad.adrelid), a.attidentity, a.attgenerated, d.description "
            + "FROM pg_catalog.pg_attribute a "
            + "JOIN pg_catalog.pg_class c ON c.oid = a.attrelid "
            + "JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace "
            + "JOIN pg_catalog.pg_type t ON t.oid = a.atttypid "
            + "LEFT JOIN pg_catalog.pg_attrdef ad ON ad.adrelid = a.attrelid AND ad.adnum = a.attnum "
            + "LEFT JOIN pg_catalog.pg_description d ON d.objoid = a.attrelid AND d.objsubid = a.attnum "
            + "WHERE n.nspname IN (" + AddSchemaParameters(command, schemas) + ") "
            + "AND c.relkind IN ('r', 'p', 'v') AND a.attnum > 0 AND NOT a.attisdropped "
            + "ORDER BY n.nspname, c.relname, a.attnum";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var schema = reader.GetString(0);
            var tableName = reader.GetString(1);
            var name = reader.GetString(2);
            if (!tables.TryGetValue((schema, tableName), out var table))
            {
                continue;
            }

            var dataType = reader.GetString(3);
            var udtName = dataType;
            var typeModifier = Convert.ToInt32(reader.GetValue(4), CultureInfo.InvariantCulture);
            var isNullable = !reader.GetBoolean(5);
            var expression = GetNullableString(reader, 6);
            var identity = GetNullableString(reader, 7);
            var generated = GetNullableString(reader, 8);
            var comment = GetNullableString(reader, 9);
            var isIdentity = !string.IsNullOrEmpty(identity);
            var isGenerated = !string.IsNullOrEmpty(generated);
            var (maxLength, precision, scale, dateTimePrecision) = ReadTypeFacets(dataType, typeModifier);
            var defaultSql = isGenerated ? null : expression;
            var generationExpression = isGenerated ? expression : null;

            var isSerial = defaultSql is not null
                && defaultSql.StartsWith("nextval(", StringComparison.OrdinalIgnoreCase);
            var column = new DatabaseColumn
            {
                Table = table,
                Name = name,
                IsNullable = isNullable,
                Comment = comment
            };
            if (isGenerated && generationExpression is not null)
            {
                column.ComputedColumnSql = generationExpression;
                column.IsStored = true;
                column.ValueGenerated = ValueGenerated.OnAddOrUpdate;
            }
            else if (isIdentity || isSerial)
            {
                column.ValueGenerated = ValueGenerated.OnAdd;
            }
            else if (defaultSql is not null)
            {
                column.DefaultValueSql = defaultSql;
            }

            var metadata = new ColumnMetadata(
                dataType,
                udtName,
                maxLength,
                precision,
                scale,
                dateTimePrecision,
                isIdentity || isSerial);
            columnInfo[(table, name)] = metadata;
            table.Columns.Add(column);
        }
    }

    private static (int? MaxLength, int? Precision, int? Scale, int? DateTimePrecision) ReadTypeFacets(
        string typeName,
        int typeModifier)
    {
        switch (typeName)
        {
            case "varchar":
            case "varcharbyte":
            case "bpchar":
            case "charbyte":
            case "ncharbyte":
                return (typeModifier > 4 ? typeModifier - 4 : null, null, null, null);
            case "numeric":
                if (typeModifier > 4)
                {
                    var packed = typeModifier - 4;
                    return (null, (packed >> 16) & 0xFFFF, packed & 0xFFFF, null);
                }

                return (null, null, null, null);
            case "time":
            case "timetz":
            case "timestamp":
            case "timestamptz":
                return (null, null, null, typeModifier >= 0 ? typeModifier : 6);
            default:
                return (null, null, null, null);
        }
    }

    private static void ReadPrimaryAndUniqueConstraints(
        DbConnection connection,
        IReadOnlyList<string> schemas,
        Dictionary<(string Schema, string Name), DatabaseTable> tables)
    {
        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT n.nspname, c.relname, con.conname, con.contype::text, a.attname "
            + "FROM pg_catalog.pg_constraint con "
            + "JOIN pg_catalog.pg_class c ON c.oid = con.conrelid "
            + "JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace "
            + "JOIN LATERAL unnest(con.conkey) WITH ORDINALITY AS k(attnum, ord) ON true "
            + "JOIN pg_catalog.pg_attribute a ON a.attrelid = con.conrelid AND a.attnum = k.attnum "
            + "WHERE con.contype IN ('p', 'u') AND n.nspname IN (" + AddSchemaParameters(command, schemas) + ") "
            + "ORDER BY n.nspname, c.relname, con.conname, k.ord";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var schema = reader.GetString(0);
            var tableName = reader.GetString(1);
            var constraintName = reader.GetString(2);
            var constraintType = reader.GetString(3);
            var columnName = reader.GetString(4);
            if (!tables.TryGetValue((schema, tableName), out var table))
            {
                continue;
            }

            var column = table.Columns.FirstOrDefault(value => value.Name == columnName);
            if (column is null)
            {
                continue;
            }

            if (constraintType == "p")
            {
                table.PrimaryKey ??= new DatabasePrimaryKey { Table = table, Name = constraintName };
                if (!table.PrimaryKey.Columns.Contains(column))
                {
                    table.PrimaryKey.Columns.Add(column);
                }
            }
            else
            {
                var unique = table.UniqueConstraints.FirstOrDefault(value => value.Name == constraintName);
                if (unique is null)
                {
                    unique = new DatabaseUniqueConstraint { Table = table, Name = constraintName };
                    table.UniqueConstraints.Add(unique);
                }

                if (!unique.Columns.Contains(column))
                {
                    unique.Columns.Add(column);
                }
            }
        }
    }

    private void ReadIndexes(
        DbConnection connection,
        KingbaseCompatibilityMode mode,
        IReadOnlyList<string> schemas,
        Dictionary<(string Schema, string Name), DatabaseTable> tables)
    {
        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT n.nspname, t.relname, i.relname, ix.indisunique, a.attname, k.ord, "
            + "pg_catalog.pg_get_indexdef(ix.indexrelid, k.ord::int, true), "
            + "pg_catalog.pg_get_expr(ix.indpred, ix.indrelid), "
            + "am.amname, ix.indnkeyatts, ix.indnatts, "
            + "CASE WHEN opt.val IS NULL THEN false ELSE (opt.val & 1) <> 0 END "
            + "FROM pg_catalog.pg_index ix "
            + "JOIN pg_catalog.pg_class t ON t.oid = ix.indrelid "
            + "JOIN pg_catalog.pg_namespace n ON n.oid = t.relnamespace "
            + "JOIN pg_catalog.pg_class i ON i.oid = ix.indexrelid "
            + "JOIN pg_catalog.pg_am am ON am.oid = i.relam "
            + "JOIN LATERAL unnest(ix.indkey) WITH ORDINALITY AS k(attnum, ord) ON true "
            + "LEFT JOIN pg_catalog.pg_attribute a ON a.attrelid = t.oid AND a.attnum = k.attnum AND k.attnum <> 0 "
            + "LEFT JOIN LATERAL unnest(ix.indoption) WITH ORDINALITY AS opt(val, ord) ON opt.ord = k.ord "
            + "WHERE NOT ix.indisprimary AND k.ord <= ix.indnkeyatts "
            + "AND NOT EXISTS (SELECT 1 FROM pg_catalog.pg_constraint con WHERE con.conindid = ix.indexrelid) "
            + "AND n.nspname IN (" + AddSchemaParameters(command, schemas) + ") "
            + "ORDER BY n.nspname, t.relname, i.relname, k.ord";
        var unsupportedIndexes = new HashSet<string>(StringComparer.Ordinal);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var schema = reader.GetString(0);
            var tableName = reader.GetString(1);
            var indexName = reader.GetString(2);
            var isUnique = reader.GetBoolean(3);
            var columnName = GetNullableString(reader, 4);
            var keyDefinition = reader.GetString(6);
            var filter = GetNullableString(reader, 7);
            var accessMethod = reader.GetString(8);
            var keyColumnCount = Convert.ToInt32(reader.GetValue(9), CultureInfo.InvariantCulture);
            var totalColumnCount = Convert.ToInt32(reader.GetValue(10), CultureInfo.InvariantCulture);
            var isDescending = reader.GetBoolean(11);
            if (!tables.TryGetValue((schema, tableName), out var table))
            {
                continue;
            }

            if (table is DatabaseView)
            {
                continue;
            }

            string? unsupportedReason = null;
            if (columnName is null)
            {
                unsupportedReason = $"expression key '{keyDefinition}'";
            }
            else if (!string.Equals(accessMethod, "btree", StringComparison.Ordinal))
            {
                unsupportedReason = $"access method '{accessMethod}'";
            }
            else if (totalColumnCount > keyColumnCount)
            {
                unsupportedReason = "included (non-key) columns";
            }

            if (unsupportedReason is not null)
            {
                if (unsupportedIndexes.Add(schema + "." + tableName + "." + indexName))
                {
                    _reporter.WriteWarning(
                        $"Index '{schema}.{tableName}.{indexName}' uses unsupported {unsupportedReason} and was skipped.");
                }

                continue;
            }

            var column = table.Columns.FirstOrDefault(value => value.Name == columnName);
            if (column is null)
            {
                if (unsupportedIndexes.Add(schema + "." + tableName + "." + indexName))
                {
                    _reporter.WriteWarning(
                        $"Index '{schema}.{tableName}.{indexName}' references column '{columnName}' that was not scaffolded and was skipped.");
                }

                continue;
            }

            var index = table.Indexes.FirstOrDefault(value => value.Name == indexName);
            if (index is null)
            {
                index = new DatabaseIndex
                {
                    Table = table,
                    Name = indexName,
                    IsUnique = isUnique,
                    Filter = filter
                };
                table.Indexes.Add(index);
            }

            if (!index.Columns.Contains(column))
            {
                index.Columns.Add(column);
                index.IsDescending.Add(isDescending);
            }
        }
    }

    private void ReadForeignKeys(
        DbConnection connection,
        IReadOnlyList<string> schemas,
        Dictionary<(string Schema, string Name), DatabaseTable> tables)
    {
        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT n.nspname, t.relname, c.conname, rn.nspname, rt.relname, a.attname, ra.attname, c.confdeltype, c.confupdtype, k.ord "
            + "FROM pg_catalog.pg_constraint c "
            + "JOIN pg_catalog.pg_class t ON t.oid = c.conrelid "
            + "JOIN pg_catalog.pg_namespace n ON n.oid = t.relnamespace "
            + "JOIN pg_catalog.pg_class rt ON rt.oid = c.confrelid "
            + "JOIN pg_catalog.pg_namespace rn ON rn.oid = rt.relnamespace "
            + "JOIN LATERAL unnest(c.conkey) WITH ORDINALITY AS k(attnum, ord) ON true "
            + "JOIN LATERAL unnest(c.confkey) WITH ORDINALITY AS fk(attnum, ord) ON fk.ord = k.ord "
            + "JOIN pg_catalog.pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = k.attnum "
            + "JOIN pg_catalog.pg_attribute ra ON ra.attrelid = c.confrelid AND ra.attnum = fk.attnum "
            + "WHERE c.contype = 'f' AND n.nspname IN (" + AddSchemaParameters(command, schemas) + ") "
            + "ORDER BY n.nspname, t.relname, c.conname, k.ord";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var schema = reader.GetString(0);
            var tableName = reader.GetString(1);
            var constraintName = reader.GetString(2);
            var principalSchema = reader.GetString(3);
            var principalTableName = reader.GetString(4);
            var columnName = reader.GetString(5);
            var principalColumnName = reader.GetString(6);
            var deleteAction = reader.GetString(7);
            var updateAction = reader.GetString(8);
            if (!tables.TryGetValue((schema, tableName), out var table)
                || !tables.TryGetValue((principalSchema, principalTableName), out var principalTable))
            {
                continue;
            }

            var column = table.Columns.FirstOrDefault(value => value.Name == columnName);
            var principalColumn = principalTable.Columns.FirstOrDefault(value => value.Name == principalColumnName);
            if (column is null || principalColumn is null)
            {
                continue;
            }

            var foreignKey = table.ForeignKeys.FirstOrDefault(value => value.Name == constraintName);
            if (foreignKey is null)
            {
                foreignKey = new DatabaseForeignKey
                {
                    Table = table,
                    PrincipalTable = principalTable,
                    Name = constraintName,
                    OnDelete = MapReferentialAction(deleteAction)
                };
                table.ForeignKeys.Add(foreignKey);
                if (updateAction != "a")
                {
                    foreignKey.AddAnnotation(
                        "Kingbase:OnUpdate",
                        updateAction switch
                        {
                            "r" => "Restrict",
                            "c" => "Cascade",
                            "n" => "SetNull",
                            "d" => "SetDefault",
                            _ => updateAction
                        });
                    _reporter.WriteWarning(
                        $"Foreign key '{schema}.{tableName}.{constraintName}' uses ON UPDATE action '{updateAction}', which EF scaffolding does not model; the definition was recorded as a Kingbase:OnUpdate annotation.");
                }
            }

            if (!foreignKey.Columns.Contains(column))
            {
                foreignKey.Columns.Add(column);
                foreignKey.PrincipalColumns.Add(principalColumn);
            }
        }
    }

    private void ReadCheckConstraints(
        DbConnection connection,
        IReadOnlyList<string> schemas,
        Dictionary<(string Schema, string Name), DatabaseTable> tables)
    {
        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT n.nspname, c.relname, con.conname, pg_catalog.pg_get_constraintdef(con.oid, true) "
            + "FROM pg_catalog.pg_constraint con "
            + "JOIN pg_catalog.pg_class c ON c.oid = con.conrelid "
            + "JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace "
            + "WHERE con.contype = 'c' AND n.nspname IN (" + AddSchemaParameters(command, schemas) + ") "
            + "ORDER BY n.nspname, c.relname, con.conname";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var schema = reader.GetString(0);
            var tableName = reader.GetString(1);
            var constraintName = reader.GetString(2);
            var definition = reader.GetString(3);
            if (!tables.TryGetValue((schema, tableName), out var table) || table is DatabaseView)
            {
                continue;
            }

            table.AddAnnotation("Kingbase:CheckConstraint." + constraintName, definition);
            _reporter.WriteWarning(
                $"Check constraint '{schema}.{tableName}.{constraintName}' is not scaffolded by EF Core; definition: {definition}");
        }
    }

    private void ReadSequences(
        DbConnection connection,
        IReadOnlyList<string> schemas,
        DatabaseModel model)
    {
        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT n.nspname, c.relname, pg_catalog.format_type(s.seqtypid, NULL), "
            + "s.seqstart, s.seqincrement, s.seqmin, s.seqmax, s.seqcycle "
            + "FROM pg_catalog.pg_sequence s "
            + "JOIN pg_catalog.pg_class c ON c.oid = s.seqrelid "
            + "JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace "
            + "WHERE n.nspname IN (" + AddSchemaParameters(command, schemas) + ") "
            + "ORDER BY n.nspname, c.relname";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            model.Sequences.Add(new DatabaseSequence
            {
                Database = model,
                Schema = reader.GetString(0),
                Name = reader.GetString(1),
                StoreType = reader.GetString(2),
                StartValue = reader.GetInt64(3),
                IncrementBy = Convert.ToInt32(reader.GetValue(4), CultureInfo.InvariantCulture),
                MinValue = reader.GetInt64(5),
                MaxValue = reader.GetInt64(6),
                IsCyclic = reader.GetBoolean(7)
            });
        }
    }

    private string ReadCurrentSchema(DbConnection connection, KingbaseCompatibilityMode mode)
    {
        using var command = connection.CreateCommand();
        command.CommandText = KingbaseSchemaGuard.CurrentSchemaSql(mode);
        return Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture)
            ?? throw new InvalidOperationException("The server did not return a current schema.");
    }

    private static (Type? ClrType, string? StoreType) ResolveType(
        KingbaseCompatibilityMode mode,
        ColumnMetadata metadata,
        bool isKey)
    {
        var raw = (metadata.UdtName ?? metadata.DataType ?? string.Empty).Trim().ToLowerInvariant().Trim('"');
        if (raw.EndsWith("[]", StringComparison.Ordinal))
        {
            return (null, null);
        }

        if (mode == KingbaseCompatibilityMode.Oracle)
        {
            return ResolveOracleType(raw, metadata, isKey);
        }

        var canonical = raw switch
        {
            "bool" or "boolean" or "bit" => "boolean",
            "int2" or "smallint" or "tinyint" or "smallserial" => "smallint",
            "int4" or "integer" or "int" or "mediumint" or "serial" => "integer",
            "int8" or "bigint" or "bigserial" => "bigint",
            "numeric" or "decimal" or "number" => "numeric",
            "float4" or "real" or "float" => "real",
            "float8" or "double precision" or "double" => "double precision",
            "varchar" or "varcharbyte" or "character varying" or "nvarchar" or "varchar2" or "nvarchar2" => "character varying",
            "bpchar" or "char" or "charbyte" or "ncharbyte" or "character" or "nchar" => "character",
            "text" or "clob" or "tinytext" or "mediumtext" or "longtext" => "text",
            "bytea" or "blob" or "binary" or "varbinary" or "image" => "bytea",
            "uuid" or "uniqueidentifier" => "uuid",
            "date" => "date",
            "time" or "time without time zone" => "time without time zone",
            "timestamp" or "timestamp without time zone" or "datetime" or "datetime2" or "smalldatetime" => "timestamp without time zone",
            "timestamptz" or "timestamp with time zone" or "datetimeoffset" => "timestamp with time zone",
            "interval" => "interval",
            _ => null
        };
        if (canonical is null)
        {
            return (null, null);
        }

        if (canonical == "character varying" || canonical == "character")
        {
            var size = metadata.MaxLength;
            if (canonical == "character" && size is null)
            {
                size = 1;
            }

            var store = size is null ? "text" : canonical + "(" + size.Value.ToString(CultureInfo.InvariantCulture) + ")";
            return (typeof(string), store);
        }

        if (canonical == "numeric")
        {
            string store;
            if (metadata.Precision is null)
            {
                store = "numeric";
            }
            else
            {
                var scale = metadata.Scale ?? 0;
                store = $"numeric({metadata.Precision.Value.ToString(CultureInfo.InvariantCulture)},{scale.ToString(CultureInfo.InvariantCulture)})";
            }

            return (typeof(decimal), store);
        }

        if (canonical is "time without time zone" or "timestamp without time zone" or "timestamp with time zone")
        {
            var store = metadata.DateTimePrecision is { } precision
                ? canonical.Insert(canonical.IndexOf(' '), "(" + precision.ToString(CultureInfo.InvariantCulture) + ")")
                : canonical;
            var clrType = canonical == "time without time zone"
                ? typeof(TimeOnly)
                : canonical == "timestamp without time zone" ? typeof(DateTime) : typeof(DateTimeOffset);
            return (clrType, store);
        }

        return canonical switch
        {
            "boolean" => (typeof(bool), "boolean"),
            "smallint" => (typeof(short), "smallint"),
            "integer" => (typeof(int), "integer"),
            "bigint" => (typeof(long), "bigint"),
            "real" => (typeof(float), "real"),
            "double precision" => (typeof(double), "double precision"),
            "text" => (typeof(string), "text"),
            "bytea" => (typeof(byte[]), "bytea"),
            "uuid" => (typeof(Guid), "uuid"),
            "date" => (typeof(DateOnly), "date"),
            "interval" => (typeof(TimeSpan), "interval"),
            _ => (null, null)
        };
    }

    private static (Type? ClrType, string? StoreType) ResolveOracleType(
        string raw,
        ColumnMetadata metadata,
        bool isKey)
    {
        if (raw is "number" or "numeric" or "decimal")
        {
            var precision = metadata.Precision;
            var scale = metadata.Scale ?? 0;
            if (precision is null)
            {
                return (typeof(decimal), "number");
            }

            var store = $"number({precision.Value.ToString(CultureInfo.InvariantCulture)},{scale.ToString(CultureInfo.InvariantCulture)})";
            if (scale == 0 && precision == 5)
            {
                return (typeof(short), store);
            }

            if (scale == 0 && precision == 10)
            {
                return (typeof(int), store);
            }

            if (scale == 0 && precision == 19)
            {
                return (typeof(long), store);
            }

            if (scale == 0 && precision == 20)
            {
                return (typeof(ulong), store);
            }

            return (typeof(decimal), store);
        }

        if (raw is "bool" or "boolean")
        {
            return (typeof(bool), "boolean");
        }

        if (raw is "int2" or "smallint" or "tinyint")
        {
            return (typeof(short), "smallint");
        }

        if (raw is "int4" or "integer" or "int" or "mediumint")
        {
            return (typeof(int), "integer");
        }

        if (raw is "int8" or "bigint")
        {
            return (typeof(long), "bigint");
        }

        if (raw is "float4" or "real" or "float")
        {
            return (typeof(float), "real");
        }

        if (raw is "float8" or "double precision" or "double")
        {
            return (typeof(double), "double precision");
        }

        if (raw is "varchar2" or "varchar" or "nvarchar2" or "nvarchar" or "character varying")
        {
            return metadata.MaxLength is { } size
                ? (typeof(string), $"varchar2({size.ToString(CultureInfo.InvariantCulture)})")
                : (typeof(string), "clob");
        }

        if (raw is "bpchar" or "char" or "character" or "nchar")
        {
            var size = metadata.MaxLength ?? 1;
            return (typeof(string), $"char({size.ToString(CultureInfo.InvariantCulture)})");
        }

        if (raw is "clob" or "text")
        {
            return (typeof(string), "clob");
        }

        if (raw is "blob" or "bytea" or "raw")
        {
            return (typeof(byte[]), "blob");
        }

        if (raw is "uuid")
        {
            return (typeof(Guid), "char(36)");
        }

        if (raw is "date")
        {
            return (typeof(DateOnly), "date");
        }

        if (raw is "time" or "time without time zone")
        {
            return (typeof(TimeOnly), FormatTemporal("time", "without time zone", metadata.DateTimePrecision));
        }

        if (raw is "timestamp" or "timestamp without time zone" or "timestamp(6)" or "datetime")
        {
            return (typeof(DateTime), FormatTemporal("timestamp", "without time zone", metadata.DateTimePrecision));
        }

        if (raw is "timestamptz" or "timestamp with time zone")
        {
            return (typeof(DateTimeOffset), FormatTemporal("timestamp", "with time zone", metadata.DateTimePrecision));
        }

        if (raw == "interval")
        {
            return (typeof(TimeSpan), "interval");
        }

        return (null, null);
    }

    private static string FormatTemporal(string type, string zone, int? precision)
        => precision is { } value
            ? $"{type}({value.ToString(CultureInfo.InvariantCulture)}) {zone}"
            : $"{type} {zone}";

    private static ReferentialAction? MapReferentialAction(string action)
        => action switch
        {
            "a" => ReferentialAction.NoAction,
            "r" => ReferentialAction.Restrict,
            "c" => ReferentialAction.Cascade,
            "n" => ReferentialAction.SetNull,
            "d" => ReferentialAction.SetDefault,
            _ => ReferentialAction.NoAction
        };

    private static string AddSchemaParameters(DbCommand command, IReadOnlyList<string> schemas)
    {
        var names = new List<string>(schemas.Count);
        for (var index = 0; index < schemas.Count; index++)
        {
            var name = "@schema" + index.ToString(CultureInfo.InvariantCulture);
            names.Add(name);
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.DbType = DbType.String;
            parameter.Value = schemas[index];
            command.Parameters.Add(parameter);
        }

        return string.Join(", ", names);
    }

    private static string? GetNullableString(DbDataReader reader, int ordinal)
        => reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

    private static int? GetNullableInt(DbDataReader reader, int ordinal)
        => reader.IsDBNull(ordinal) ? null : Convert.ToInt32(reader.GetValue(ordinal), CultureInfo.InvariantCulture);

    private sealed record ColumnMetadata(
        string? DataType,
        string? UdtName,
        int? MaxLength,
        int? Precision,
        int? Scale,
        int? DateTimePrecision,
        bool IsGenerated);
}
#pragma warning restore EF1001
