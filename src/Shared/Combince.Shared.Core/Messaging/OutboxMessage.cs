using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace Combince.Shared.Core.Messaging;

// ─────────────────────────────────────────────────────────────────────────────
// TRANSACTIONAL OUTBOX
// Büyük sosyal ağların (Instagram, X, LinkedIn) etkileşim altyapısındaki temel kural:
// "Veriyi yaz" ile "olayı yayınla" AYNI transaction'da olmalı. Aksi halde kayıt
// yazılıp sunucu çöktüğünde olay kaybolur (sayaç, bildirim, puan güncellenmez) ya da
// olay yayınlanıp kayıt geri alınır (olmayan bir beğeni için bildirim gider).
//
// Çözüm: Olay, mesaj kuyruğuna değil modülün kendi veritabanındaki OutboxMessages
// tablosuna, iş verisiyle aynı SaveChanges içinde yazılır. Arka plandaki
// OutboxProcessor bu satırları okuyup mesaj kuyruğuna (MassTransit) iletir.
// Böylece olay "en az bir kez" teslim edilir; tüketiciler InboxMessage ile tekrarları eler.
// ─────────────────────────────────────────────────────────────────────────────

public sealed class OutboxMessage
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public Guid Id { get; private set; }
    /// <summary>"Namespace.TypeName, AssemblyName" (sürüm bilgisi olmadan, deploy'lar arası güvenli).</summary>
    public string Type { get; private set; } = string.Empty;
    public string Content { get; private set; } = string.Empty;
    public DateTime OccurredAt { get; private set; }
    public DateTime? ProcessedAt { get; set; }
    public int Attempts { get; set; }
    public string? Error { get; set; }

    private OutboxMessage() { }

    public static OutboxMessage From(object integrationEvent)
    {
        var type = integrationEvent.GetType();
        return new OutboxMessage
        {
            Id = Guid.NewGuid(),
            Type = $"{type.FullName}, {type.Assembly.GetName().Name}",
            Content = JsonSerializer.Serialize(integrationEvent, type, JsonOptions),
            OccurredAt = DateTime.UtcNow
        };
    }

    public object? Deserialize(out Type? type)
    {
        type = System.Type.GetType(Type, throwOnError: false);
        return type == null ? null : JsonSerializer.Deserialize(Content, type, JsonOptions);
    }
}

/// <summary>Bir tüketicinin bir mesajı işlediğini kaydeder. (MessageId, Consumer) birincil anahtar: aynı mesaj ikinci kez işlenmez.</summary>
public sealed class InboxMessage
{
    public Guid MessageId { get; private set; }
    public string Consumer { get; private set; } = string.Empty;
    public DateTime ProcessedAt { get; private set; }

    private InboxMessage() { }

    public InboxMessage(Guid messageId, string consumer)
    {
        MessageId = messageId;
        Consumer = consumer;
        ProcessedAt = DateTime.UtcNow;
    }
}

/// <summary>Olay yayınlayan her modül DbContext'i bunu uygular.</summary>
public interface IHasOutbox
{
    DbSet<OutboxMessage> OutboxMessages { get; }
}

public static class OutboxExtensions
{
    /// <summary>
    /// Olayı outbox'a ekler. Olay, bir sonraki SaveChanges ile iş verisiyle birlikte (atomik) kaydedilir
    /// ve kayıt başarılı olursa arka planda yayınlanır. SaveChanges başarısız olursa olay da yok olur.
    /// </summary>
    public static void AddIntegrationEvent(this IHasOutbox context, object integrationEvent) =>
        context.OutboxMessages.Add(OutboxMessage.From(integrationEvent));
}
