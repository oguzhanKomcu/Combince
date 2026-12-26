using Combince.Modules.Posts.Core.Entities;

namespace Combince.Modules.Posts.Core.Abstractions;

/// <summary>Yüklenen bir dosyanın sunucuya ait olmayan, soyut hali (test edilebilirlik için IFormFile'dan bağımsız).</summary>
public record MediaUpload(Stream Content, long Length, string? FileName, string? ContentType);

public class MediaValidationException : Exception
{
    public string Code { get; }
    public int StatusCode { get; }

    public MediaValidationException(string code, string message, int statusCode = 400) : base(message)
    {
        Code = code;
        StatusCode = statusCode;
    }
}

public interface IMediaService
{
    /// <summary>
    /// Dosyayı doğrular (imza/boyut/süre), resimleri WebP'ye dönüştürür ve küçük resim üretir,
    /// videoları hızlı başlatma (faststart) için düzenler ve kapak görseli çıkarır.
    /// </summary>
    /// <param name="poster">İsteğe bağlı: istemcinin ürettiği video kapak görseli.</param>
    /// <exception cref="MediaValidationException">Dosya kurallara uymuyorsa.</exception>
    Task<PostMedia> ProcessAndStoreAsync(MediaUpload file, MediaUpload? poster, CancellationToken cancellationToken = default);

    Task DeleteAsync(PostMedia media, CancellationToken cancellationToken = default);
    Task DeleteKeysAsync(IEnumerable<string?> keys, CancellationToken cancellationToken = default);
}

/// <summary>Depolama anahtarını istemcinin erişebileceği tam URL'ye çevirir.</summary>
public interface IMediaUrlBuilder
{
    string? ToPublicUrl(string? key);
}
