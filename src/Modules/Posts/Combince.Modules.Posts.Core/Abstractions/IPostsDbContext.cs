using Combince.Shared.Core.Messaging;
using Combince.Modules.Posts.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Posts.Core.Abstractions;

public interface IPostsDbContext : IHasOutbox
{
    DbSet<Post> Posts { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}