namespace Combince.Modules.Posts.Core.Entities;

/// <summary>
/// Hashtag dizini: bir gönderinin her etiketi için bir satır (Instagram/Twitter'daki "hashtag index" gibi).
/// Post.Tags (JSON) gösterim içindir; arama, etiket akışı ve gündem listesi bu tablodan, indeksle okunur.
/// Satırlar elle yazılmaz: PostsDbContext.SaveChanges, Post eklenince / etiketi ya da kitlesi değişince /
/// silinince bu tabloyu aynı transaction içinde otomatik eşitler. Böylece dizin gönderiyle asla ayrışmaz.
/// </summary>
public class PostTag
{
    public string Tag { get; private set; } = string.Empty;
    public Guid PostId { get; private set; }
    /// <summary>Gönderinin paylaşım anı (gündem penceresi için). Post.CreatedAt'in kopyası.</summary>
    public DateTime CreatedAt { get; private set; }
    /// <summary>Gönderinin kitlesi (Kadın/Erkek filtresi için). Post.Audience'in kopyası.</summary>
    public PostAudience Audience { get; private set; }

    private PostTag() { }

    public PostTag(string tag, Guid postId, DateTime createdAt, PostAudience audience)
    {
        Tag = tag;
        PostId = postId;
        CreatedAt = createdAt;
        Audience = audience;
    }

    public void SetAudience(PostAudience audience) => Audience = audience;
}
