using Combince.Modules.Posts.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Combince.Modules.Posts.Infrastructure.Persistence;

/// <summary>
/// SaveChanges öncesi çalışır: izlenen Post değişikliklerini PostTags dizinine yansıtır.
/// - Yeni gönderi: her etiket için satır.
/// - Etiket değişti: eklenen etiketler için satır eklenir, çıkarılanların satırı silinir.
/// - Kitle değişti: satırların Audience kopyası güncellenir.
/// - Silindi (IsActive=false) ya da şikayetle gizlendi: tüm satırlar silinir (geri açılınca yeniden eklenir); bu yüzden sayılar sadece aktif gönderileri gösterir.
/// Hepsi gönderi değişikliğiyle aynı SaveChanges'te, yani aynı transaction'da yazılır.
/// </summary>
internal static class PostTagIndexSync
{
    public static async Task ApplyAsync(PostsDbContext db, CancellationToken ct)
    {
        var changed = db.ChangeTracker.Entries<Post>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified)
            .ToList();
        if (changed.Count == 0) return;

        var modifiedIds = changed.Where(e => e.State == EntityState.Modified).Select(e => e.Entity.Id).ToList();
        var existing = modifiedIds.Count == 0
            ? new List<PostTag>()
            : await db.PostTags.Where(t => modifiedIds.Contains(t.PostId)).ToListAsync(ct);
        var byPost = existing.GroupBy(t => t.PostId).ToDictionary(g => g.Key, g => g.ToList());

        foreach (var entry in changed)
        {
            var post = entry.Entity;
            var current = byPost.GetValueOrDefault(post.Id) ?? new List<PostTag>();
            var wanted = post.IsActive && !post.IsHidden ? post.Tags.Distinct().ToHashSet() : new HashSet<string>();

            foreach (var row in current)
            {
                if (!wanted.Contains(row.Tag)) db.PostTags.Remove(row);
                else if (row.Audience != post.Audience) row.SetAudience(post.Audience);
            }

            var have = current.Select(r => r.Tag).ToHashSet();
            foreach (var tag in wanted.Where(t => !have.Contains(t)))
                db.PostTags.Add(new PostTag(tag, post.Id, post.CreatedAt, post.Audience));
        }
    }
}
