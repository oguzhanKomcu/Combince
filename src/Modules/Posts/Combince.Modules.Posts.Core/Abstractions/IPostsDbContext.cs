using Combince.Shared.Core.Messaging;
using Combince.Modules.Posts.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Posts.Core.Abstractions;

public interface IPostsDbContext : IHasOutbox
{
    DbSet<Post> Posts { get; }
    /// <summary>Hashtag dizini (salt okunur kullanın; PostsDbContext kendisi eşitler).</summary>
    DbSet<PostTag> PostTags { get; }
    /// <summary>Biten haftalık temaların sonuçları (kazanan = rozet).</summary>
    DbSet<WeeklyThemeResult> ThemeResults { get; }
    /// <summary>Kullanıcı şikayetleri (moderasyon).</summary>
    DbSet<PostReport> PostReports { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}