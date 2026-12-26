using Combince.Shared.Core.Messaging;
using Combince.Modules.Social.Core.Entities;
using Microsoft.EntityFrameworkCore;
using System.Threading;
using System.Threading.Tasks;

namespace Combince.Modules.Social.Core.Abstractions;

public interface ISocialDbContext : IHasOutbox
{
    DbSet<Follow> Follows { get; }
    DbSet<SocialUser> SocialUsers  { get; }
    DbSet<SavedPost> SavedPosts  { get; }
    DbSet<Notification> Notifications { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}