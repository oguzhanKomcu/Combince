namespace Combince.Shared.Core.Contracts;

/// <summary>
/// Posts modülü uygular (medya işleme ve depolama orada): profil fotoğrafını kare kırpar, WebP'ye çevirir, saklar.
/// Users modülü sadece bu arayüzü bilir.
/// </summary>
public interface IProfileImageStore
{
    /// <returns>Fotoğrafın istemcinin erişebileceği tam adresi.</returns>
    /// <exception cref="ProfileImageValidationException">Dosya resim değilse, çok büyükse ya da okunamıyorsa.</exception>
    Task<string> StoreAsync(Stream content, long length, CancellationToken cancellationToken = default);
}

public class ProfileImageValidationException : Exception
{
    public int StatusCode { get; }

    public ProfileImageValidationException(string message, int statusCode = 400) : base(message)
    {
        StatusCode = statusCode;
    }
}
