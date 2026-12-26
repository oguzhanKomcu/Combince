using System.Net;
using System.Security.Cryptography;
using System.Text;
using Combince.Modules.Users.Core.Abstractions;
using Combince.Modules.Users.Core.Common;
using Combince.Modules.Users.Core.Entities;
using Combince.Modules.Users.Core.Events;
using Combince.Modules.Users.Core.Features.Users.Commands.LoginUser;
using Combince.Shared.Core.Events.Modules.User;
using Combince.Shared.Core.Messaging;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Users.Core.Features.Users.Commands.GoogleLogin;

/// <summary>Mobil uygulamanın Google Sign-In'den aldığı ID token ile giriş (hesap yoksa oluşturulur).</summary>
public record GoogleLoginCommand(string IdToken) : IRequest<Result<LoginResponse>>;

public class GoogleLoginCommandValidator : AbstractValidator<GoogleLoginCommand>
{
    public GoogleLoginCommandValidator(ILocalizedMessageProvider messageProvider)
    {
        RuleFor(x => x.IdToken)
            .NotEmpty()
            .WithMessage(messageProvider.GetMessage("ValidationMessages", "Users:GoogleIdTokenNotEmpty"));
    }
}

public class GoogleLoginCommandHandler : IRequestHandler<GoogleLoginCommand, Result<LoginResponse>>
{
    private const int MaxUsernameLength = 20;
    private const string DefaultAvatar = "/assets/images/default-avatar.png";

    private readonly IUsersDbContext _context;
    private readonly IGoogleTokenVerifier _googleVerifier;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IJwtTokenService _tokenService;
    private readonly ILocalizedMessageProvider _messageProvider;

    public GoogleLoginCommandHandler(
        IUsersDbContext context,
        IGoogleTokenVerifier googleVerifier,
        IPasswordHasher passwordHasher,
        IJwtTokenService tokenService,
        ILocalizedMessageProvider messageProvider)
    {
        _context = context;
        _googleVerifier = googleVerifier;
        _passwordHasher = passwordHasher;
        _tokenService = tokenService;
        _messageProvider = messageProvider;
    }

    public async Task<Result<LoginResponse>> Handle(GoogleLoginCommand request, CancellationToken cancellationToken)
    {
        if (!_googleVerifier.IsConfigured)
            return Failure("Users:GoogleNotConfigured", HttpStatusCode.ServiceUnavailable);

        var identity = await _googleVerifier.VerifyAsync(request.IdToken, cancellationToken);
        if (identity is null)
            return Failure("Users:GoogleTokenInvalid", HttpStatusCode.Unauthorized);

        // Doğrulanmamış e-postayla mevcut bir hesaba bağlanmak hesap ele geçirmeye kapı açar.
        if (!identity.EmailVerified || string.IsNullOrWhiteSpace(identity.Email))
            return Failure("Users:GoogleEmailNotVerified", HttpStatusCode.BadRequest);

        var email = identity.Email.Trim().ToLowerInvariant();
        var user = await _context.Users
            .Include(u => u.RefreshTokens)
            .FirstOrDefaultAsync(u => u.GoogleSubject == identity.Subject || u.Email == email, cancellationToken);

        if (user is null)
        {
            user = await CreateUserAsync(identity, email, cancellationToken);
        }
        else if (user.GoogleSubject is null)
        {
            user.LinkGoogle(identity.Subject);
        }

        if (!user.IsActive)
            return Failure("Users:UserAccountSuspended", HttpStatusCode.BadRequest);

        var accessToken = _tokenService.GenerateAccessToken(user);
        var refreshToken = _tokenService.GenerateRefreshToken();
        var refreshTokenExpiresAt = DateTime.UtcNow.AddDays(7);
        user.AddRefreshToken(refreshToken, refreshTokenExpiresAt);

        _context.AddIntegrationEvent(new UserLoggedInIntegrationEvent(user.Id, user.Username, user.Email));
        await _context.SaveChangesAsync(cancellationToken);

        return Result<LoginResponse>.Success(new LoginResponse(accessToken, refreshToken, refreshTokenExpiresAt));
    }

    private async Task<User> CreateUserAsync(GoogleIdentity identity, string email, CancellationToken cancellationToken)
    {
        var username = await GenerateUniqueUsernameAsync(email, cancellationToken);

        // Google hesabının şifresi yok; kimsenin bilemeyeceği rastgele bir şifrenin özeti saklanır.
        // Kullanıcı isterse sonradan "şifre belirle" akışıyla e-posta girişini de açabilir.
        var unusablePasswordHash = _passwordHasher.HashPassword(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));

        var user = new User(Guid.NewGuid(), email, username, unusablePasswordHash, identity.Name?.Trim());
        user.LinkGoogle(identity.Subject);
        if (!string.IsNullOrWhiteSpace(identity.PictureUrl))
            user.UpdateProfile(user.FullName, bio: null, identity.PictureUrl);

        _context.Users.Add(user);
        _context.AddIntegrationEvent(new UserRegisteredIntegrationEvent(
            user.Id,
            user.Username,
            user.ProfilePictureUrl ?? DefaultAvatar));

        return user;
    }

    /// <summary>E-postanın @ öncesinden kayıt kurallarına (a-z, 0-9, _) uyan, boşta bir kullanıcı adı üretir.</summary>
    private async Task<string> GenerateUniqueUsernameAsync(string email, CancellationToken cancellationToken)
    {
        var baseName = ToUsernameBase(email.Split('@')[0]);

        if (!await _context.Users.AnyAsync(u => u.Username == baseName, cancellationToken))
            return baseName;

        for (var attempt = 0; attempt < 20; attempt++)
        {
            var suffix = RandomNumberGenerator.GetInt32(1000, 10000).ToString();
            var candidate = baseName[..Math.Min(baseName.Length, MaxUsernameLength - suffix.Length)] + suffix;
            if (!await _context.Users.AnyAsync(u => u.Username == candidate, cancellationToken))
                return candidate;
        }

        return "user" + Guid.NewGuid().ToString("N")[..12];
    }

    internal static string ToUsernameBase(string localPart)
    {
        var builder = new StringBuilder();
        foreach (var ch in localPart.ToLowerInvariant())
        {
            var mapped = ch switch
            {
                'ç' => 'c', 'ğ' => 'g', 'ı' => 'i', 'ö' => 'o', 'ş' => 's', 'ü' => 'u',
                '.' or '-' or '+' => '_',
                _ => ch,
            };
            if (mapped is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_')
                builder.Append(mapped);
        }

        var name = builder.ToString().Trim('_');
        if (name.Length > MaxUsernameLength)
            name = name[..MaxUsernameLength];
        return name.Length >= 3 ? name : "user_" + name;
    }

    private Result<LoginResponse> Failure(string messageKey, HttpStatusCode statusCode) =>
        Result<LoginResponse>.Failure(_messageProvider.GetUserMessage(messageKey), statusCode);
}
