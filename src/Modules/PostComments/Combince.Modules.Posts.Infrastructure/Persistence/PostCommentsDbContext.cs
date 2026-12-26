using Combince.Shared.Core.Messaging;
using Combince.Shared.Messaging;
using System.Threading;
using System.Threading.Tasks;
using Combince.Modules.PostComments.Core.Abstractions;
using Combince.Modules.PostComments.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.PostComments.Infrastructure.Persistence;

public class PostCommentsDbContext : DbContext, IPostCommentsDbContext
{
    public PostCommentsDbContext(DbContextOptions<PostCommentsDbContext> options) : base(options)
    {
    }

    public DbSet<Comment> Comments => Set<Comment>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<CommentLike> CommentLikes => Set<CommentLike>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.AddOutboxAndInbox("comments");
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Comment>(builder =>
        {
            builder.ToTable("Comments", "comments");

            builder.HasKey(c => c.Id);

            builder.Property(c => c.Content)
                .IsRequired()
                .HasMaxLength(500);

            builder.Property(c => c.PostId)
                .IsRequired();

            builder.Property(c => c.UserId)
                .IsRequired();

            builder.Property(c => c.ParentCommentId);

            builder.Property(c => c.CreatedAt)
                .IsRequired();

            builder.Property(c => c.UpdatedAt);

            builder.Property(c => c.IsActive)
                .IsRequired();

            builder.Property(c => c.DeletedAt);

            builder.Property(c => c.LikeCount)
                .HasDefaultValue(0);

            builder.HasIndex(c => c.ParentCommentId);
            builder.HasIndex(c => new { c.PostId, c.ParentCommentId, c.IsActive, c.CreatedAt }).HasDatabaseName("IX_Comments_Post_Listing");

            builder.HasOne<Comment>()
                .WithMany()
                .HasForeignKey(c => c.ParentCommentId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasQueryFilter(c => c.IsActive);
        });

        modelBuilder.Entity<CommentLike>(builder =>
        {
            builder.ToTable("CommentLikes", "comments");

            builder.HasKey(l => l.Id);

            builder.Property(l => l.CommentId)
                .IsRequired();

            builder.Property(l => l.UserId)
                .IsRequired();

            builder.Property(l => l.CreatedAt)
                .IsRequired();

            builder.Property(l => l.IsActive)
                .IsRequired();

            builder.Property(l => l.DeletedAt);

            builder.HasIndex(l => new { l.CommentId, l.UserId })
                .IsUnique();

            builder.HasOne<Comment>()
                .WithMany()
                .HasForeignKey(l => l.CommentId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasQueryFilter(l => l.IsActive);
        });
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        return base.SaveChangesAsync(cancellationToken);
    }
}

