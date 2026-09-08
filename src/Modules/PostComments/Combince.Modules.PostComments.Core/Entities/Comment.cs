using System;

namespace Combince.Modules.PostComments.Core.Entities;

public class Comment
{
    public Guid Id { get; private set; }
    public Guid PostId { get; private set; }
    public Guid UserId { get; private set; }
    public Guid? ParentCommentId { get; private set; }
    public string Content { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? UpdatedAt { get; private set; }
    public bool IsActive { get; private set; }
    public DateTime? DeletedAt { get; private set; }
    public int LikeCount { get; private set; }

    private Comment() { } 

    public Comment(Guid postId, Guid userId, string content, Guid? parentCommentId = null)
    {
        Id = Guid.NewGuid();
        PostId = postId;
        UserId = userId;
        Content = content;
        ParentCommentId = parentCommentId;
        CreatedAt = DateTime.UtcNow;
        IsActive = true;
        LikeCount = 0;
    }

    public bool UpdateContent(string newContent)
    {
        if (string.IsNullOrWhiteSpace(newContent))
        {
            return false;
        }

        Content = newContent;
        UpdatedAt = DateTime.UtcNow;

        return true;
    }

    public void IncrementLikeCount()
    {
        LikeCount++;
    }

    public void DecrementLikeCount()
    {
        if (LikeCount > 0)
        {
            LikeCount--;
        }
    }

    public void SoftDelete()
    {
        IsActive = false;
        DeletedAt = DateTime.UtcNow;
    }
}