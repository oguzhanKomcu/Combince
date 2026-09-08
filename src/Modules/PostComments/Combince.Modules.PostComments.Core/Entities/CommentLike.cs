using System;

namespace Combince.Modules.PostComments.Core.Entities;

public class CommentLike
{
    public Guid Id { get; private set; }
    public Guid CommentId { get; private set; }
    public Guid UserId { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public bool IsActive { get; private set; }
    public DateTime? DeletedAt { get; private set; }

    private CommentLike() { }

    public CommentLike(Guid commentId, Guid userId)
    {
        Id = Guid.NewGuid();
        CommentId = commentId;
        UserId = userId;
        CreatedAt = DateTime.UtcNow;
        IsActive = true;
    }

    public void SoftDelete()
    {
        IsActive = false;
        DeletedAt = DateTime.UtcNow;
    }

    public void Reactivate()
    {
        IsActive = true;
        DeletedAt = null;
    }
}
