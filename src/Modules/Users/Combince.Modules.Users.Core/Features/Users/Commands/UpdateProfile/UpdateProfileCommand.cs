using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Combince.Modules.Users.Core.Abstractions;
using Combince.Modules.Users.Core.Common;
using Combince.Shared.Core.Contracts;
using Combince.Shared.Core.Events.Modules.User;
using Combince.Shared.Core.Extensions;
using Combince.Shared.Core.Messaging;
using Combince.Shared.Core.Moderation;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Users.Core.Features.Users.Commands.UpdateProfile;

/// <summary>Sadece gönderilen alanlar güncellenir (null = değiştirme, boş metin = temizle).</summary>
public record UpdateProfileCommand(string? FullName, string? Bio, string? ProfilePictureUrl, string? Username = null) : IRequest<Result<Unit>>
{
    public Guid UserId { get; set; }
}

public class UpdateProfileCommandValidator : AbstractValidator<UpdateProfileCommand>
{
    public UpdateProfileCommandValidator(ILocalizedMessageProvider messageProvider)
    {
        RuleFor(x => x.FullName)
            .MaximumLength(BusinessRules.Users.FullNameMaxLength)
            .WithMessage(messageProvider.GetMessage("ValidationMessages", "Users:FullNameMaxLength"))
            .Must(ContentFilter.IsClean).WithMessage(ContentFilter.BlockedMessage).WithErrorCode(ContentFilter.ErrorCode);

        RuleFor(x => x.Bio)
            .MaximumLength(BusinessRules.Users.BioMaxLength)
            .WithMessage(messageProvider.GetMessage("ValidationMessages", "Users:BioMaxLength"))
            .Must(ContentFilter.IsClean).WithMessage(ContentFilter.BlockedMessage).WithErrorCode(ContentFilter.ErrorCode);

        When(x => x.Username != null, () =>
        {
            RuleFor(x => x.Username!.Trim())
                .MinimumLength(BusinessRules.Users.UsernameMinLength)
                .WithMessage(messageProvider.GetMessage("ValidationMessages", "Users:UsernameMinLength"))
                .MaximumLength(BusinessRules.Users.UsernameMaxLength)
                .WithMessage(messageProvider.GetMessage("ValidationMessages", "Users:UsernameMaxLength"))
                .Matches(@"^[a-zA-Z0-9_]+$")
                .WithMessage(messageProvider.GetMessage("ValidationMessages", "Users:UsernameInvalidChars"))
                .Must(ContentFilter.IsClean).WithMessage(ContentFilter.BlockedMessage).WithErrorCode(ContentFilter.ErrorCode)
                .OverridePropertyName(nameof(UpdateProfileCommand.Username));
        });
    }
}

public class UpdateProfileCommandHandler : IRequestHandler<UpdateProfileCommand, Result<Unit>>
{
    private readonly IUsersDbContext _context;
    private readonly ILocalizedMessageProvider _messageProvider;
    private readonly IUserValidationService _validation;

    public UpdateProfileCommandHandler(IUsersDbContext context, ILocalizedMessageProvider messageProvider, IUserValidationService validation)
    {
        _context = context;
        _messageProvider = messageProvider;
        _validation = validation;
    }

    public async Task<Result<Unit>> Handle(UpdateProfileCommand request, CancellationToken cancellationToken)
    {
        var user = await _context.Users
            .FirstOrDefaultAsync(u => u.Id == request.UserId, cancellationToken);

        if (user == null)
        {
            var errorMessage = _messageProvider.GetUserMessage("Users:UserNotFound");
            return Result<Unit>.Failure(errorMessage, HttpStatusCode.NotFound);
        }

        var oldUsername = user.Username;
        var oldPicture = user.ProfilePictureUrl;

        if (request.Username != null)
        {
            var newUsername = request.Username.Trim().ToLowerScope();
            if (newUsername != user.Username)
            {
                if (!await _validation.IsUsernameAvailableAsync(newUsername, cancellationToken))
                    return Result<Unit>.Failure(_messageProvider.GetUserMessage("Users:UsernameAlreadyTaken"), HttpStatusCode.Conflict);
                user.ChangeUsername(newUsername);
            }
        }

        user.UpdateProfile(request.FullName, request.Bio, request.ProfilePictureUrl);

        if (user.Username != oldUsername || user.ProfilePictureUrl != oldPicture)
            _context.AddIntegrationEvent(new UserProfileUpdatedIntegrationEvent(user.Id, user.Username, user.ProfilePictureUrl));

        await _context.SaveChangesAsync(cancellationToken);

        return Result<Unit>.Success(Unit.Value);
    }
}
