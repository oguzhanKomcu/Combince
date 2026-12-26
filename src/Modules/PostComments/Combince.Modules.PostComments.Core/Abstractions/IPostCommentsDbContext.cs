using Combince.Shared.Core.Messaging;
using System.Threading;
using System.Threading.Tasks;
using Combince.Modules.PostComments.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.PostComments.Core.Abstractions;

public interface IPostCommentsDbContext : IHasOutbox
{
    DbSet<Comment> Comments { get; }
    DbSet<CommentLike> CommentLikes { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}