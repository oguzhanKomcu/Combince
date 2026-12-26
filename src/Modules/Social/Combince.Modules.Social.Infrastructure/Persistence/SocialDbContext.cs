using Combince.Shared.Core.Messaging;
using Combince.Shared.Messaging;
using Combince.Modules.Social.Core.Abstractions;
using Combince.Modules.Social.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Social.Infrastructure.Persistence;

public class SocialDbContext : DbContext, ISocialDbContext
{
    public SocialDbContext(DbContextOptions<SocialDbContext> options) : base(options) { }

    public DbSet<Follow> Follows => Set<Follow>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<SavedPost> SavedPosts => Set<SavedPost>();
    public DbSet<SocialUser> SocialUsers => Set<SocialUser>();
    public DbSet<Notification> Notifications => Set<Notification>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.AddOutboxAndInbox("social");
        modelBuilder.HasDefaultSchema("social");

        modelBuilder.Entity<Follow>(builder =>
        {
            builder.ToTable("Follows");
            builder.HasKey(f => f.Id);
            builder.HasIndex(f => new { f.FollowerId, f.FollowingId }).IsUnique();
            builder.Property(f => f.FollowerId).IsRequired();
            builder.Property(f => f.FollowingId).IsRequired();
            builder.Property(f => f.CreatedAt).IsRequired();
        });

        modelBuilder.Entity<SavedPost>(builder =>
        {
            builder.ToTable("SavedPosts");
            builder.HasKey(s => s.Id);

            builder.HasIndex(s => new { s.UserId, s.PostId }).IsUnique();

            builder.Property(s => s.UserId).IsRequired();
            builder.Property(s => s.PostId).IsRequired();
            builder.Property(s => s.SavedAt).IsRequired();

            builder.HasQueryFilter(s => s.IsActive);
        });

        modelBuilder.Entity<SocialUser>(builder =>
        {
            builder.ToTable("SocialUsers");
            builder.HasKey(u => u.UserId);
            builder.Property(u => u.Username).IsRequired().HasMaxLength(50);
            builder.Property(u => u.ProfilePictureUrl).HasMaxLength(500);
        });

        modelBuilder.Entity<Notification>(builder =>
        {
            builder.ToTable("Notifications");
            builder.HasKey(n => n.Id);
            builder.Property(n => n.Type).HasConversion<byte>();
            builder.Property(n => n.Preview).HasMaxLength(100);
            // Kural 2: aynı kişi + aynı hedef + aynı tür = tek bildirim
            builder.HasIndex(n => new { n.RecipientId, n.ActorId, n.Type, n.TargetId }).IsUnique().HasDatabaseName("UX_Notifications_Dedup");
            // Bildirim listesi (en yeni önce) ve okunmamış sayısı
            builder.HasIndex(n => new { n.RecipientId, n.CreatedAt }).HasDatabaseName("IX_Notifications_Inbox");
            builder.HasIndex(n => n.RecipientId).HasFilter("[ReadAt] IS NULL").HasDatabaseName("IX_Notifications_Unread");
            builder.HasIndex(n => n.CommentId).HasFilter("[CommentId] IS NOT NULL");
            builder.HasIndex(n => n.PostId).HasFilter("[PostId] IS NOT NULL");
        });

        base.OnModelCreating(modelBuilder);
    }
}