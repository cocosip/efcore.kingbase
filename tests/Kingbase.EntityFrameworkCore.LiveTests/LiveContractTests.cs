using System.Data;
using System.Data.Common;
using System.Threading;
using KingbaseConnector;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Kingbase.EntityFrameworkCore.LiveTests;

public sealed class LiveContractTests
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
    public async Task Connection_lifecycle_ownership_and_mode_mismatch_fail_without_leaking_credentials(
        KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var password = new KingbaseConnectionStringBuilder(settings.ConnectionString).Password;

        DbConnection? ownedConnection;
        var (ownedContext, _) = LiveTestSupport.CreateContext(mode);
        await using (ownedContext)
        {
            await ownedContext.Database.OpenConnectionAsync();
            ownedConnection = ownedContext.Database.GetDbConnection();
            Assert.Equal(ConnectionState.Open, ownedConnection.State);

            await ownedContext.Database.CloseConnectionAsync();
            Assert.Equal(ConnectionState.Closed, ownedConnection.State);

            ownedContext.Database.OpenConnection();
            Assert.Equal(ConnectionState.Open, ownedConnection.State);
            ownedContext.Database.CloseConnection();
            Assert.Equal(ConnectionState.Closed, ownedConnection.State);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => ownedContext.Database.OpenConnectionAsync(new CancellationToken(canceled: true)));
            await ownedContext.Database.OpenConnectionAsync();
            Assert.Equal(ConnectionState.Open, ownedConnection.State);
            await ownedContext.Database.CloseConnectionAsync();
        }

        Assert.Equal(ConnectionState.Closed, ownedConnection.State);
        Assert.Throws<ObjectDisposedException>(() => ownedConnection.Open());

        var suppliedTable = "L_" + Guid.NewGuid().ToString("N")[..16];
        using var supplied = new KingbaseConnection(settings.ConnectionString);
        var suppliedOptions = new DbContextOptionsBuilder<LiveContext>()
            .UseKingbase(supplied, mode)
            .EnableKingbaseSchemaManagement(settings.Schema)
            .ReplaceService<IModelCacheKeyFactory, LiveModelCacheKeyFactory>()
            .IgnoreManyServiceProvidersWarning()
            .Options;
        await using (var suppliedContext = new LiveContext(
            suppliedOptions,
            suppliedTable,
            settings.Schema,
            mode))
        {
            await suppliedContext.Database.OpenConnectionAsync();
            Assert.Equal(ConnectionState.Open, supplied.State);
            await suppliedContext.Database.CloseConnectionAsync();
            Assert.Equal(ConnectionState.Closed, supplied.State);
            suppliedContext.Database.OpenConnection();
            Assert.Equal(ConnectionState.Open, supplied.State);
        }

        Assert.Equal(ConnectionState.Open, supplied.State);
        await supplied.CloseAsync();
        await supplied.OpenAsync();
        Assert.Equal(ConnectionState.Open, supplied.State);
        await supplied.CloseAsync();

        var otherSettings = LiveTestSupport.GetSettings(NextMode(mode));
        var mismatchBuilder = new KingbaseConnectionStringBuilder(otherSettings.ConnectionString);
        mismatchBuilder.CompatibilityMode = ToDriverMode(mode);
        var mismatchedConnectionString = mismatchBuilder.ConnectionString;
        var mismatchTable = "L_" + Guid.NewGuid().ToString("N")[..16];

        var mismatchOptions = new DbContextOptionsBuilder<LiveContext>()
            .UseKingbase(mismatchedConnectionString, mode)
            .EnableKingbaseSchemaManagement(settings.Schema)
            .ReplaceService<IModelCacheKeyFactory, LiveModelCacheKeyFactory>()
            .IgnoreManyServiceProvidersWarning()
            .Options;
        await using (var mismatchContext = new LiveContext(
            mismatchOptions,
            mismatchTable,
            settings.Schema,
            mode))
        {
            var exception = await Assert.ThrowsAsync<NotSupportedException>(
                () => mismatchContext.Database.OpenConnectionAsync());
            Assert.Contains("mode", exception.Message, StringComparison.OrdinalIgnoreCase);
            AssertNoSecrets(exception, mismatchBuilder.Password, mismatchedConnectionString);
            Assert.Equal(ConnectionState.Closed, mismatchContext.Database.GetDbConnection().State);
            var syncException = Assert.Throws<NotSupportedException>(
                () => mismatchContext.Database.OpenConnection());
            Assert.Contains("mode", syncException.Message, StringComparison.OrdinalIgnoreCase);
            AssertNoSecrets(syncException, mismatchBuilder.Password, mismatchedConnectionString);
            Assert.Equal(ConnectionState.Closed, mismatchContext.Database.GetDbConnection().State);
        }

        using var suppliedMismatch = new KingbaseConnection(mismatchedConnectionString);
        var suppliedMismatchOptions = new DbContextOptionsBuilder<LiveContext>()
            .UseKingbase(suppliedMismatch, mode)
            .EnableKingbaseSchemaManagement(settings.Schema)
            .ReplaceService<IModelCacheKeyFactory, LiveModelCacheKeyFactory>()
            .IgnoreManyServiceProvidersWarning()
            .Options;
        await using (var suppliedMismatchContext = new LiveContext(
            suppliedMismatchOptions,
            mismatchTable,
            settings.Schema,
            mode))
        {
            var exception = await Assert.ThrowsAsync<NotSupportedException>(
                () => suppliedMismatchContext.Database.OpenConnectionAsync());
            Assert.Contains("mode", exception.Message, StringComparison.OrdinalIgnoreCase);
            AssertNoSecrets(exception, mismatchBuilder.Password, mismatchedConnectionString);
            Assert.Equal(ConnectionState.Closed, suppliedMismatch.State);
            var syncException = Assert.Throws<NotSupportedException>(
                () => suppliedMismatchContext.Database.OpenConnection());
            Assert.Contains("mode", syncException.Message, StringComparison.OrdinalIgnoreCase);
            AssertNoSecrets(syncException, mismatchBuilder.Password, mismatchedConnectionString);
            Assert.Equal(ConnectionState.Closed, suppliedMismatch.State);
        }
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Quoted_identifiers_and_schema_qualified_model_roundtrip(KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var tableName = "L Q " + Guid.NewGuid().ToString("N")[..8];
        var options = new DbContextOptionsBuilder<QuotedIdentifierContext>()
            .UseKingbase(settings.ConnectionString, mode)
            .EnableKingbaseSchemaManagement(settings.Schema)
            .ReplaceService<IModelCacheKeyFactory, QuotedIdentifierModelCacheKeyFactory>()
            .IgnoreManyServiceProvidersWarning()
            .Options;
        await using var context = new QuotedIdentifierContext(options, tableName, settings.Schema, mode);
        try
        {
            Assert.True(await context.Database.EnsureCreatedAsync());
            var first = new QuotedRow
            {
                SelectValue = "select value",
                MixedCase = "Mixed Case 中文",
                UnicodeName = "中文"
            };
            var second = new QuotedRow
            {
                SelectValue = "second",
                MixedCase = "other",
                UnicodeName = "other"
            };
            context.Rows.AddRange(first, second);
            await context.SaveChangesAsync();
            Assert.True(first.Id > 0);

            var matched = await context.Rows.AsNoTracking()
                .Where(row => row.SelectValue == "select value"
                    && row.MixedCase.StartsWith("Mixed ")
                    && row.UnicodeName == "中文")
                .SingleAsync();
            Assert.Equal(first.Id, matched.Id);
            Assert.Equal("Mixed Case 中文", matched.MixedCase);

            first.MixedCase = "updated";
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();
            Assert.Equal(
                "updated",
                await context.Rows.Where(row => row.Id == first.Id)
                    .Select(row => row.MixedCase)
                    .SingleAsync());

            context.Rows.Remove(second);
            await context.SaveChangesAsync();
            Assert.Equal(1, await context.Rows.CountAsync());
        }
        finally
        {
            await context.DropTableAsync();
        }
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Diagnostics_interceptors_query_tags_and_log_redaction(KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var password = new KingbaseConnectionStringBuilder(settings.ConnectionString).Password;
        var tableName = "L_" + Guid.NewGuid().ToString("N")[..16];
        var messages = new List<string>();
        var commandInterceptor = new RecordingCommandInterceptor();
        var saveChangesInterceptor = new RecordingSaveChangesInterceptor();
        var options = new DbContextOptionsBuilder<LiveContext>()
            .UseKingbase(settings.ConnectionString, mode)
            .EnableKingbaseSchemaManagement(settings.Schema)
            .ReplaceService<IModelCacheKeyFactory, LiveModelCacheKeyFactory>()
            .AddInterceptors(commandInterceptor, saveChangesInterceptor)
            .LogTo(messages.Add, LogLevel.Information)
            .IgnoreManyServiceProvidersWarning()
            .Options;
        await using var context = new LiveContext(options, tableName, settings.Schema, mode);
        await context.CreateAsync();
        try
        {
            var entity = new LiveEntity
            {
                Name = "interceptor",
                Active = true,
                Amount = 10m,
                Uid = Guid.NewGuid(),
                Payload = [1, 2, 3],
                Count = 1,
                Day = new DateOnly(2024, 1, 1),
                Time = new TimeOnly(1, 1, 1),
                Duration = TimeSpan.FromSeconds(1),
                Version = 1
            };
            context.Entities.Add(entity);
            await context.SaveChangesAsync();
            Assert.True(entity.Id > 0);
            Assert.True(saveChangesInterceptor.SavingCount > 0);
            Assert.True(saveChangesInterceptor.SavedCount > 0);
            Assert.Contains(saveChangesInterceptor.EntryCounts, count => count == 1);
            Assert.NotEmpty(commandInterceptor.ExecutedTexts);

            var tagged = await context.Entities
                .Where(value => value.Id == entity.Id)
                .TagWith("kingbase-live-tag")
                .ToListAsync();
            Assert.Single(tagged);
            Assert.Contains(
                commandInterceptor.ExecutedTexts,
                sql => sql.Contains("kingbase-live-tag", StringComparison.Ordinal)
                    && sql.Contains("kingbase-intercept", StringComparison.Ordinal));
            Assert.Contains(messages, message => message.Contains("kingbase-live-tag", StringComparison.Ordinal));

            var hiddenParameter = "param-hidden-" + Guid.NewGuid().ToString("N");
            Assert.Empty(await context.Entities
                .Where(value => value.Name == hiddenParameter)
                .TagWith("kingbase-default-param-tag")
                .ToListAsync());
            var defaultParamLog = string.Join(
                "\n",
                messages.Where(message => message.Contains("kingbase-default-param-tag", StringComparison.Ordinal)));
            Assert.Contains("'?'", defaultParamLog, StringComparison.Ordinal);
            Assert.DoesNotContain(hiddenParameter, defaultParamLog, StringComparison.Ordinal);

            var sensitiveMessages = new List<string>();
            var visibleParameter = "param-visible-" + Guid.NewGuid().ToString("N");
            var sensitiveOptions = new DbContextOptionsBuilder<LiveContext>()
                .UseKingbase(settings.ConnectionString, mode)
                .EnableKingbaseSchemaManagement(settings.Schema)
                .ReplaceService<IModelCacheKeyFactory, LiveModelCacheKeyFactory>()
                .EnableSensitiveDataLogging()
                .LogTo(sensitiveMessages.Add, LogLevel.Information)
                .IgnoreManyServiceProvidersWarning()
                .Options;
            await using (var sensitiveContext = new LiveContext(
                sensitiveOptions,
                tableName,
                settings.Schema,
                mode))
            {
                Assert.Empty(await sensitiveContext.Entities
                    .Where(value => value.Name == visibleParameter)
                    .TagWith("kingbase-sensitive-param-tag")
                    .ToListAsync());
            }

            Assert.Contains(
                sensitiveMessages,
                message => message.Contains("kingbase-sensitive-param-tag", StringComparison.Ordinal)
                    && message.Contains(visibleParameter, StringComparison.Ordinal));
            Assert.DoesNotContain(string.Join("\n", sensitiveMessages), password, StringComparison.Ordinal);
            Assert.DoesNotContain(
                string.Join("\n", sensitiveMessages),
                "Password=",
                StringComparison.OrdinalIgnoreCase);

            var trackedId = entity.Id;
            entity.Version++;
            await context.SaveChangesAsync();
            await using var staleContext = new LiveContext(options, tableName, settings.Schema, mode);
            var stale = await staleContext.Entities.SingleAsync(value => value.Id == trackedId);
            entity.Version++;
            await context.SaveChangesAsync();
            stale.Version++;
            var savingBeforeFailure = saveChangesInterceptor.SavingCount;
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => staleContext.SaveChangesAsync());
            Assert.True(saveChangesInterceptor.SavingCount > savingBeforeFailure);

            var combinedLog = string.Join("\n", messages);
            Assert.DoesNotContain("Password=", combinedLog, StringComparison.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(password))
            {
                Assert.DoesNotContain(password, combinedLog, StringComparison.Ordinal);
            }
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    private static void AssertNoSecrets(Exception exception, string password, string connectionString)
    {
        var text = exception.ToString();
        Assert.DoesNotContain(connectionString, text, StringComparison.Ordinal);
        Assert.DoesNotContain("Password=", text, StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrEmpty(password))
        {
            Assert.DoesNotContain(password, text, StringComparison.Ordinal);
        }
    }

    private static KingbaseCompatibilityMode NextMode(KingbaseCompatibilityMode mode)
        => mode switch
        {
            KingbaseCompatibilityMode.PostgreSql => KingbaseCompatibilityMode.Oracle,
            KingbaseCompatibilityMode.Oracle => KingbaseCompatibilityMode.MySql,
            KingbaseCompatibilityMode.MySql => KingbaseCompatibilityMode.SqlServer,
            KingbaseCompatibilityMode.SqlServer => KingbaseCompatibilityMode.PostgreSql,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown compatibility mode.")
        };

    private static KingbaseConnector.KingbaseCompatibilityMode ToDriverMode(KingbaseCompatibilityMode mode)
        => mode switch
        {
            KingbaseCompatibilityMode.PostgreSql => KingbaseConnector.KingbaseCompatibilityMode.PostgreSql,
            KingbaseCompatibilityMode.Oracle => KingbaseConnector.KingbaseCompatibilityMode.Oracle,
            KingbaseCompatibilityMode.MySql => KingbaseConnector.KingbaseCompatibilityMode.MySql,
            KingbaseCompatibilityMode.SqlServer => KingbaseConnector.KingbaseCompatibilityMode.SqlServer,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown compatibility mode.")
        };

    private sealed class RecordingCommandInterceptor : DbCommandInterceptor
    {
        public List<string> ExecutedTexts { get; } = [];

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result)
        {
            Observe(command);
            return result;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Observe(command);
            return ValueTask.FromResult(result);
        }

        private void Observe(DbCommand command)
        {
            if (command.CommandText.Contains("kingbase-live-tag", StringComparison.Ordinal))
            {
                command.CommandText += "\n/*kingbase-intercept*/";
            }

            ExecutedTexts.Add(command.CommandText);
        }
    }

    private sealed class RecordingSaveChangesInterceptor : SaveChangesInterceptor
    {
        public int SavingCount { get; private set; }
        public int SavedCount { get; private set; }
        public List<int> EntryCounts { get; } = [];

        public override InterceptionResult<int> SavingChanges(
            DbContextEventData eventData,
            InterceptionResult<int> result)
        {
            RecordSaving(eventData);
            return result;
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            RecordSaving(eventData);
            return ValueTask.FromResult(result);
        }

        public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
        {
            SavedCount++;
            return result;
        }

        public override ValueTask<int> SavedChangesAsync(
            SaveChangesCompletedEventData eventData,
            int result,
            CancellationToken cancellationToken = default)
        {
            SavedCount++;
            return ValueTask.FromResult(result);
        }

        private void RecordSaving(DbContextEventData eventData)
        {
            SavingCount++;
            EntryCounts.Add(eventData.Context?.ChangeTracker.Entries().Count() ?? -1);
        }
    }
}

public sealed class QuotedRow
{
    public int Id { get; set; }
    public string SelectValue { get; set; } = string.Empty;
    public string MixedCase { get; set; } = string.Empty;
    public string UnicodeName { get; set; } = string.Empty;
}

public sealed class QuotedIdentifierContext : DbContext
{
    public QuotedIdentifierContext(
        DbContextOptions<QuotedIdentifierContext> options,
        string tableName,
        string schema,
        KingbaseCompatibilityMode mode)
        : base(options)
    {
        TableName = tableName;
        Schema = schema;
        Mode = mode;
    }

    public DbSet<QuotedRow> Rows => Set<QuotedRow>();
    public string TableName { get; }
    public string Schema { get; }
    public KingbaseCompatibilityMode Mode { get; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<QuotedRow>(entity =>
        {
            entity.ToTable(TableName);
            entity.HasKey(row => row.Id);
            entity.Property(row => row.Id).ValueGeneratedOnAdd().HasColumnName("Id Column");
            entity.Property(row => row.SelectValue).HasColumnName("select").HasMaxLength(100).IsRequired();
            entity.Property(row => row.MixedCase).HasColumnName("Mixed Case").HasMaxLength(100).IsRequired();
            entity.Property(row => row.UnicodeName).HasColumnName("名称").HasMaxLength(100).IsRequired();
        });
    }

    public async Task DropTableAsync()
    {
        var table = Mode switch
        {
            KingbaseCompatibilityMode.PostgreSql or KingbaseCompatibilityMode.Oracle =>
                $"\"{Schema.Replace("\"", "\"\"")}\".\"{TableName.Replace("\"", "\"\"")}\"",
            KingbaseCompatibilityMode.MySql =>
                $"`{Schema.Replace("`", "``")}`.`{TableName.Replace("`", "``")}`",
            KingbaseCompatibilityMode.SqlServer =>
                $"[{Schema.Replace("]", "]]")}].[{TableName.Replace("]", "]]")}]",
            _ => throw new ArgumentOutOfRangeException()
        };
        try
        {
#pragma warning disable EF1003 // The table identifier is generated and provider-quoted; no user input is concatenated.
            await Database.ExecuteSqlRawAsync("DROP TABLE " + table);
#pragma warning restore EF1003
        }
        catch
        {
            // Cleanup is best-effort after an assertion; the unique table belongs only to this run.
        }
    }
}

public sealed class QuotedIdentifierModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime)
        => context is QuotedIdentifierContext quoted
            ? (context.GetType(), quoted.TableName, quoted.Schema, quoted.Mode, designTime)
            : (context.GetType(), designTime);
}
