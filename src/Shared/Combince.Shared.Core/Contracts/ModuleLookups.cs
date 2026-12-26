namespace Combince.Shared.Core.Contracts;

// Modüller arası senkron okuma sözleşmeleri.
// Her modül kendi verisi için bir lookup uygular, diğer modüller sadece bu arayüzleri bilir.
// Bu sayede modüller birbirinin DbContext'ine doğrudan erişmez.

/// <summary>Posts modülü uygular: postun aktif olup olmadığını ve sahibini döner.</summary>
public interface IPostLookup
{
    /// <returns>Post aktifse sahibinin Id'si, yoksa null.</returns>
    Task<Guid?> GetActivePostOwnerAsync(Guid postId, CancellationToken cancellationToken = default);

    /// <summary>Kullanıcının aktif (silinmemiş) postlarının Id'leri.</summary>
    Task<IReadOnlyList<Guid>> GetActivePostIdsByUserAsync(Guid userId, CancellationToken cancellationToken = default);
}

public record UserSummary(Guid UserId, string Username, string? FullName, string? ProfilePictureUrl);

/// <summary>Users modülü uygular: feed/yorum listelerinde yazar bilgisini tek sorguda getirir.</summary>
public interface IUserSummaryLookup
{
    Task<IReadOnlyDictionary<Guid, UserSummary>> GetSummariesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default);
}

/// <summary>Ratings modülü uygular: kullanıcının verdiği puanları toplu getirir.</summary>
public interface IUserRatingLookup
{
    Task<IReadOnlyDictionary<Guid, double>> GetUserScoresAsync(Guid userId, IReadOnlyCollection<Guid> postIds, CancellationToken cancellationToken = default);

    /// <summary>Bu postlara puan vermiş farklı kişi sayısı (bir kişi birden çok posta puan verse de bir kez sayılır).</summary>
    Task<int> CountDistinctRatersAsync(IReadOnlyCollection<Guid> postIds, CancellationToken cancellationToken = default);
}

/// <summary>Social modülü uygular: kullanıcının kaydettiği postları toplu getirir.</summary>
public interface ISavedPostLookup
{
    Task<IReadOnlySet<Guid>> GetSavedPostIdsAsync(Guid userId, IReadOnlyCollection<Guid> postIds, CancellationToken cancellationToken = default);
}

/// <summary>PostComments modülü uygular: postların aktif yorum sayılarını toplu getirir.</summary>
public interface ICommentCountLookup
{
    Task<IReadOnlyDictionary<Guid, int>> GetCommentCountsAsync(IReadOnlyCollection<Guid> postIds, CancellationToken cancellationToken = default);
}
