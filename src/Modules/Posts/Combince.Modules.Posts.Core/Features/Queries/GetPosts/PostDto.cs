using Combince.Modules.Posts.Core.Common;
using Combince.Modules.Posts.Core.Entities;
using MediatR;

namespace Combince.Modules.Posts.Core.Features.Queries.GetPosts;

/// <summary>
/// Feed kartını çizmek için gereken HER ŞEY tek nesnede: istemci post başına ek istek atmaz (N+1 yok).
/// Width/Height ile istemci görsel inmeden yer ayırır (zıplama yok), PlaceholderColor ile anında renkli kutu çizer.
/// </summary>
public record PostDto(
    Guid Id,
    Guid UserId,
    string Description,
    string MediaUrl,
    string ThumbnailUrl,
    bool IsVideo,
    List<string> Tags,
    double AverageRating,
    int TotalVotes,
    DateTime CreatedAt)
{
    public int Width { get; init; }
    public int Height { get; init; }
    public string? PlaceholderColor { get; init; }
    public double? DurationSeconds { get; init; }
    public PostAudience Audience { get; init; }
    public string? Username { get; init; }
    public string? FullName { get; init; }
    public string? UserAvatarUrl { get; init; }
    public int CommentsCount { get; init; }
    /// <summary>Giriş yapan kullanıcının bu posta verdiği puan (yoksa null).</summary>
    public double? MyRating { get; init; }
    public bool IsSaved { get; init; }
    public bool IsOwner { get; init; }
}

/// <param name="ViewerId">İsteği yapan kullanıcı (anonimse null) — MyRating/IsSaved için.</param>
/// <param name="AuthorId">Sadece bu kullanıcının postları (profil sayfası).</param>
/// <param name="Audience">Kadın / Erkek / Unisex filtresi (#kombin gönderileri için). Kadın veya Erkek seçilince Unisex postlar da gelir.</param>
/// <param name="Tag">Sadece bu hashtag'i taşıyan gönderiler ("kombin", "#Kombin" aynı).</param>
/// <param name="Since">Sadece bu andan (UTC) sonra paylaşılanlar; ör. haftanın temasına bu hafta katılanlar.</param>
public record GetPostsQuery(
    int Page = 1,
    int PageSize = 10,
    Guid? ViewerId = null,
    Guid? AuthorId = null,
    PostAudience? Audience = null,
    string? Tag = null,
    DateTime? Since = null) : IRequest<Result<PagedList<PostDto>>>;

public record GetPostByIdQuery(Guid PostId, Guid? ViewerId = null) : IRequest<Result<PostDto>>;

public class PagedList<T>
{
    public List<T> Items { get; }
    public int Page { get; }
    public int PageSize { get; }
    public int TotalCount { get; }
    public bool HasNextPage => Page * PageSize < TotalCount;

    public PagedList(List<T> items, int page, int pageSize, int totalCount)
    {
        Items = items;
        Page = page;
        PageSize = pageSize;
        TotalCount = totalCount;
    }
}
