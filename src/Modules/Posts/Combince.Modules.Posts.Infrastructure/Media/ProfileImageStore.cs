using Combince.Modules.Posts.Core.Abstractions;
using Combince.Shared.Core.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;

namespace Combince.Modules.Posts.Infrastructure.Media;

/// <summary>
/// Profil fotoğraflarını gönderi medyasıyla aynı kökte saklar: {Root}/avatars/{yyyy}/{MM}/{guid}.webp.
/// Dosya adı her yüklemede yeni olduğu için önbellek sorunu olmaz.
/// </summary>
public class ProfileImageStore : IProfileImageStore
{
    private readonly string _root;
    private readonly IMediaUrlBuilder _urls;

    public ProfileImageStore(IOptions<MediaOptions> options, IWebHostEnvironment env, IMediaUrlBuilder urls)
    {
        _root = LocalMediaService.ResolveRoot(options.Value, env);
        _urls = urls;
    }

    public async Task<string> StoreAsync(Stream content, long length, CancellationToken cancellationToken = default)
    {
        if (length <= 0)
            throw new ProfileImageValidationException("Bir fotoğraf seçmelisin.");
        if (length > BusinessRules.Media.ImageMaxBytes)
            throw new ProfileImageValidationException("Fotoğraf en fazla 15 MB olabilir.", 413);

        using var ms = new MemoryStream();
        await content.CopyToAsync(ms, cancellationToken);
        var bytes = ms.ToArray();

        var header = bytes.AsSpan(0, Math.Min(bytes.Length, MediaSniffer.HeaderLength));
        if (!MediaSniffer.IsImage(MediaSniffer.Detect(header)))
            throw new ProfileImageValidationException("Sadece JPEG, PNG veya WebP fotoğraf yükleyebilirsin.", 415);

        byte[] webp;
        try
        {
            webp = await Task.Run(() => ImageProcessor.ProcessAvatar(bytes, BusinessRules.Users.AvatarSize), cancellationToken);
        }
        catch (MediaValidationException ex)
        {
            throw new ProfileImageValidationException(ex.Message, ex.StatusCode);
        }

        var now = DateTime.UtcNow;
        var key = $"avatars/{now:yyyy}/{now:MM}/{Guid.NewGuid():N}.webp";
        var path = Path.GetFullPath(Path.Combine(_root, key.Replace('/', Path.DirectorySeparatorChar)));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".part";
        await File.WriteAllBytesAsync(tmp, webp, cancellationToken);
        File.Move(tmp, path, overwrite: true);

        return _urls.ToPublicUrl(key)!;
    }
}
