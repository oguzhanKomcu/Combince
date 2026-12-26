using Combince.Modules.Users.Core.Abstractions;
using Google.Apis.Auth;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Combince.Modules.Users.Infrastructure.Security;

/// <summary>
/// Google ID token'ını Google'ın açık anahtarlarıyla doğrular. Kabul edilen audience değerleri
/// <c>Auth:Google:ClientIds</c> ayarındaki OAuth client ID'leridir (mobil uygulamanın kullandığı "Web" client ID'si).
/// </summary>
public class GoogleTokenVerifier : IGoogleTokenVerifier
{
    private readonly string[] _clientIds;
    private readonly ILogger<GoogleTokenVerifier> _logger;

    public GoogleTokenVerifier(IConfiguration configuration, ILogger<GoogleTokenVerifier> logger)
    {
        _clientIds = configuration.GetSection("Auth:Google:ClientIds").Get<string[]>()?
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .ToArray() ?? [];
        _logger = logger;
    }

    public bool IsConfigured => _clientIds.Length > 0;

    public async Task<GoogleIdentity?> VerifyAsync(string idToken, CancellationToken cancellationToken)
    {
        try
        {
            var payload = await GoogleJsonWebSignature.ValidateAsync(
                idToken,
                new GoogleJsonWebSignature.ValidationSettings { Audience = _clientIds });

            return new GoogleIdentity(payload.Subject, payload.Email, payload.EmailVerified, payload.Name, payload.Picture);
        }
        catch (InvalidJwtException ex)
        {
            _logger.LogWarning("Google ID token reddedildi: {Reason}", ex.Message);
            return null;
        }
    }
}
