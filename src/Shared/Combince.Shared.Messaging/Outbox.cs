using Combince.Shared.Core.Messaging;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Combince.Shared.Messaging;

public static class OutboxModelBuilderExtensions
{
    /// <summary>Modülün şemasında OutboxMessages ve InboxMessages tablolarını tanımlar.</summary>
    public static ModelBuilder AddOutboxAndInbox(this ModelBuilder modelBuilder, string schema)
    {
        modelBuilder.Entity<OutboxMessage>(b =>
        {
            b.ToTable("OutboxMessages", schema);
            b.HasKey(x => x.Id);
            b.Property(x => x.Type).HasMaxLength(400).IsRequired();
            b.Property(x => x.Content).IsRequired();
            b.Property(x => x.Error).HasMaxLength(2000);
            // Dağıtıcı sadece bekleyen satırları okur: filtreli indeks tabloyu büyüse de sorguyu sabit tutar
            b.HasIndex(x => x.OccurredAt).HasFilter("[ProcessedAt] IS NULL").HasDatabaseName("IX_OutboxMessages_Pending");
        });

        modelBuilder.Entity<InboxMessage>(b =>
        {
            b.ToTable("InboxMessages", schema);
            b.HasKey(x => new { x.MessageId, x.Consumer });
            b.Property(x => x.Consumer).HasMaxLength(200);
        });

        return modelBuilder;
    }
}

public class OutboxOptions
{
    /// <summary>Sinyal gelmezse bekleyen mesajlar için yoklama aralığı.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(2);
    public int BatchSize { get; set; } = 100;
    /// <summary>Bu kadar denemeden sonra mesaj "zehirli" kabul edilir, bir daha denenmez (Error alanında sebebi durur).</summary>
    public int MaxAttempts { get; set; } = 10;
    /// <summary>İşlenmiş outbox/inbox satırları bu süreden sonra silinir.</summary>
    public TimeSpan Retention { get; set; } = TimeSpan.FromDays(7);
}

/// <summary>Outbox'a yeni mesaj yazıldığında dağıtıcıları anında uyandırır (yoklama gecikmesi olmadan, ms seviyesinde teslim).</summary>
public sealed class OutboxSignal
{
    private readonly object _gate = new();
    private TaskCompletionSource _tcs = NewTcs();

    private static TaskCompletionSource NewTcs() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Notify()
    {
        lock (_gate) _tcs.TrySetResult();
    }

    public async Task WaitAsync(TimeSpan timeout, CancellationToken ct)
    {
        Task wait;
        lock (_gate)
        {
            if (_tcs.Task.IsCompleted) _tcs = NewTcs();
            wait = _tcs.Task;
        }
        await Task.WhenAny(wait, Task.Delay(timeout, ct));
    }
}

/// <summary>SaveChanges outbox'a satır eklediyse kayıt bittikten hemen sonra dağıtıcıyı uyandırır.</summary>
public sealed class OutboxSaveChangesInterceptor : SaveChangesInterceptor
{
    private readonly OutboxSignal _signal;
    public OutboxSaveChangesInterceptor(OutboxSignal signal) => _signal = signal;

    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        Signal(eventData.Context);
        return base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        Signal(eventData.Context);
        return base.SavedChanges(eventData, result);
    }

    private void Signal(DbContext? context)
    {
        if (context == null) return;
        // Kullanıcı transaction'ı açıksa satırlar commit'ten sonra görünür; dağıtıcı yine de kısa süre içinde yoklar
        if (context.ChangeTracker.Entries<OutboxMessage>().Any(e => e.Entity.ProcessedAt == null))
            _signal.Notify();
    }
}

/// <summary>
/// Bir modülün outbox tablosunu mesaj kuyruğuna boşaltır.
/// Birden fazla API örneği çalışırken aynı satırı iki örneğin almaması için UPDLOCK/READPAST ile satır kilitlenir.
/// </summary>
public sealed class OutboxProcessor<TContext> : BackgroundService where TContext : DbContext, IHasOutbox
{
    private readonly IServiceScopeFactory _scopes;
    private readonly IBus _bus;
    private readonly OutboxSignal _signal;
    private readonly OutboxOptions _options;
    private readonly ILogger<OutboxProcessor<TContext>> _logger;
    private DateTime _lastCleanup = DateTime.MinValue;

    public OutboxProcessor(IServiceScopeFactory scopes, IBus bus, OutboxSignal signal, IOptions<OutboxOptions> options,
        ILogger<OutboxProcessor<TContext>> logger)
    {
        _scopes = scopes;
        _bus = bus;
        _signal = signal;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // Dolu batch geldiyse beklemeden devam et
                while (await ProcessBatchAsync(stoppingToken) == _options.BatchSize) { }
                await CleanupAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // Veritabanı geçici olarak yoksa (ör. migration öncesi) servis ölmesin, sonra tekrar dener
                _logger.LogWarning(ex, "Outbox dağıtımı başarısız ({Context}), tekrar denenecek", typeof(TContext).Name);
            }

            try { await _signal.WaitAsync(_options.PollInterval, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    /// <returns>İşlenen mesaj sayısı.</returns>
    public async Task<int> ProcessBatchAsync(CancellationToken ct)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();

        var table = OutboxTable(db);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var messages = await db.OutboxMessages
            .FromSqlRaw($"SELECT TOP ({_options.BatchSize}) * FROM {table} WITH (UPDLOCK, READPAST, ROWLOCK) " +
                        $"WHERE [ProcessedAt] IS NULL AND [Attempts] < {_options.MaxAttempts} ORDER BY [OccurredAt]")
            .ToListAsync(ct);

        if (messages.Count == 0)
        {
            await tx.CommitAsync(ct);
            return 0;
        }

        foreach (var message in messages)
        {
            try
            {
                var payload = message.Deserialize(out var type);
                if (payload == null || type == null)
                {
                    message.Attempts = _options.MaxAttempts;
                    message.Error = $"Bilinmeyen olay tipi: {message.Type}";
                    _logger.LogError("Outbox mesajı {Id} çözülemedi: {Type}", message.Id, message.Type);
                    continue;
                }

                // MessageId = outbox satır Id'si: tekrar yayınlansa bile tüketicinin inbox'ı aynı mesaj olarak tanır
                var id = message.Id;
                await _bus.Publish(payload, type, Pipe.Execute<PublishContext>(ctx => ctx.MessageId = id), ct);
                message.ProcessedAt = DateTime.UtcNow;
                message.Error = null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                message.Attempts++;
                message.Error = ex.Message.Length > 2000 ? ex.Message[..2000] : ex.Message;
                _logger.LogWarning(ex, "Outbox mesajı {Id} yayınlanamadı (deneme {Attempt})", message.Id, message.Attempts);
            }
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return messages.Count;
    }

    private async Task CleanupAsync(CancellationToken ct)
    {
        if (DateTime.UtcNow - _lastCleanup < TimeSpan.FromHours(1)) return;
        _lastCleanup = DateTime.UtcNow;

        await using var scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();
        var threshold = DateTime.UtcNow - _options.Retention;
        await db.OutboxMessages.Where(m => m.ProcessedAt != null && m.ProcessedAt < threshold).ExecuteDeleteAsync(ct);
        await db.Set<InboxMessage>().Where(m => m.ProcessedAt < threshold).ExecuteDeleteAsync(ct);
    }

    private static string OutboxTable(DbContext db)
    {
        var entity = db.Model.FindEntityType(typeof(OutboxMessage))!;
        var schema = entity.GetSchema();
        var name = entity.GetTableName();
        return schema == null ? $"[{name}]" : $"[{schema}].[{name}]";
    }
}

/// <summary>
/// Tüketicileri "tam olarak bir kez etkili" yapar. Mesaj kuyruğu en az bir kez teslim eder (yeniden deneme,
/// outbox'ın tekrar yayınlaması); bu koruma olmadan bir takip iki kez sayılır, bir bildirim iki kez gider.
/// İş ve inbox kaydı aynı transaction'da yazılır: ya ikisi birden olur ya hiçbiri.
/// </summary>
public static class Inbox
{
    public static async Task ProcessOnceAsync<TMessage>(DbContext db, ConsumeContext<TMessage> context, object consumer,
        Func<CancellationToken, Task> work) where TMessage : class
    {
        var ct = context.CancellationToken;
        var messageId = context.MessageId;
        if (messageId == null)
        {
            // Outbox dışından (ör. test) yayınlanmış, kimliksiz mesaj: tekrar koruması yapılamaz, yine de tek transaction'da işle
            await using var plain = await db.Database.BeginTransactionAsync(ct);
            await work(ct);
            await db.SaveChangesAsync(ct);
            await plain.CommitAsync(ct);
            return;
        }

        var name = consumer.GetType().FullName!;
        if (name.Length > 200) name = name[^200..];

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (await db.Set<InboxMessage>().AnyAsync(m => m.MessageId == messageId.Value && m.Consumer == name, ct))
            return;

        await work(ct);
        db.Set<InboxMessage>().Add(new InboxMessage(messageId.Value, name));
        // Eşzamanlı iki teslimden ikincisi burada PK ihlaliyle düşer, transaction geri alınır, yeniden denemede yukarıdaki kontrol onu eler
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
}

/// <summary>
/// Aynı kaynağı hesaplayan tüketicileri sıraya sokar (SQL Server sp_getapplock, transaction'a bağlı).
/// Örnek: bir kullanıcının iki kombinine aynı anda oy gelirse iki tüketici profil skorunu paralel hesaplar;
/// biri diğerinin henüz yazılmamış değerini görmez ve daha geç damgalı ama eksik bir skor yayınlar.
/// Kilit, ikincinin birincinin commit'ini beklemesini sağlar. Kilit transaction bitince kendiliğinden bırakılır.
/// </summary>
public static class ResourceLock
{
    public static async Task AcquireAsync(DbContext db, string resource, CancellationToken ct, int timeoutMs = 15000)
    {
        if (db.Database.CurrentTransaction == null)
            throw new InvalidOperationException("ResourceLock bir transaction içinde alınmalı.");
        if (resource.Length > 255) resource = resource[..255];

        var result = new Microsoft.Data.SqlClient.SqlParameter("@result", System.Data.SqlDbType.Int) { Direction = System.Data.ParameterDirection.Output };
        await db.Database.ExecuteSqlRawAsync(
            "EXEC @result = sp_getapplock @Resource = @resource, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = @timeout",
            new object[]
            {
                result,
                new Microsoft.Data.SqlClient.SqlParameter("@resource", resource),
                new Microsoft.Data.SqlClient.SqlParameter("@timeout", timeoutMs)
            }, ct);
        if (result.Value is int code && code < 0)
            throw new TimeoutException($"'{resource}' kilidi alınamadı (kod {code}); mesaj yeniden denenecek.");
    }
}

public static class MessagingServiceCollectionExtensions
{
    /// <summary>
    /// Modülün DbContext'ini SQL Server, outbox sinyali ve outbox dağıtıcısıyla birlikte kaydeder.
    /// </summary>
    public static IServiceCollection AddModuleDbContext<TContext>(this IServiceCollection services, string? connectionString)
        where TContext : DbContext, IHasOutbox
    {
        services.AddOutboxCore();
        services.AddDbContext<TContext>((sp, options) =>
            options.UseSqlServer(connectionString)
                   .AddInterceptors(sp.GetRequiredService<OutboxSaveChangesInterceptor>()));
        services.AddHostedService<OutboxProcessor<TContext>>();
        return services;
    }

    public static IServiceCollection AddOutboxCore(this IServiceCollection services)
    {
        services.AddOptions<OutboxOptions>();
        services.TryAddSingleton<OutboxSignal>();
        services.TryAddSingleton<OutboxSaveChangesInterceptor>();
        return services;
    }
}
