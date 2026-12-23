using System.Data;
using System.Globalization;
using System.Text;
using Kingbase.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore.ValueGeneration;

namespace Kingbase.EntityFrameworkCore.ValueGeneration;

internal sealed class KingbaseValueGeneratorSelector : RelationalValueGeneratorSelector
{
    private readonly IRelationalConnection _connection;
    private readonly ISqlGenerationHelper _sqlGenerationHelper;
    private readonly string? _schema;

    public KingbaseValueGeneratorSelector(
        ValueGeneratorSelectorDependencies dependencies,
        IRelationalConnection connection,
        ISqlGenerationHelper sqlGenerationHelper,
        string? schema)
        : base(dependencies)
    {
        _connection = connection;
        _sqlGenerationHelper = sqlGenerationHelper;
        _schema = schema;
    }

    public override bool TryCreate(IProperty property, ITypeBase typeBase, out ValueGenerator? valueGenerator)
    {
        if (property.FindAnnotation(KingbaseAnnotationNames.HiLoSequenceName)?.Value is not string sequenceName)
        {
            return base.TryCreate(property, typeBase, out valueGenerator);
        }

        if (_schema is null)
        {
            throw new InvalidOperationException(
                "Kingbase sequence HiLo generation requires EnableKingbaseSchemaManagement(schema) so sequence access is schema-scoped.");
        }

        var blockSize = property.FindAnnotation(KingbaseAnnotationNames.HiLoSequenceBlockSize)?.Value is int configured
            ? configured
            : 10;
        var clrType = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
        var quoted = new StringBuilder();
        _sqlGenerationHelper.DelimitIdentifier(quoted, sequenceName, _schema);
        var sql = "SELECT nextval('"
            + quoted.ToString().Replace("'", "''", StringComparison.Ordinal)
            + "')";
        var accessor = new KingbaseSequenceAccessor(_connection, sql);
        valueGenerator = clrType switch
        {
            Type type when type == typeof(sbyte) => new KingbaseHiLoValueGenerator<sbyte>(accessor, blockSize),
            Type type when type == typeof(byte) => new KingbaseHiLoValueGenerator<byte>(accessor, blockSize),
            Type type when type == typeof(short) => new KingbaseHiLoValueGenerator<short>(accessor, blockSize),
            Type type when type == typeof(ushort) => new KingbaseHiLoValueGenerator<ushort>(accessor, blockSize),
            Type type when type == typeof(int) => new KingbaseHiLoValueGenerator<int>(accessor, blockSize),
            Type type when type == typeof(uint) => new KingbaseHiLoValueGenerator<uint>(accessor, blockSize),
            Type type when type == typeof(long) => new KingbaseHiLoValueGenerator<long>(accessor, blockSize),
            _ => throw new NotSupportedException(
                $"Kingbase HiLo does not support CLR key type '{property.ClrType.Name}'.")
        };
        return true;
    }
}

internal sealed class KingbaseSequenceAccessor
{
    private readonly IRelationalConnection _connection;
    private readonly string _sql;

    public KingbaseSequenceAccessor(IRelationalConnection connection, string sql)
    {
        _connection = connection;
        _sql = sql;
    }

    public long ReadNextValue() => ReadNextValueAsync(CancellationToken.None).GetAwaiter().GetResult();

    public async Task<long> ReadNextValueAsync(CancellationToken cancellationToken = default)
    {
        var opened = false;
        if (_connection.DbConnection.State != ConnectionState.Open)
        {
            await _connection.OpenAsync(cancellationToken);
            opened = true;
        }

        try
        {
            await using var command = _connection.DbConnection.CreateCommand();
            command.CommandText = _sql;
            if (_connection.CurrentTransaction is { } transaction)
            {
                command.Transaction = transaction.GetDbTransaction();
            }

            var value = await command.ExecuteScalarAsync(cancellationToken);
            if (value is null || value is DBNull)
            {
                throw new InvalidOperationException("The HiLo sequence returned NULL.");
            }

            return Convert.ToInt64(value, CultureInfo.InvariantCulture);
        }
        finally
        {
            if (opened)
            {
                await _connection.CloseAsync();
            }
        }
    }
}

internal sealed class KingbaseHiLoValueGenerator<TValue> : HiLoValueGenerator<TValue>
{
    private readonly KingbaseSequenceAccessor _sequence;
    private readonly int _blockSize;

    public KingbaseHiLoValueGenerator(KingbaseSequenceAccessor sequence, int blockSize)
        : base(new HiLoValueGeneratorState(blockSize))
    {
        _sequence = sequence;
        _blockSize = blockSize;
    }

    public override bool GeneratesTemporaryValues => false;

    protected override long GetNewLowValue()
        => ToLowValue(_sequence.ReadNextValue(), _blockSize);

    protected override async Task<long> GetNewLowValueAsync(CancellationToken cancellationToken = default)
        => ToLowValue(await _sequence.ReadNextValueAsync(cancellationToken), _blockSize);

    private static long ToLowValue(long sequenceValue, int blockSize)
    {
        if (sequenceValue < 1)
        {
            throw new InvalidOperationException(
                $"HiLo sequence returned {sequenceValue}; sequence values must be at least 1.");
        }

        return checked(((sequenceValue - 1) * blockSize) + 1);
    }
}
