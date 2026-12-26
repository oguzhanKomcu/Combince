using System;

namespace Combince.Modules.Ratings.Core.Entities;

public class PostRating
{
    public Guid Id { get; private set; }
    public Guid PostId { get; private set; }
    public Guid UserId { get; private set; }
    public double Score { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? UpdatedAt { get; private set; }
    public bool IsActive { get; private set; }
    public DateTime? DeletedAt { get; private set; }

    private PostRating() { }

    public PostRating(Guid postId, Guid userId, double score)
    {
        Id = Guid.NewGuid();
        PostId = postId;
        UserId = userId;
        Score = score;
        CreatedAt = DateTime.UtcNow;
        IsActive = true;
    }

    public void UpdateScore(double newScore)
    {
        Score = newScore;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Daha önce geri çekilmiş bir oyu yeni puanla tekrar aktifleştirir (unique index çakışmasını önler).</summary>
    public void Reactivate(double newScore)
    {
        IsActive = true;
        DeletedAt = null;
        UpdateScore(newScore);
    }

    public void SoftDelete()
    {
        IsActive = false;
        DeletedAt = DateTime.UtcNow;
    }
}
