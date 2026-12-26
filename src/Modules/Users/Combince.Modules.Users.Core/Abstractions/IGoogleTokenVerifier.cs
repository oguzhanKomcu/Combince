namespace Combince.Modules.Users.Core.Abstractions;

/// <summary>Google'ın imzaladığı ID token'dan okunan, doğrulanmış kimlik bilgileri.</summary>
public record GoogleIdentity(string Subject, string Email, bool EmailVerified, string? Name, string? PictureUrl);

/// <summary>
/// Mobil uygulamanın Google Sign-In'den aldığı ID token'ı doğrular (imza, süre, issuer ve audience).
/// Token geçersizse <c>null</c> döner.
/// </summary>
public interface IGoogleTokenVerifier
{
    /// <summary>Google OAuth client ID'leri ayarlanmamışsa false; o durumda Google girişi kapalıdır.</summary>
    bool IsConfigured { get; }

    Task<GoogleIdentity?> VerifyAsync(string idToken, CancellationToken cancellationToken);
}
