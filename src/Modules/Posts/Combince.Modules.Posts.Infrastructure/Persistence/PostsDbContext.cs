using Combince.Shared.Core.Messaging;
using Combince.Shared.Messaging;
using Combince.Modules.Posts.Core.Abstractions;
using Combince.Modules.Posts.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Posts.Infrastructure.Persistence;

public class PostsDbContext : DbContext, IPostsDbContext
{
    public PostsDbContext(DbContextOptions<PostsDbContext> options) : base(options) { }

    public DbSet<Post> Posts => Set<Post>();
    public DbSet<PostTag> PostTags => Set<PostTag>();
    public DbSet<WeeklyThemeResult> ThemeResults => Set<WeeklyThemeResult>();
    public DbSet<PostReport> PostReports => Set<PostReport>();

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        await PostTagIndexSync.ApplyAsync(this, cancellationToken);
        return await base.SaveChangesAsync(cancellationToken);
    }

    public override int SaveChanges()
    {
        PostTagIndexSync.ApplyAsync(this, CancellationToken.None).GetAwaiter().GetResult();
        return base.SaveChanges();
    }

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.AddOutboxAndInbox("posts");
        modelBuilder.HasDefaultSchema("posts");

        modelBuilder.Entity<Post>(entity =>
        {
            entity.HasKey(e => e.Id);

            // Etiketler gösterim için JSON dizi olarak saklanır; arama/filtre/gündem PostTags dizininden yapılır.
            entity.PrimitiveCollection(e => e.Tags);

            entity.Property(e => e.Description).HasMaxLength(2200);
            entity.Property(e => e.MediaUrl).HasMaxLength(512);
            entity.Property(e => e.ThumbnailUrl).HasMaxLength(512);
            entity.Property(e => e.PlaceholderColor).HasMaxLength(9);

            // Feed sorguları: aktif postlar, en yeni önce (+ kitle filtresi, + profil sayfası)
            entity.HasIndex(e => new { e.IsActive, e.CreatedAt }).HasDatabaseName("IX_Posts_Feed");
            entity.HasIndex(e => new { e.IsActive, e.Audience, e.CreatedAt }).HasDatabaseName("IX_Posts_Feed_Audience");
            entity.HasIndex(e => new { e.UserId, e.IsActive, e.CreatedAt }).HasDatabaseName("IX_Posts_Author");

            // Silinen ve şikayetle gizlenen gönderiler hiçbir sorguda görünmez; moderasyon IgnoreQueryFilters ile bakar
            entity.HasQueryFilter(e => e.IsActive && !e.IsHidden);
        });

        modelBuilder.Entity<PostReport>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Note).HasMaxLength(500);
            // Aynı kişi aynı gönderiyi bir kez şikayet eder (eşzamanlı çift istek de veritabanında elenir)
            entity.HasIndex(e => new { e.PostId, e.ReporterId }).IsUnique().HasDatabaseName("UX_PostReports_PostReporter");
            // İnceleme listesi: bekleyen şikayetler
            entity.HasIndex(e => new { e.ResolvedAt, e.PostId }).HasDatabaseName("IX_PostReports_Pending");
            entity.HasOne<Post>().WithMany().HasForeignKey(e => e.PostId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PostTag>(entity =>
        {
            // PK (Tag, PostId): etiket akışı "WHERE Tag = @t" doğrudan küme indeksinden okunur; aynı etiket bir gönderide iki kez olamaz.
            entity.HasKey(e => new { e.Tag, e.PostId });
            entity.Property(e => e.Tag).HasMaxLength(30);
            // Gündem: son 7 günün satırları (Tag ve Audience indeksin içinde, tabloya dönmeden sayılır)
            entity.HasIndex(e => e.CreatedAt).IncludeProperties(e => new { e.Tag, e.Audience }).HasDatabaseName("IX_PostTags_Recent");
            // Gönderi değişince/silinince satırlarını bulmak için
            entity.HasIndex(e => e.PostId).HasDatabaseName("IX_PostTags_Post");
            entity.HasOne<Post>().WithMany().HasForeignKey(e => e.PostId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<WeeklyThemeResult>(entity =>
        {
            // Haftada tek satır: PK aynı haftanın iki kez kapanmasını (çift rozet) veritabanı seviyesinde engeller
            entity.HasKey(e => e.WeekStart);
            entity.Property(e => e.Tag).HasMaxLength(30);
            entity.Property(e => e.WinnerThumbnailUrl).HasMaxLength(512);
            // Profil rozetleri: kullanıcının kazandığı haftalar, en yeni önce
            entity.HasIndex(e => new { e.WinnerUserId, e.WeekStart }).HasDatabaseName("IX_ThemeResults_Winner");
        });

        base.OnModelCreating(modelBuilder);
    }
}
