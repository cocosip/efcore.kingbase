using System.Data;
using System.Data.Common;
using System.Threading;
using KingbaseConnector;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Kingbase.EntityFrameworkCore.LiveTests;

public sealed class LiveTransactionWriteTests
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
    public async Task Transactions_UseTransaction_disposal_and_isolation_levels(KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var (context, tableName) = LiveTestSupport.CreateContext(mode);
        await using var _ = context;
        await context.CreateAsync();
        try
        {
            await using (var transaction = await context.Database.BeginTransactionAsync())
            {
                context.Entities.Add(NewEntity("disposed", Guid.NewGuid()));
                await context.SaveChangesAsync();
            }

            context.ChangeTracker.Clear();
            Assert.Equal(0, await context.Entities.CountAsync());

            foreach (var isolationLevel in new[]
            {
                IsolationLevel.ReadCommitted,
                IsolationLevel.RepeatableRead,
                IsolationLevel.Serializable
            })
            {
                context.ChangeTracker.Clear();
                await using var transaction = await context.Database.BeginTransactionAsync(isolationLevel);
                context.Entities.Add(NewEntity("iso-" + isolationLevel, Guid.NewGuid()));
                await context.SaveChangesAsync();
                await transaction.CommitAsync();
            }

            Assert.Equal(3, await context.Entities.CountAsync());

            await using (var transaction = await context.Database.BeginTransactionAsync())
            {
                transaction.CreateSavepoint("ef_release_sync");
                context.Entities.Add(NewEntity("released", Guid.NewGuid()));
                await context.SaveChangesAsync();
                transaction.ReleaseSavepoint("ef_release_sync");
                transaction.Commit();
            }

            context.ChangeTracker.Clear();
            Assert.Equal(4, await context.Entities.CountAsync());

            await using (var outer = await context.Database.BeginTransactionAsync())
            {
                context.Entities.Add(NewEntity("nested-outer", Guid.NewGuid()));
                await context.SaveChangesAsync();
                var nested = await Assert.ThrowsAsync<InvalidOperationException>(
                    () => context.Database.BeginTransactionAsync());
                Assert.Contains("already in a transaction", nested.Message, StringComparison.OrdinalIgnoreCase);
                context.Entities.Add(NewEntity("nested-outer-after-rejection", Guid.NewGuid()));
                await context.SaveChangesAsync();
                await outer.CommitAsync();
            }

            context.ChangeTracker.Clear();
            var namesAfterNested = await context.Entities.AsNoTracking().Select(entity => entity.Name).ToListAsync();
            Assert.Contains("nested-outer", namesAfterNested);
            Assert.Contains("nested-outer-after-rejection", namesAfterNested);
            Assert.Equal(6, namesAfterNested.Count);

            context.ChangeTracker.Clear();
            await Assert.ThrowsAnyAsync<Exception>(
                () => context.Database.BeginTransactionAsync(IsolationLevel.Chaos));
            Assert.Null(context.Database.CurrentTransaction);
            await context.Database.CloseConnectionAsync();

            using var connection = new KingbaseConnection(settings.ConnectionString);
            await connection.OpenAsync();
            await using (var dbTransaction = await connection.BeginTransactionAsync())
            {
                var suppliedOptions = new DbContextOptionsBuilder<LiveContext>()
                    .UseKingbase(connection, mode)
                    .EnableKingbaseSchemaManagement(settings.Schema)
                    .ReplaceService<IModelCacheKeyFactory, LiveModelCacheKeyFactory>()
                    .IgnoreManyServiceProvidersWarning()
                    .Options;
                await using (var transactionContext = new LiveContext(
                    suppliedOptions,
                    tableName,
                    settings.Schema,
                    mode))
                {
                    await using var adopted = await transactionContext.Database.UseTransactionAsync(dbTransaction);
                    Assert.NotNull(adopted);
                    transactionContext.Entities.Add(NewEntity("adopted", Guid.NewGuid()));
                    await transactionContext.SaveChangesAsync();
                    Assert.Same(dbTransaction, transactionContext.Database.CurrentTransaction!.GetDbTransaction());
                    await adopted.CommitAsync();
                }

                Assert.Contains(
                    "adopted",
                    await context.Entities.AsNoTracking().Select(entity => entity.Name).ToListAsync());

                await dbTransaction.DisposeAsync();
                await Assert.ThrowsAsync<InvalidOperationException>(
                    () => context.Database.UseTransactionAsync(dbTransaction));
            }

            using var otherConnection = new KingbaseConnection(settings.ConnectionString);
            await otherConnection.OpenAsync();
            await using var foreignTransaction = await otherConnection.BeginTransactionAsync();
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => context.Database.UseTransactionAsync(foreignTransaction));
            await foreignTransaction.RollbackAsync();
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Cancellation_and_non_retrying_execution(KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var (context, tableName) = LiveTestSupport.CreateContext(mode);
        await using var _ = context;
        await context.CreateAsync();
        try
        {
            Assert.False(context.Database.CreateExecutionStrategy().RetriesOnFailure);

            var commandInterceptor = new CommandCounterInterceptor();
            var options = new DbContextOptionsBuilder<LiveContext>()
                .UseKingbase(settings.ConnectionString, mode)
                .EnableKingbaseSchemaManagement(settings.Schema)
                .ReplaceService<IModelCacheKeyFactory, LiveModelCacheKeyFactory>()
                .AddInterceptors(commandInterceptor)
                .IgnoreManyServiceProvidersWarning()
                .Options;
            await using var cancelContext = new LiveContext(options, tableName, settings.Schema, mode);

            commandInterceptor.Reset();
            cancelContext.Entities.Add(NewEntity("cancelled", Guid.NewGuid()));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => cancelContext.SaveChangesAsync(new CancellationToken(canceled: true)));
            Assert.Empty(commandInterceptor.Texts);
            Assert.False(await context.Entities.AnyAsync(entity => entity.Name == "cancelled"));

            cancelContext.ChangeTracker.Clear();
            commandInterceptor.Reset();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => cancelContext.Entities.ToListAsync(new CancellationToken(canceled: true)));
            Assert.Empty(commandInterceptor.Texts);

            cancelContext.Entities.Add(NewEntity("after-cancel", Guid.NewGuid()));
            await cancelContext.SaveChangesAsync();
            Assert.Equal(1, await context.Entities.CountAsync(entity => entity.Name == "after-cancel"));
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Writes_graph_constraints_concurrency_and_bulk_dml(KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var options = new DbContextOptionsBuilder<LiveWriteContext>()
            .UseKingbase(settings.ConnectionString, mode)
            .EnableKingbaseSchemaManagement(settings.Schema)
            .ReplaceService<IModelCacheKeyFactory, LiveWriteModelCacheKeyFactory>()
            .IgnoreManyServiceProvidersWarning()
            .Options;
        if (Environment.GetEnvironmentVariable("KINGBASE_LIVE_SQL_LOG") is { Length: > 0 } logPath)
        {
            options = (DbContextOptions<LiveWriteContext>)new DbContextOptionsBuilder<LiveWriteContext>(options)
                .LogTo(
                    message => System.IO.File.AppendAllText(logPath, $"[{mode}] {message}{Environment.NewLine}"),
                    LogLevel.Information)
                .Options;
        }
        await using var context = new LiveWriteContext(options, settings.Schema, mode, suffix);
        await context.CreateAsync();
        try
        {
            var parent = new WriteParent
            {
                Name = "p-" + suffix,
                Children =
                [
                    new WriteChild { Label = "c1-" + suffix },
                    new WriteChild { Label = "c2-" + suffix }
                ]
            };
            context.Parents.Add(parent);
            await context.SaveChangesAsync();
            Assert.True(parent.Id > 0);
            Assert.All(parent.Children, child => Assert.True(child.Id > 0));
            Assert.All(parent.Children, child => Assert.Equal(parent.Id, child.ParentId));

            parent.Note = "updated";
            parent.Children[0].Label = "c1u-" + suffix;
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();
            var reloaded = await context.Parents.Include(item => item.Children)
                .SingleAsync(item => item.Id == parent.Id);
            Assert.Equal("updated", reloaded.Note);
            Assert.Equal("c1u-" + suffix, reloaded.Children.Single(child => child.Id == parent.Children[0].Id).Label);

            var orphanChildId = parent.Children[1].Id;
            await using (var orphanContext = new LiveWriteContext(options, settings.Schema, mode, suffix))
            {
                var graph = await orphanContext.Parents.Include(item => item.Children)
                    .SingleAsync(item => item.Id == parent.Id);
                var removed = graph.Children.Single(child => child.Id == orphanChildId);
                graph.Children.Remove(removed);
                await orphanContext.SaveChangesAsync();
            }

            context.ChangeTracker.Clear();
            Assert.False(await context.Children.AnyAsync(child => child.Id == orphanChildId));

            var commandInterceptor = new CommandCounterInterceptor();
            var interceptedOptions = new DbContextOptionsBuilder<LiveWriteContext>(options)
                .AddInterceptors(commandInterceptor)
                .IgnoreManyServiceProvidersWarning()
                .Options;

            await using (var duplicateContext = new LiveWriteContext(
                interceptedOptions,
                settings.Schema,
                mode,
                suffix))
            {
                commandInterceptor.Reset();
                duplicateContext.Parents.Add(new WriteParent { Name = "p-" + suffix });
                var exception = await Assert.ThrowsAsync<DbUpdateException>(() => duplicateContext.SaveChangesAsync());
                AssertDriverInnerException(exception);
                Assert.Contains(exception.Entries, entry => entry.Entity is WriteParent);
                Assert.Equal(1, commandInterceptor.Texts.Count(
                    sql => sql.Contains("INSERT", StringComparison.OrdinalIgnoreCase)));
            }

            context.ChangeTracker.Clear();
            await using (var failingGraphContext = new LiveWriteContext(
                interceptedOptions,
                settings.Schema,
                mode,
                suffix))
            {
                commandInterceptor.Reset();
                failingGraphContext.Parents.Add(new WriteParent
                {
                    Name = "rollback-" + suffix,
                    Children =
                    [
                        new WriteChild { Label = "dup-" + suffix },
                        new WriteChild { Label = "dup-" + suffix }
                    ]
                });
                var exception = await Assert.ThrowsAsync<DbUpdateException>(() => failingGraphContext.SaveChangesAsync());
                AssertDriverInnerException(exception);
                Assert.Contains(exception.Entries, entry => entry.Entity is WriteChild);
                Assert.Equal(3, commandInterceptor.Texts.Count(
                    sql => sql.Contains("INSERT", StringComparison.OrdinalIgnoreCase)));
            }

            context.ChangeTracker.Clear();
            Assert.False(await context.Parents.AnyAsync(item => item.Name == "rollback-" + suffix));
            Assert.False(await context.Children.AnyAsync(item => item.Label == "dup-" + suffix));

            await using (var foreignKeyContext = new LiveWriteContext(options, settings.Schema, mode, suffix))
            {
                foreignKeyContext.Children.Add(new WriteChild
                {
                    ParentId = int.MaxValue,
                    Label = "orphan-" + suffix
                });
                var exception = await Assert.ThrowsAsync<DbUpdateException>(() => foreignKeyContext.SaveChangesAsync());
                AssertDriverInnerException(exception);
                Assert.Contains(exception.Entries, entry => entry.Entity is WriteChild);
            }

            context.ChangeTracker.Clear();
            Assert.False(await context.Children.AnyAsync(item => item.Label == "orphan-" + suffix));

            await using (var checkConstraintContext = new LiveWriteContext(options, settings.Schema, mode, suffix))
            {
                checkConstraintContext.Parents.Add(new WriteParent
                {
                    Name = "negative-" + suffix,
                    Priority = -1
                });
                var exception = await Assert.ThrowsAsync<DbUpdateException>(
                    () => checkConstraintContext.SaveChangesAsync());
                AssertDriverInnerException(exception);
                Assert.Contains(exception.Entries, entry => entry.Entity is WriteParent);
            }

            context.ChangeTracker.Clear();
            Assert.False(await context.Parents.AnyAsync(item => item.Name == "negative-" + suffix));

            context.CompositeItems.AddRange(
                new CompositeWriteItem { KeyA = 1, KeyB = 2, Name = "null-token", Token = null },
                new CompositeWriteItem { KeyA = 1, KeyB = 3, Name = "value-token", Token = 7 });
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            await using var staleNullContext = new LiveWriteContext(options, settings.Schema, mode, suffix);
            await using var staleValueContext = new LiveWriteContext(options, settings.Schema, mode, suffix);
            var staleNull = await staleNullContext.CompositeItems.SingleAsync(item => item.KeyA == 1 && item.KeyB == 2);
            var staleValue = await staleValueContext.CompositeItems.SingleAsync(item => item.KeyA == 1 && item.KeyB == 3);
            var trackedNull = await context.CompositeItems.SingleAsync(item => item.KeyA == 1 && item.KeyB == 2);
            var trackedValue = await context.CompositeItems.SingleAsync(item => item.KeyA == 1 && item.KeyB == 3);
            trackedNull.Name = "null-token-updated";
            trackedNull.Token = 1;
            trackedValue.Name = "value-token-updated";
            trackedValue.Token = 8;
            await context.SaveChangesAsync();
            var afterMainUpdate = await context.CompositeItems.AsNoTracking()
                .SingleAsync(item => item.KeyA == 1 && item.KeyB == 2);
            Assert.Equal("null-token-updated", afterMainUpdate.Name);
            Assert.Equal(1, afterMainUpdate.Token);

            staleNull.Name = "stale-null";
            var nullConcurrency = await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
                () => staleNullContext.SaveChangesAsync());
            Assert.Contains(nullConcurrency.Entries, entry => entry.Entity is CompositeWriteItem);
            staleValue.Name = "stale-value";
            var valueConcurrency = await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
                () => staleValueContext.SaveChangesAsync());
            Assert.Contains(valueConcurrency.Entries, entry => entry.Entity is CompositeWriteItem);

            await using (var compositeContext = new LiveWriteContext(options, settings.Schema, mode, suffix))
            {
                var toUpdate = await compositeContext.CompositeItems.SingleAsync(item => item.KeyA == 1 && item.KeyB == 2);
                toUpdate.Name = "composite-updated";
                await compositeContext.SaveChangesAsync();
                var toDelete = await compositeContext.CompositeItems.SingleAsync(item => item.KeyA == 1 && item.KeyB == 3);
                compositeContext.CompositeItems.Remove(toDelete);
                await compositeContext.SaveChangesAsync();
            }

            context.ChangeTracker.Clear();
            Assert.Equal(
                "composite-updated",
                await context.CompositeItems.Where(item => item.KeyA == 1 && item.KeyB == 2)
                    .Select(item => item.Name).SingleAsync());
            Assert.False(await context.CompositeItems.AnyAsync(item => item.KeyA == 1 && item.KeyB == 3));

            context.ChangeTracker.Clear();
            context.CompositeItems.Add(new CompositeWriteItem
            {
                KeyA = 2,
                KeyB = 2,
                Name = "null-delete",
                Token = null
            });
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();
            await using (var deleteNullContext = new LiveWriteContext(options, settings.Schema, mode, suffix))
            {
                var toDeleteNull = await deleteNullContext.CompositeItems.SingleAsync(item => item.KeyA == 2 && item.KeyB == 2);
                deleteNullContext.CompositeItems.Remove(toDeleteNull);
                await deleteNullContext.SaveChangesAsync();
            }

            context.ChangeTracker.Clear();
            Assert.False(await context.CompositeItems.AnyAsync(item => item.KeyA == 2 && item.KeyB == 2));

            context.CompositeItems.AddRange(
                new CompositeWriteItem { KeyA = 3, KeyB = 1, Name = "missing-null", Token = null },
                new CompositeWriteItem { KeyA = 3, KeyB = 2, Name = "missing-value", Token = 9 },
                new CompositeWriteItem { KeyA = 4, KeyB = 1, Name = "missing-delete", Token = 5 });
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();
            await using (var missingNullContext = new LiveWriteContext(options, settings.Schema, mode, suffix))
            await using (var missingValueContext = new LiveWriteContext(options, settings.Schema, mode, suffix))
            await using (var missingDeleteContext = new LiveWriteContext(options, settings.Schema, mode, suffix))
            await using (var missingDeleterContext = new LiveWriteContext(options, settings.Schema, mode, suffix))
            {
                var missingNull = await missingNullContext.CompositeItems.SingleAsync(item => item.KeyA == 3 && item.KeyB == 1);
                var missingValue = await missingValueContext.CompositeItems.SingleAsync(item => item.KeyA == 3 && item.KeyB == 2);
                var missingDelete = await missingDeleteContext.CompositeItems.SingleAsync(item => item.KeyA == 4 && item.KeyB == 1);
                var toDelete = await missingDeleterContext.CompositeItems
                    .Where(item => item.KeyA == 3 || item.KeyA == 4)
                    .ToListAsync();
                missingDeleterContext.CompositeItems.RemoveRange(toDelete);
                await missingDeleterContext.SaveChangesAsync();

                missingNull.Name = "update-missing-null";
                var nullMissing = await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
                    () => missingNullContext.SaveChangesAsync());
                Assert.Contains(nullMissing.Entries, entry => entry.Entity is CompositeWriteItem);

                missingValue.Name = "update-missing-value";
                var valueMissing = await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
                    () => missingValueContext.SaveChangesAsync());
                Assert.Contains(valueMissing.Entries, entry => entry.Entity is CompositeWriteItem);

                missingDeleteContext.CompositeItems.Remove(missingDelete);
                var deleteMissing = await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
                    () => missingDeleteContext.SaveChangesAsync());
                Assert.Contains(deleteMissing.Entries, entry => entry.Entity is CompositeWriteItem);
            }

            context.ChangeTracker.Clear();
            Assert.False(await context.CompositeItems.AnyAsync(item => item.KeyA == 3 || item.KeyA == 4));

            context.IntKeyItems.Add(new ExplicitIntItem { Id = 4242, Name = "explicit-int" });
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();
            var loadedInt = await context.IntKeyItems.SingleAsync(item => item.Id == 4242);
            Assert.Equal("explicit-int", loadedInt.Name);
            loadedInt.Name = "explicit-int-updated";
            await context.SaveChangesAsync();
            context.IntKeyItems.Remove(loadedInt);
            await context.SaveChangesAsync();
            Assert.False(await context.IntKeyItems.AnyAsync(item => item.Id == 4242));

            var guidId = Guid.NewGuid();
            var secondGuidId = Guid.NewGuid();
            context.ChangeTracker.Clear();
            context.GuidItems.AddRange(
                new ExplicitGuidItem { Id = guidId, Name = "guid" },
                new ExplicitGuidItem { Id = secondGuidId, Name = "second-guid" });
            await context.SaveChangesAsync();
            Assert.Equal(2, await context.GuidItems.CountAsync(item => item.Id == guidId || item.Id == secondGuidId));
            context.ChangeTracker.Clear();
            var loadedGuid = await context.GuidItems.SingleAsync(item => item.Id == guidId);
            Assert.Equal("guid", loadedGuid.Name);
            loadedGuid.Name = "guid-updated";
            await context.SaveChangesAsync();
            context.GuidItems.RemoveRange(
                loadedGuid,
                await context.GuidItems.SingleAsync(item => item.Id == secondGuidId));
            await context.SaveChangesAsync();
            Assert.False(await context.GuidItems.AnyAsync(item => item.Id == guidId || item.Id == secondGuidId));

            await using (var bulkContext = new LiveWriteContext(
                interceptedOptions,
                settings.Schema,
                mode,
                suffix))
            {
                var trackedInBulk = await bulkContext.Parents.SingleAsync(item => item.Id == parent.Id);
                commandInterceptor.Reset();
                var updated = await bulkContext.Parents
                    .Where(item => item.Id == parent.Id)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Note, item => item.Note + "!"));
                Assert.Equal(1, updated);
                Assert.Null(bulkContext.Database.CurrentTransaction);
                Assert.Equal("updated", trackedInBulk.Note);
                Assert.Equal(EntityState.Unchanged, bulkContext.Entry(trackedInBulk).State);
                Assert.Single(commandInterceptor.Texts);
                Assert.Contains("UPDATE", commandInterceptor.Texts[0], StringComparison.OrdinalIgnoreCase);
                Assert.Contains("WHERE", commandInterceptor.Texts[0], StringComparison.OrdinalIgnoreCase);
                Assert.Equal(
                    "updated!",
                    await bulkContext.Parents.AsNoTracking()
                        .Where(item => item.Id == parent.Id)
                        .Select(item => item.Note)
                        .SingleAsync());

                await Assert.ThrowsAsync<InvalidOperationException>(
                    () => bulkContext.Parents
                        .Where(item => item.Id == parent.Id)
                        .ExecuteUpdateAsync(setters => setters.SetProperty(
                            item => item.Priority,
                            item => int.Parse(item.Note!))));

                commandInterceptor.Reset();
                var deleted = await bulkContext.Parents
                    .Where(item => item.Id == parent.Id)
                    .ExecuteDeleteAsync();
                Assert.Equal(1, deleted);
                Assert.Null(bulkContext.Database.CurrentTransaction);
                Assert.Single(commandInterceptor.Texts);
                Assert.Contains("DELETE", commandInterceptor.Texts[0], StringComparison.OrdinalIgnoreCase);
                Assert.Contains("WHERE", commandInterceptor.Texts[0], StringComparison.OrdinalIgnoreCase);
            }

            context.ChangeTracker.Clear();
            Assert.False(await context.Parents.AnyAsync(item => item.Id == parent.Id));
            Assert.False(await context.Children.AnyAsync(child => child.ParentId == parent.Id));
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    private static LiveEntity NewEntity(string name, Guid uid)
        => new()
        {
            Name = name,
            Active = true,
            Amount = 1.00m,
            Uid = uid,
            Payload = [1, 2, 3],
            Count = 1,
            Day = new DateOnly(2024, 1, 1),
            Time = new TimeOnly(1, 1, 1),
            Duration = TimeSpan.FromSeconds(1),
            Version = 1
        };

    private static void AssertDriverInnerException(DbUpdateException exception)
    {
        Assert.NotNull(exception.InnerException);
        for (Exception current = exception; current.InnerException is not null; current = current.InnerException)
        {
            if (current.InnerException is KingbaseException)
            {
                return;
            }
        }

        Assert.Fail("DbUpdateException did not preserve a KingbaseException inner error.");
    }

    private sealed class CommandCounterInterceptor : DbCommandInterceptor
    {
        public List<string> Texts { get; } = [];

        public void Reset() => Texts.Clear();

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result)
        {
            Texts.Add(command.CommandText);
            return result;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Texts.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }

        public override InterceptionResult<object> ScalarExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result)
        {
            Texts.Add(command.CommandText);
            return result;
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result,
            CancellationToken cancellationToken = default)
        {
            Texts.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }

        public override InterceptionResult<int> NonQueryExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result)
        {
            Texts.Add(command.CommandText);
            return result;
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            Texts.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }
    }
}

public sealed class WriteParent
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Note { get; set; }
    public int Priority { get; set; }
    public List<WriteChild> Children { get; set; } = [];
}

public sealed class WriteChild
{
    public int Id { get; set; }
    public int ParentId { get; set; }
    public WriteParent Parent { get; set; } = null!;
    public string Label { get; set; } = string.Empty;
}

public sealed class CompositeWriteItem
{
    public int KeyA { get; set; }
    public int KeyB { get; set; }
    public string Name { get; set; } = string.Empty;
    public int? Token { get; set; }
}

public sealed class ExplicitGuidItem
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public sealed class ExplicitIntItem
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public sealed class LiveWriteContext : DbContext
{
    private readonly string _suffix;

    public LiveWriteContext(
        DbContextOptions<LiveWriteContext> options,
        string schema,
        KingbaseCompatibilityMode mode,
        string suffix)
        : base(options)
    {
        Schema = schema;
        Mode = mode;
        _suffix = suffix;
        ParentTable = "WP" + suffix;
        ChildTable = "WC" + suffix;
        CompositeTable = "WK" + suffix;
        GuidTable = "WG" + suffix;
        IntKeyTable = "WI" + suffix;
    }

    public DbSet<WriteParent> Parents => Set<WriteParent>();
    public DbSet<WriteChild> Children => Set<WriteChild>();
    public DbSet<CompositeWriteItem> CompositeItems => Set<CompositeWriteItem>();
    public DbSet<ExplicitGuidItem> GuidItems => Set<ExplicitGuidItem>();
    public DbSet<ExplicitIntItem> IntKeyItems => Set<ExplicitIntItem>();
    public string Schema { get; }
    public KingbaseCompatibilityMode Mode { get; }
    public string ParentTable { get; }
    public string ChildTable { get; }
    public string CompositeTable { get; }
    public string GuidTable { get; }
    public string IntKeyTable { get; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WriteParent>(entity =>
        {
            entity.ToTable(
                ParentTable,
                table => table.HasCheckConstraint(
                    "CKP" + _suffix,
                    $"{QuoteIdentifier("Priority")} >= 0"));
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Id).ValueGeneratedOnAdd();
            entity.Property(item => item.Name).HasMaxLength(100).IsRequired();
            entity.Property(item => item.Note).HasMaxLength(100);
            entity.Property(item => item.Priority).HasDefaultValue(0);
            entity.HasIndex(item => item.Name).IsUnique().HasDatabaseName("UXP" + _suffix);
        });
        modelBuilder.Entity<WriteChild>(entity =>
        {
            entity.ToTable(ChildTable);
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Id).ValueGeneratedOnAdd();
            entity.Property(item => item.Label).HasMaxLength(100).IsRequired();
            entity.HasIndex(item => new { item.ParentId, item.Label })
                .IsUnique()
                .HasDatabaseName("UXL" + _suffix);
            entity.HasOne(item => item.Parent)
                .WithMany(parent => parent.Children)
                .HasForeignKey(item => item.ParentId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<CompositeWriteItem>(entity =>
        {
            entity.ToTable(CompositeTable);
            entity.HasKey(item => new { item.KeyA, item.KeyB });
            entity.Property(item => item.KeyA).ValueGeneratedNever();
            entity.Property(item => item.KeyB).ValueGeneratedNever();
            entity.Property(item => item.Name).HasMaxLength(100).IsRequired();
            entity.Property(item => item.Token).ValueGeneratedNever().IsConcurrencyToken();
        });
        modelBuilder.Entity<ExplicitGuidItem>(entity =>
        {
            entity.ToTable(GuidTable);
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Id).ValueGeneratedNever();
            entity.Property(item => item.Name).HasMaxLength(100).IsRequired();
        });
        modelBuilder.Entity<ExplicitIntItem>(entity =>
        {
            entity.ToTable(IntKeyTable);
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Id).ValueGeneratedNever();
            entity.Property(item => item.Name).HasMaxLength(100).IsRequired();
        });
    }

    private string QuoteIdentifier(string identifier)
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

    public async Task CreateAsync()
    {
        if (!await Database.EnsureCreatedAsync())
        {
            throw new InvalidOperationException("EnsureCreated did not create the unique live-test tables.");
        }
    }

    public async Task CleanupAsync()
    {
        foreach (var table in new[] { ChildTable, ParentTable, CompositeTable, GuidTable, IntKeyTable })
        {
            var quoted = Mode switch
            {
                KingbaseCompatibilityMode.PostgreSql or KingbaseCompatibilityMode.Oracle =>
                    $"\"{Schema.Replace("\"", "\"\"")}\".\"{table.Replace("\"", "\"\"")}\"",
                KingbaseCompatibilityMode.MySql =>
                    $"`{Schema.Replace("`", "``")}`.`{table.Replace("`", "``")}`",
                KingbaseCompatibilityMode.SqlServer =>
                    $"[{Schema.Replace("]", "]]")}].[{table.Replace("]", "]]")}]",
                _ => throw new ArgumentOutOfRangeException()
            };
            try
            {
#pragma warning disable EF1003 // The table identifier is generated and provider-quoted; no user input is concatenated.
                await Database.ExecuteSqlRawAsync("DROP TABLE " + quoted);
#pragma warning restore EF1003
            }
            catch
            {
                // Cleanup is best-effort after an assertion; these unique tables belong only to this run.
            }
        }
    }
}

public sealed class LiveWriteModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime)
        => context is LiveWriteContext write
            ? (context.GetType(), write.ParentTable, write.ChildTable, write.CompositeTable, write.GuidTable, write.IntKeyTable, designTime)
            : (context.GetType(), designTime);
}
