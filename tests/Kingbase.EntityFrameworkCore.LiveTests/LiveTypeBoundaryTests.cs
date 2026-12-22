using System.Data;
using System.Data.Common;
using System.Threading;
using KingbaseConnector;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Xunit;

namespace Kingbase.EntityFrameworkCore.LiveTests;

public sealed class LiveTypeBoundaryTests
{
    public static IEnumerable<object[]> Modes()
    {
        yield return [KingbaseCompatibilityMode.PostgreSql];
        yield return [KingbaseCompatibilityMode.Oracle];
        yield return [KingbaseCompatibilityMode.MySql];
        yield return [KingbaseCompatibilityMode.SqlServer];
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Decimal_string_binary_and_guid_boundaries_roundtrip_and_reject_invalid_values(
        KingbaseCompatibilityMode mode)
    {
        var (context, suffix) = Create(mode);
        await using var _ = context;
        await context.CreateAsync();
        try
        {
            var firstUid = Guid.NewGuid();
            var payload = new byte[] { 0, 1, 2, 127, 128, 255 };
            var first = new TypeEdgeRow
            {
                Tag = "first-" + suffix,
                Amount = 999.99m,
                FixedCode = "AB",
                BoundedText = "123456789012",
                Payload = payload,
                Uid = firstUid,
                ConvertedCode = new ConvertedCode("first"),
                ConvertedScore = new ConvertedScore(1)
            };
            var second = new TypeEdgeRow
            {
                Tag = "second-" + suffix,
                Amount = -999.99m,
                FixedCode = "XY",
                BoundedText = "abc",
                Payload = null,
                Uid = Guid.NewGuid(),
                ConvertedCode = new ConvertedCode("second"),
                ConvertedScore = new ConvertedScore(2)
            };
            var third = new TypeEdgeRow
            {
                Tag = "third-" + suffix,
                Amount = 0.01m,
                FixedCode = "Z9",
                BoundedText = "z",
                Payload = [255],
                Uid = Guid.NewGuid(),
                ConvertedCode = new ConvertedCode("third"),
                ConvertedScore = new ConvertedScore(3)
            };
            context.TypeEdgeRows.AddRange(first, second, third);
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var loadedFirst = await context.TypeEdgeRows.SingleAsync(row => row.Tag == "first-" + suffix);
            Assert.Equal(999.99m, loadedFirst.Amount);
            Assert.Equal(firstUid, loadedFirst.Uid);
            Assert.Equal(payload, loadedFirst.Payload);
            Assert.Equal("123456789012", loadedFirst.BoundedText);
            Assert.Equal(mode == KingbaseCompatibilityMode.MySql ? "AB" : "AB  ", loadedFirst.FixedCode);

            var loadedSecond = await context.TypeEdgeRows.SingleAsync(row => row.Tag == "second-" + suffix);
            Assert.Equal(-999.99m, loadedSecond.Amount);
            Assert.Null(loadedSecond.Payload);
            Assert.Equal(mode == KingbaseCompatibilityMode.MySql ? "XY" : "XY  ", loadedSecond.FixedCode);

            var loadedThird = await context.TypeEdgeRows.SingleAsync(row => row.Tag == "third-" + suffix);
            Assert.Equal(0.01m, loadedThird.Amount);
            Assert.Equal("z", loadedThird.BoundedText);
            Assert.Equal(new byte[] { 255 }, loadedThird.Payload);

            Assert.Equal(
                ["first-" + suffix],
                await context.TypeEdgeRows.Where(row => row.Amount == 999.99m).Select(row => row.Tag).ToListAsync());
            Assert.Equal(
                ["first-" + suffix],
                await context.TypeEdgeRows.Where(row => row.Uid == firstUid).Select(row => row.Tag).ToListAsync());
            Assert.Equal(
                ["first-" + suffix],
                await context.TypeEdgeRows.Where(row => row.Payload == payload).Select(row => row.Tag).ToListAsync());

            loadedFirst.Amount = -0.99m;
            loadedFirst.FixedCode = "CD";
            var updatedUid = Guid.NewGuid();
            loadedFirst.Uid = updatedUid;
            loadedFirst.Payload = [255, 0, 128];
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();
            var updated = await context.TypeEdgeRows.SingleAsync(row => row.Tag == "first-" + suffix);
            Assert.Equal(-0.99m, updated.Amount);
            Assert.Equal(mode == KingbaseCompatibilityMode.MySql ? "CD" : "CD  ", updated.FixedCode);
            Assert.Equal(new byte[] { 255, 0, 128 }, updated.Payload);

            foreach (var (label, entity) in new[]
            {
                ("decimal-overflow", NewEdgeRow("des-ovf-" + suffix, Guid.NewGuid(), 1000.00m, "AB", "x", null)),
                ("decimal-scale", NewEdgeRow("des-scale-" + suffix, Guid.NewGuid(), 1.239m, "AB", "x", null)),
                ("decimal-negative-overflow", NewEdgeRow("des-novf-" + suffix, Guid.NewGuid(), -1000.00m, "AB", "x", null))
            })
            {
                context.ChangeTracker.Clear();
                context.TypeEdgeRows.Add(entity);
                var exception = await Assert.ThrowsAnyAsync<Exception>(() => context.SaveChangesAsync());
                AssertExceptionChainContains<ArgumentOutOfRangeException>(exception);
                context.ChangeTracker.Clear();
                Assert.False(await context.TypeEdgeRows.AnyAsync(row => row.Tag == entity.Tag), label);
            }

            foreach (var entity in new[]
            {
                NewEdgeRow("text-char-" + suffix, Guid.NewGuid(), 1m, "ABCDE", "x", null),
                NewEdgeRow("text-varchar-" + suffix, Guid.NewGuid(), 1m, "AB", "1234567890123", null)
            })
            {
                context.ChangeTracker.Clear();
                context.TypeEdgeRows.Add(entity);
                var exception = await Assert.ThrowsAnyAsync<Exception>(() => context.SaveChangesAsync());
                AssertExceptionChainContains<ArgumentOutOfRangeException>(exception);
                context.ChangeTracker.Clear();
                Assert.False(await context.TypeEdgeRows.AnyAsync(row => row.Tag == entity.Tag));
            }

            context.ChangeTracker.Clear();
            context.TypeEdgeRows.Add(NewEdgeRow("duplicate-guid-" + suffix, updatedUid, 1m, "AB", "x", null));
            var duplicate = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
            Assert.IsAssignableFrom<KingbaseException>(duplicate.InnerException);
            context.ChangeTracker.Clear();
            Assert.Equal(1, await context.TypeEdgeRows.CountAsync(row => row.Uid == updatedUid));

            context.TypeEdgeRows.Remove(await context.TypeEdgeRows.SingleAsync(row => row.Tag == "first-" + suffix));
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();
            Assert.Null(await context.TypeEdgeRows.SingleOrDefaultAsync(row => row.Tag == "first-" + suffix));
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Temporal_precisions_dates_and_offsets_roundtrip_and_reject_excess_fraction(
        KingbaseCompatibilityMode mode)
    {
        var (context, suffix) = Create(mode);
        await using var _ = context;
        await context.CreateAsync();
        try
        {
            var date = new DateTime(2024, 2, 29, 23, 59, 58, DateTimeKind.Unspecified);
            var offset = new DateTimeOffset(2024, 2, 29, 23, 59, 58, TimeSpan.FromHours(8));
            var duration = new TimeSpan(1, 2, 3, 4);
            var row = new TemporalEdgeRow
            {
                Tag = "temporal-" + suffix,
                DateMin = DateOnly.MinValue,
                DateMax = DateOnly.MaxValue,
                TimestampMin = new DateTime(1, 1, 1, 0, 0, 0, DateTimeKind.Unspecified),
                TimestampMax = new DateTime(9999, 12, 31, 23, 59, 59, DateTimeKind.Unspecified).AddTicks(9_999_990),
                Timestamp0 = date,
                Timestamp6 = date.AddTicks(1_234_560),
                Timestamp1 = date.AddTicks(9_000_000),
                Timestamp2 = date.AddTicks(7_800_000),
                Timestamp4 = date.AddTicks(1_234_000),
                Timestamp5 = date.AddTicks(1_234_500),
                Time0 = new TimeOnly(12, 34, 56),
                Time6 = new TimeOnly(12, 34, 56).Add(TimeSpan.FromTicks(1_234_560)),
                Time1 = new TimeOnly(12, 34, 56).Add(TimeSpan.FromTicks(9_000_000)),
                Time2 = new TimeOnly(12, 34, 56).Add(TimeSpan.FromTicks(7_800_000)),
                Time4 = new TimeOnly(12, 34, 56).Add(TimeSpan.FromTicks(1_234_000)),
                Time5 = new TimeOnly(12, 34, 56).Add(TimeSpan.FromTicks(1_234_500)),
                Offset0 = offset,
                Offset6 = offset.AddTicks(1_234_560),
                Offset1 = offset.AddTicks(9_000_000),
                Offset2 = offset.AddTicks(7_800_000),
                Offset4 = offset.AddTicks(1_234_000),
                Offset5 = offset.AddTicks(1_234_500),
                Duration0 = duration,
                Duration6 = duration.Add(TimeSpan.FromTicks(1_234_560)),
                Duration1 = duration.Add(TimeSpan.FromTicks(9_000_000)),
                Duration2 = duration.Add(TimeSpan.FromTicks(7_800_000)),
                Duration4 = duration.Add(TimeSpan.FromTicks(1_234_000)),
                Duration5 = duration.Add(TimeSpan.FromTicks(1_234_500)),
                NegativeDuration = duration.Add(TimeSpan.FromTicks(1_234_500)).Negate()
            };
            context.TemporalRows.Add(row);
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var loaded = await context.TemporalRows.SingleAsync(item => item.Id == row.Id);
            Assert.Equal(DateOnly.MinValue, loaded.DateMin);
            Assert.Equal(DateOnly.MaxValue, loaded.DateMax);
            Assert.Equal(new DateTime(1, 1, 1, 0, 0, 0, DateTimeKind.Unspecified), loaded.TimestampMin);
            Assert.Equal(9999, loaded.TimestampMax.Year);
            Assert.Equal(new DateTime(9999, 12, 31, 23, 59, 59, DateTimeKind.Unspecified).AddTicks(9_999_990), loaded.TimestampMax);
            Assert.Equal(row.Timestamp0, loaded.Timestamp0);
            Assert.Equal(row.Timestamp6, loaded.Timestamp6);
            Assert.Equal(row.Timestamp1, loaded.Timestamp1);
            Assert.Equal(row.Timestamp2, loaded.Timestamp2);
            Assert.Equal(row.Timestamp4, loaded.Timestamp4);
            Assert.Equal(row.Timestamp5, loaded.Timestamp5);
            Assert.Equal(row.Time0, loaded.Time0);
            Assert.Equal(row.Time6, loaded.Time6);
            Assert.Equal(row.Time1, loaded.Time1);
            Assert.Equal(row.Time2, loaded.Time2);
            Assert.Equal(row.Time4, loaded.Time4);
            Assert.Equal(row.Time5, loaded.Time5);
            Assert.Equal(row.Offset0.ToUniversalTime(), loaded.Offset0);
            Assert.Equal(row.Offset6.ToUniversalTime(), loaded.Offset6);
            Assert.Equal(row.Offset1.ToUniversalTime(), loaded.Offset1);
            Assert.Equal(row.Offset2.ToUniversalTime(), loaded.Offset2);
            Assert.Equal(row.Offset4.ToUniversalTime(), loaded.Offset4);
            Assert.Equal(row.Offset5.ToUniversalTime(), loaded.Offset5);
            Assert.Equal(TimeSpan.Zero, loaded.Offset1.Offset);
            Assert.Equal(TimeSpan.Zero, loaded.Offset5.Offset);
            Assert.Equal(row.Duration0, loaded.Duration0);
            Assert.Equal(row.Duration6, loaded.Duration6);
            Assert.Equal(row.Duration1, loaded.Duration1);
            Assert.Equal(row.Duration2, loaded.Duration2);
            Assert.Equal(row.Duration4, loaded.Duration4);
            Assert.Equal(row.Duration5, loaded.Duration5);
            Assert.Equal(row.NegativeDuration, loaded.NegativeDuration);
            Assert.True(loaded.NegativeDuration < TimeSpan.Zero);

            Assert.Equal(
                [row.Id],
                await context.TemporalRows.Where(item => item.Timestamp2 >= row.Timestamp2 && item.DateMax == DateOnly.MaxValue)
                    .Select(item => item.Id).ToListAsync());
            Assert.Equal(
                [row.Id],
                await context.TemporalRows.Where(item => item.Offset4 == row.Offset4 && item.Duration5 == row.Duration5)
                    .Select(item => item.Id).ToListAsync());

            var invalidFraction = NewTemporalRow("bad-fraction-" + suffix, date, offset, duration);
            invalidFraction.Timestamp2 = date.AddTicks(1_230_000);
            context.TemporalRows.Add(invalidFraction);
            var fractionException = await Assert.ThrowsAnyAsync<Exception>(() => context.SaveChangesAsync());
            AssertExceptionChainContains<ArgumentOutOfRangeException>(fractionException);
            context.ChangeTracker.Clear();
            Assert.False(await context.TemporalRows.AnyAsync(item => item.Tag == invalidFraction.Tag));

            var invalidOffset = NewTemporalRow("bad-offset-fraction-" + suffix, date, offset, duration);
            invalidOffset.Offset4 = offset.AddTicks(1_234_500);
            context.TemporalRows.Add(invalidOffset);
            var offsetException = await Assert.ThrowsAnyAsync<Exception>(() => context.SaveChangesAsync());
            AssertExceptionChainContains<ArgumentOutOfRangeException>(offsetException);
            context.ChangeTracker.Clear();
            Assert.False(await context.TemporalRows.AnyAsync(item => item.Tag == invalidOffset.Tag));

            var invalidPrecisionSix = NewTemporalRow("bad-precision-six-" + suffix, date, offset, duration);
            invalidPrecisionSix.Timestamp6 = date.AddTicks(1_234_561);
            context.TemporalRows.Add(invalidPrecisionSix);
            var precisionSixException = await Assert.ThrowsAnyAsync<Exception>(() => context.SaveChangesAsync());
            AssertExceptionChainContains<ArgumentOutOfRangeException>(precisionSixException);
            context.ChangeTracker.Clear();
            Assert.False(await context.TemporalRows.AnyAsync(item => item.Tag == invalidPrecisionSix.Tag));

            loaded = await context.TemporalRows.SingleAsync(item => item.Id == row.Id);
            loaded.Timestamp4 = date.AddTicks(2_000_000);
            loaded.Offset2 = offset.AddTicks(5_600_000);
            loaded.Duration1 = TimeSpan.FromMinutes(5).Add(TimeSpan.FromTicks(3_000_000));
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();
            var updated = await context.TemporalRows.SingleAsync(item => item.Id == row.Id);
            Assert.Equal(date.AddTicks(2_000_000), updated.Timestamp4);
            Assert.Equal(offset.AddTicks(5_600_000).ToUniversalTime(), updated.Offset2);
            Assert.Equal(TimeSpan.FromMinutes(5).Add(TimeSpan.FromTicks(3_000_000)), updated.Duration1);
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Custom_value_converters_and_typed_null_parameters_bind_live(KingbaseCompatibilityMode mode)
    {
        var (context, suffix) = Create(mode);
        await using var _ = context;
        await context.CreateAsync();
        try
        {
            var code = new ConvertedCode("alpha");
            var converted = new TypeEdgeRow
            {
                Tag = "converted-" + suffix,
                Amount = 12.34m,
                FixedCode = "CF",
                BoundedText = "converted",
                Uid = Guid.NewGuid(),
                ConvertedCode = code,
                ConvertedScore = new ConvertedScore(7),
                OptionalCode = new ConvertedCode("optional"),
                Note = "note",
                NullableBool = true,
                NullableInteger = 17,
                NullableShort = -3,
                NullableDecimal = 12.34m,
                NullableGuid = Guid.NewGuid(),
                NullablePayload = [1, 2, 3],
                NullableDate = new DateOnly(2024, 2, 29),
                NullableTime = new TimeOnly(12, 34, 56, 120),
                NullableTimestamp = new DateTime(2024, 2, 29, 12, 34, 56, DateTimeKind.Unspecified).AddTicks(1_234_000),
                NullableOffset = new DateTimeOffset(2024, 2, 29, 12, 34, 56, TimeSpan.FromHours(8)),
                NullableDuration = TimeSpan.FromMinutes(-5).Add(TimeSpan.FromTicks(1_234_000)),
                NullableText = "nullable"
            };
            var second = new TypeEdgeRow
            {
                Tag = "second-converted-" + suffix,
                Amount = 1m,
                FixedCode = "SC",
                BoundedText = "second",
                Uid = Guid.NewGuid(),
                ConvertedCode = new ConvertedCode("beta"),
                ConvertedScore = new ConvertedScore(8)
            };
            context.TypeEdgeRows.AddRange(converted, second);
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var loaded = await context.TypeEdgeRows.SingleAsync(row => row.Tag == "converted-" + suffix);
            Assert.Equal(new ConvertedCode("ALPHA"), loaded.ConvertedCode);
            Assert.Equal(new ConvertedScore(7), loaded.ConvertedScore);
            Assert.Equal(new ConvertedCode("optional"), loaded.OptionalCode);
            Assert.Equal("note", loaded.Note);
            Assert.Equal(true, loaded.NullableBool);
            Assert.Equal(17, loaded.NullableInteger);
            Assert.Equal((short?)-3, loaded.NullableShort);
            Assert.Equal(12.34m, loaded.NullableDecimal);
            Assert.Equal(converted.NullableGuid, loaded.NullableGuid);
            Assert.Equal(new byte[] { 1, 2, 3 }, loaded.NullablePayload);
            Assert.Equal(new DateOnly(2024, 2, 29), loaded.NullableDate);
            Assert.True(
                new TimeOnly(12, 34, 56, 120) == loaded.NullableTime,
                $"expectedTicks={new TimeOnly(12, 34, 56, 120).Ticks}; actualTicks={loaded.NullableTime?.Ticks}");
            Assert.Equal(converted.NullableTimestamp, loaded.NullableTimestamp);
            Assert.Equal(converted.NullableOffset!.Value.ToUniversalTime(), loaded.NullableOffset);
            Assert.Equal(converted.NullableDuration, loaded.NullableDuration);
            Assert.Equal("nullable", loaded.NullableText);
            Assert.Null((await context.TypeEdgeRows.SingleAsync(row => row.Tag == "second-converted-" + suffix)).OptionalCode);

            Assert.Equal(
                ["converted-" + suffix],
                await context.TypeEdgeRows.Where(row => row.ConvertedCode == code).Select(row => row.Tag).ToListAsync());
            Assert.Equal(
                ["converted-" + suffix],
                await context.TypeEdgeRows.Where(row => row.ConvertedScore == new ConvertedScore(7)).Select(row => row.Tag).ToListAsync());
            Assert.Equal(
                ["converted-" + suffix],
                await context.TypeEdgeRows.Where(row => row.OptionalCode == new ConvertedCode("optional")).Select(row => row.Tag).ToListAsync());

            var rawStoredCode = await ReadStoredStringAsync(context, context.TypeEdgeTable, "ConvertedCode", loaded.Id);
            Assert.Equal("k:ALPHA", rawStoredCode);
            var rawStoredScore = await ReadStoredIntAsync(context, context.TypeEdgeTable, "ConvertedScore", loaded.Id);
            Assert.Equal(107, rawStoredScore);

            loaded.ConvertedCode = new ConvertedCode("gamma");
            loaded.ConvertedScore = new ConvertedScore(9);
            loaded.OptionalCode = null;
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();
            var updatedConverted = await context.TypeEdgeRows.SingleAsync(row => row.Id == loaded.Id);
            Assert.Equal(new ConvertedCode("GAMMA"), updatedConverted.ConvertedCode);
            Assert.Equal(new ConvertedScore(9), updatedConverted.ConvertedScore);
            Assert.Null(updatedConverted.OptionalCode);
            Assert.Equal(
                [loaded.Id],
                await context.TypeEdgeRows.Where(row => row.ConvertedCode == new ConvertedCode("gamma"))
                    .Select(row => row.Id).ToListAsync());

            context.ChangeTracker.Clear();
            var interceptor = context.Interceptor;
            interceptor.Reset();
            string? nullText = null;
            bool? nullBool = null;
            int? nullInt = null;
            short? nullShort = null;
            decimal? nullDecimal = null;
            Guid? nullGuid = null;
            byte[]? nullBytes = null;
            DateOnly? nullDate = null;
            TimeOnly? nullTime = null;
            DateTime? nullTimestamp = null;
            DateTimeOffset? nullOffset = null;
            TimeSpan? nullDuration = null;
            var affected = await context.TypeEdgeRows
                .Where(row => row.Id == loaded.Id)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(row => row.NullableText, nullText)
                    .SetProperty(row => row.NullableBool, nullBool)
                    .SetProperty(row => row.NullableInteger, nullInt)
                    .SetProperty(row => row.NullableShort, nullShort)
                    .SetProperty(row => row.NullableDecimal, nullDecimal)
                    .SetProperty(row => row.NullableGuid, nullGuid)
                    .SetProperty(row => row.NullablePayload, nullBytes)
                    .SetProperty(row => row.NullableDate, nullDate)
                    .SetProperty(row => row.NullableTime, nullTime)
                    .SetProperty(row => row.NullableTimestamp, nullTimestamp)
                    .SetProperty(row => row.NullableOffset, nullOffset)
                    .SetProperty(row => row.NullableDuration, nullDuration));
            Assert.Equal(1, affected);
            Assert.Single(interceptor.Commands);

            context.ChangeTracker.Clear();
            var nulled = await context.TypeEdgeRows.AsNoTracking().SingleAsync(row => row.Id == loaded.Id);
            Assert.Null(nulled.NullableText);
            Assert.Null(nulled.NullableBool);
            Assert.Null(nulled.NullableInteger);
            Assert.Null(nulled.NullableShort);
            Assert.Null(nulled.NullableDecimal);
            Assert.Null(nulled.NullableGuid);
            Assert.Null(nulled.NullablePayload);
            Assert.Null(nulled.NullableDate);
            Assert.Null(nulled.NullableTime);
            Assert.Null(nulled.NullableTimestamp);
            Assert.Null(nulled.NullableOffset);
            Assert.Null(nulled.NullableDuration);
            Assert.Equal("converted-" + suffix, nulled.Tag);

            Assert.Equal(
                [loaded.Id],
                await context.TypeEdgeRows.Where(row => row.Tag == "converted-" + suffix
                        && row.NullableText == null
                        && row.NullableBool == null
                        && row.NullableInteger == null
                        && row.NullableShort == null
                        && row.NullableDecimal == null
                        && row.NullableGuid == null
                        && row.NullablePayload == null
                        && row.NullableDate == null
                        && row.NullableTime == null
                        && row.NullableTimestamp == null
                        && row.NullableOffset == null
                        && row.NullableDuration == null)
                    .Select(row => row.Id).ToListAsync());

            context.ChangeTracker.Clear();
            interceptor.Reset();
            var nullInsert = new TypeEdgeRow
            {
                Tag = "typed-null-" + suffix,
                Amount = 1m,
                FixedCode = "NL",
                BoundedText = "nulls",
                Uid = Guid.NewGuid(),
                ConvertedCode = new ConvertedCode("nulls"),
                ConvertedScore = new ConvertedScore(0)
            };
            context.TypeEdgeRows.Add(nullInsert);
            await context.SaveChangesAsync();
            var insert = Assert.Single(interceptor.Commands);
            var nullParameters = insert.Parameters.Where(parameter => parameter.Value is DBNull).ToArray();
            Assert.Equal(15, nullParameters.Length);
            foreach (var parameter in nullParameters)
            {
                Assert.True(parameter.IsKingbaseParameter);
                Assert.NotEqual((KingbaseDbType)0, parameter.KingbaseDbType);
            }
            context.ChangeTracker.Clear();
            var insertedNulls = await context.TypeEdgeRows.AsNoTracking().SingleAsync(row => row.Id == nullInsert.Id);
            Assert.Null(insertedNulls.NullableText);
            Assert.Null(insertedNulls.NullableBool);
            Assert.Null(insertedNulls.NullableInteger);
            Assert.Null(insertedNulls.NullableShort);
            Assert.Null(insertedNulls.NullableDecimal);
            Assert.Null(insertedNulls.NullableGuid);
            Assert.Null(insertedNulls.NullablePayload);
            Assert.Null(insertedNulls.NullableDate);
            Assert.Null(insertedNulls.NullableTime);
            Assert.Null(insertedNulls.NullableTimestamp);
            Assert.Null(insertedNulls.NullableOffset);
            Assert.Null(insertedNulls.NullableDuration);
            Assert.Null(insertedNulls.Note);
            Assert.Null(insertedNulls.OptionalCode);
            Assert.Null(insertedNulls.Payload);
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    private static (TypeBoundaryContext Context, string Suffix) Create(KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var interceptor = new RecordingCommandInterceptor();
        var options = new DbContextOptionsBuilder<TypeBoundaryContext>()
            .UseKingbase(settings.ConnectionString, mode)
            .EnableKingbaseSchemaManagement(settings.Schema)
            .ReplaceService<IModelCacheKeyFactory, TypeBoundaryModelCacheKeyFactory>()
            .AddInterceptors(interceptor)
            .IgnoreManyServiceProvidersWarning()
            .Options;
        return (new TypeBoundaryContext(options, settings.Schema, mode, suffix, interceptor), suffix);
    }

    private static TypeEdgeRow NewEdgeRow(
        string tag,
        Guid uid,
        decimal amount,
        string fixedCode,
        string boundedText,
        byte[]? payload)
        => new()
        {
            Tag = tag,
            Uid = uid,
            Amount = amount,
            FixedCode = fixedCode,
            BoundedText = boundedText,
            Payload = payload,
            ConvertedCode = new ConvertedCode("alpha"),
            ConvertedScore = new ConvertedScore(1)
        };

    private static TemporalEdgeRow NewTemporalRow(
        string tag,
        DateTime date,
        DateTimeOffset offset,
        TimeSpan duration)
        => new()
        {
            Tag = tag,
            DateMin = DateOnly.MinValue,
            DateMax = DateOnly.MaxValue,
            TimestampMin = new DateTime(1, 1, 1, 0, 0, 0, DateTimeKind.Unspecified),
            TimestampMax = new DateTime(9999, 12, 31, 23, 59, 59, DateTimeKind.Unspecified).AddTicks(9_999_990),
            Timestamp0 = date,
            Timestamp6 = date.AddTicks(1_234_560),
            Timestamp1 = date.AddTicks(9_000_000),
            Timestamp2 = date.AddTicks(7_800_000),
            Timestamp4 = date.AddTicks(1_234_000),
            Timestamp5 = date.AddTicks(1_234_500),
            Time0 = new TimeOnly(12, 34, 56),
            Time6 = new TimeOnly(12, 34, 56).Add(TimeSpan.FromTicks(1_234_560)),
            Time1 = new TimeOnly(12, 34, 56).Add(TimeSpan.FromTicks(9_000_000)),
            Time2 = new TimeOnly(12, 34, 56).Add(TimeSpan.FromTicks(7_800_000)),
            Time4 = new TimeOnly(12, 34, 56).Add(TimeSpan.FromTicks(1_234_000)),
            Time5 = new TimeOnly(12, 34, 56).Add(TimeSpan.FromTicks(1_234_500)),
            Offset0 = offset,
            Offset6 = offset.AddTicks(1_234_560),
            Offset1 = offset.AddTicks(9_000_000),
            Offset2 = offset.AddTicks(7_800_000),
            Offset4 = offset.AddTicks(1_234_000),
            Offset5 = offset.AddTicks(1_234_500),
            Duration0 = duration,
            Duration6 = duration.Add(TimeSpan.FromTicks(1_234_560)),
            Duration1 = duration.Add(TimeSpan.FromTicks(9_000_000)),
            Duration2 = duration.Add(TimeSpan.FromTicks(7_800_000)),
            Duration4 = duration.Add(TimeSpan.FromTicks(1_234_000)),
            Duration5 = duration.Add(TimeSpan.FromTicks(1_234_500)),
            NegativeDuration = duration.Add(TimeSpan.FromTicks(1_234_500)).Negate()
        };

    private static async Task<string?> ReadStoredStringAsync(
        TypeBoundaryContext context,
        string table,
        string column,
        int id)
    {
#pragma warning disable EF1003 // Test-generated table/column names are provider-quoted; no user input.
        return await context.Database
            .SqlQueryRaw<string>(
                "SELECT " + context.Quote(column) + " AS " + context.Quote("Value")
                + " FROM " + context.QuoteTable(table) + " WHERE " + context.Quote("Id") + " = " + id)
            .SingleAsync();
#pragma warning restore EF1003
    }

    private static async Task<int> ReadStoredIntAsync(
        TypeBoundaryContext context,
        string table,
        string column,
        int id)
    {
#pragma warning disable EF1003 // Test-generated table/column names are provider-quoted; no user input.
        return await context.Database
            .SqlQueryRaw<int>(
                "SELECT " + context.Quote(column) + " AS " + context.Quote("Value")
                + " FROM " + context.QuoteTable(table) + " WHERE " + context.Quote("Id") + " = " + id)
            .SingleAsync();
#pragma warning restore EF1003
    }

    private static void AssertExceptionChainContains<TExpected>(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is TExpected)
            {
                return;
            }
        }

        Assert.Fail($"Expected an exception chain containing {typeof(TExpected).Name}, got: {exception}");
    }
}

public sealed class TypeEdgeRow
{
    public int Id { get; set; }
    public string Tag { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string FixedCode { get; set; } = string.Empty;
    public string BoundedText { get; set; } = string.Empty;
    public byte[]? Payload { get; set; }
    public Guid Uid { get; set; }
    public ConvertedCode ConvertedCode { get; set; }
    public ConvertedScore ConvertedScore { get; set; }
    public ConvertedCode? OptionalCode { get; set; }
    public string? Note { get; set; }
    public string? NullableText { get; set; }
    public bool? NullableBool { get; set; }
    public int? NullableInteger { get; set; }
    public short? NullableShort { get; set; }
    public decimal? NullableDecimal { get; set; }
    public Guid? NullableGuid { get; set; }
    public byte[]? NullablePayload { get; set; }
    public DateOnly? NullableDate { get; set; }
    public TimeOnly? NullableTime { get; set; }
    public DateTime? NullableTimestamp { get; set; }
    public DateTimeOffset? NullableOffset { get; set; }
    public TimeSpan? NullableDuration { get; set; }
}

public readonly record struct ConvertedCode(string Value);

public readonly record struct ConvertedScore(int Points);

public sealed class TemporalEdgeRow
{
    public int Id { get; set; }
    public string Tag { get; set; } = string.Empty;
    public DateOnly DateMin { get; set; }
    public DateOnly DateMax { get; set; }
    public DateTime TimestampMin { get; set; }
    public DateTime TimestampMax { get; set; }
    public DateTime Timestamp0 { get; set; }
    public DateTime Timestamp6 { get; set; }
    public DateTime Timestamp1 { get; set; }
    public DateTime Timestamp2 { get; set; }
    public DateTime Timestamp4 { get; set; }
    public DateTime Timestamp5 { get; set; }
    public TimeOnly Time0 { get; set; }
    public TimeOnly Time6 { get; set; }
    public TimeOnly Time1 { get; set; }
    public TimeOnly Time2 { get; set; }
    public TimeOnly Time4 { get; set; }
    public TimeOnly Time5 { get; set; }
    public DateTimeOffset Offset0 { get; set; }
    public DateTimeOffset Offset6 { get; set; }
    public DateTimeOffset Offset1 { get; set; }
    public DateTimeOffset Offset2 { get; set; }
    public DateTimeOffset Offset4 { get; set; }
    public DateTimeOffset Offset5 { get; set; }
    public TimeSpan Duration0 { get; set; }
    public TimeSpan Duration6 { get; set; }
    public TimeSpan Duration1 { get; set; }
    public TimeSpan Duration2 { get; set; }
    public TimeSpan Duration4 { get; set; }
    public TimeSpan Duration5 { get; set; }
    public TimeSpan NegativeDuration { get; set; }
}

public sealed class RecordingCommandInterceptor : DbCommandInterceptor
{
    public List<RecordedCommand> Commands { get; } = [];

    public void Reset() => Commands.Clear();

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Record(command);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<int> NonQueryExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result)
    {
        Record(command);
        return result;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        Record(command);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result)
    {
        Record(command);
        return result;
    }

    private void Record(DbCommand command)
    {
        var parameters = command.Parameters
            .Cast<DbParameter>()
            .Select(parameter =>
            {
                var typed = parameter as KingbaseParameter;
                return new RecordedParameter(
                    parameter.ParameterName,
                    parameter.Value,
                    parameter.DbType,
                    typed is not null,
                    typed?.KingbaseDbType ?? (KingbaseDbType)0);
            })
            .ToArray();
        Commands.Add(new RecordedCommand(command.CommandText, parameters));
    }
}

public sealed record RecordedCommand(string CommandText, IReadOnlyList<RecordedParameter> Parameters);

public sealed record RecordedParameter(
    string Name,
    object? Value,
    DbType DbType,
    bool IsKingbaseParameter,
    KingbaseDbType KingbaseDbType);

public sealed class TypeBoundaryContext : DbContext
{
    private readonly string _suffix;

    public TypeBoundaryContext(
        DbContextOptions<TypeBoundaryContext> options,
        string schema,
        KingbaseCompatibilityMode mode,
        string suffix,
        RecordingCommandInterceptor interceptor)
        : base(options)
    {
        Schema = schema;
        Mode = mode;
        _suffix = suffix;
        Interceptor = interceptor;
        TypeEdgeTable = "TE" + suffix;
        TemporalTable = "TP" + suffix;
    }

    public DbSet<TypeEdgeRow> TypeEdgeRows => Set<TypeEdgeRow>();
    public DbSet<TemporalEdgeRow> TemporalRows => Set<TemporalEdgeRow>();
    public string Schema { get; }
    public KingbaseCompatibilityMode Mode { get; }
    public string TypeEdgeTable { get; }
    public string TemporalTable { get; }
    public RecordingCommandInterceptor Interceptor { get; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TypeEdgeRow>(entity =>
        {
            entity.ToTable(TypeEdgeTable);
            entity.HasKey(row => row.Id);
            entity.Property(row => row.Id).ValueGeneratedOnAdd();
            entity.Property(row => row.Tag).HasMaxLength(40).IsRequired();
            entity.Property(row => row.Amount).HasPrecision(5, 2);
            entity.Property(row => row.FixedCode).HasMaxLength(4).IsFixedLength().IsRequired();
            entity.Property(row => row.BoundedText).HasMaxLength(12).IsRequired();
            entity.Property(row => row.Uid).IsRequired();
            entity.HasIndex(row => row.Uid).IsUnique().HasDatabaseName("UXU" + _suffix);
            entity.Property(row => row.ConvertedCode).HasConversion(
                    new ValueConverter<ConvertedCode, string>(
                        value => "k:" + value.Value.ToUpperInvariant(),
                        value => new ConvertedCode(value.Substring(2))))
                .HasMaxLength(20)
                .IsRequired();
            entity.Property(row => row.ConvertedScore).HasConversion(
                    new ValueConverter<ConvertedScore, int>(
                        value => value.Points + 100,
                        value => new ConvertedScore(value - 100)))
                .IsRequired();
            entity.Property(row => row.OptionalCode).HasConversion(
                new ValueConverter<ConvertedCode, string>(
                    value => "o:" + value.Value,
                    value => new ConvertedCode(value.Substring(2))))
                .HasMaxLength(20);
            entity.Property(row => row.NullableText).HasMaxLength(40);
            entity.Property(row => row.NullableDecimal).HasPrecision(5, 2);
            entity.Property(row => row.NullableTime);
            entity.Property(row => row.NullableTimestamp);
            entity.Property(row => row.NullableOffset);
            entity.Property(row => row.NullableDuration);
        });
        modelBuilder.Entity<TemporalEdgeRow>(entity =>
        {
            entity.ToTable(TemporalTable);
            entity.HasKey(row => row.Id);
            entity.Property(row => row.Id).ValueGeneratedOnAdd();
            entity.Property(row => row.Tag).HasMaxLength(40).IsRequired();
            entity.Property(row => row.TimestampMin).HasPrecision(6);
            entity.Property(row => row.TimestampMax).HasPrecision(6);
            entity.Property(row => row.Timestamp0).HasPrecision(0);
            entity.Property(row => row.Timestamp6).HasPrecision(6);
            entity.Property(row => row.Timestamp1).HasPrecision(1);
            entity.Property(row => row.Timestamp2).HasPrecision(2);
            entity.Property(row => row.Timestamp4).HasPrecision(4);
            entity.Property(row => row.Timestamp5).HasPrecision(5);
            entity.Property(row => row.Time0).HasPrecision(0);
            entity.Property(row => row.Time6).HasPrecision(6);
            entity.Property(row => row.Time1).HasPrecision(1);
            entity.Property(row => row.Time2).HasPrecision(2);
            entity.Property(row => row.Time4).HasPrecision(4);
            entity.Property(row => row.Time5).HasPrecision(5);
            entity.Property(row => row.Offset0).HasPrecision(0);
            entity.Property(row => row.Offset6).HasPrecision(6);
            entity.Property(row => row.Offset1).HasPrecision(1);
            entity.Property(row => row.Offset2).HasPrecision(2);
            entity.Property(row => row.Offset4).HasPrecision(4);
            entity.Property(row => row.Offset5).HasPrecision(5);
            entity.Property(row => row.Duration0).HasPrecision(0);
            entity.Property(row => row.Duration6).HasPrecision(6);
            entity.Property(row => row.Duration1).HasPrecision(1);
            entity.Property(row => row.Duration2).HasPrecision(2);
            entity.Property(row => row.Duration4).HasPrecision(4);
            entity.Property(row => row.Duration5).HasPrecision(5);
            entity.Property(row => row.NegativeDuration).HasPrecision(5);
        });
    }

    public string Quote(string identifier)
        => Mode switch
        {
            KingbaseCompatibilityMode.PostgreSql or KingbaseCompatibilityMode.Oracle =>
                $"\"{identifier.Replace("\"", "\"\"", StringComparison.Ordinal)}\"",
            KingbaseCompatibilityMode.MySql =>
                $"`{identifier.Replace("`", "``", StringComparison.Ordinal)}`",
            KingbaseCompatibilityMode.SqlServer =>
                $"[{identifier.Replace("]", "]]", StringComparison.Ordinal)}]",
            _ => throw new ArgumentOutOfRangeException(nameof(identifier))
        };

    public string QuoteTable(string table)
        => Quote(Schema) + "." + Quote(table);

    public async Task CreateAsync()
    {
        if (!await Database.EnsureCreatedAsync())
        {
            throw new InvalidOperationException("EnsureCreated did not create the unique live-test tables.");
        }
    }

    public async Task CleanupAsync()
    {
        foreach (var table in new[] { TemporalTable, TypeEdgeTable })
        {
            try
            {
#pragma warning disable EF1003 // Identifiers are test-generated and provider-quoted.
                await Database.ExecuteSqlRawAsync("DROP TABLE " + QuoteTable(table));
#pragma warning restore EF1003
            }
            catch
            {
                // Best-effort cleanup of this test's unique tables after a failed assertion.
            }
        }
    }
}

public sealed class TypeBoundaryModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime)
        => context is TypeBoundaryContext typed
            ? (context.GetType(), typed.TypeEdgeTable, typed.TemporalTable, designTime)
            : (context.GetType(), designTime);
}
