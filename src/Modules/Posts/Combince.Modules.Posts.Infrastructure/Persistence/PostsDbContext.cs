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

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.AddOutboxAndInbox("posts");
        modelBuilder.HasDefaultSchema("posts");

        modelBuilder.Entity<Post>(entity =>
        {
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Tags)
                .HasConversion(
                    v => System.Text.Json.JsonSerializer.Serialize(v, System.Text.Json.JsonSerializerOptions.Default),
                    v => System.Text.Json.JsonSerializer.Deserialize<List<string>>(v, System.Text.Json.JsonSerializerOptions.Default) ?? new List<string>())
                .Metadata.SetValueComparer(new Microsoft.EntityFrameworkCore.ChangeTracking.ValueComparer<List<string>>(
                    (a, b) => (a ?? new()).SequenceEqual(b ?? new()),
                    v => v.Aggregate(0, (h, s) => HashCode.Combine(h, s.GetHashCode())),
                    v => v.ToList()));

            entity.Property(e => e.Description).HasMaxLength(2200);
            entity.Property(e => e.MediaUrl).HasMaxLength(512);
            entity.Property(e => e.ThumbnailUrl).HasMaxLength(512);
            entity.Property(e => e.PlaceholderColor).HasMaxLength(9);

            // Feed sorguları: aktif postlar, en yeni önce (+ kitle filtresi, + profil sayfası)
            entity.HasIndex(e => new { e.IsActive, e.CreatedAt }).HasDatabaseName("IX_Posts_Feed");
            entity.HasIndex(e => new { e.IsActive, e.Audience, e.CreatedAt }).HasDatabaseName("IX_Posts_Feed_Audience");
            entity.HasIndex(e => new { e.UserId, e.IsActive, e.CreatedAt }).HasDatabaseName("IX_Posts_Author");

            entity.HasQueryFilter(e => e.IsActive);
        });

        base.OnModelCreating(modelBuilder);
    }
}
