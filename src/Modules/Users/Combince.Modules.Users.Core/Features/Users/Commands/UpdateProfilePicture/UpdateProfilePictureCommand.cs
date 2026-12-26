using System.Net;
using Combince.Modules.Users.Core.Abstractions;
using Combince.Modules.Users.Core.Common;
using Combince.Shared.Core.Contracts;
using Combince.Shared.Core.Events.Modules.User;
using Combince.Shared.Core.Messaging;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Users.Core.Features.Users.Commands.UpdateProfilePicture;

public record UpdateProfilePictureCommand(Guid UserId, Stream Content, long Length) : IRequest<Result<string>>;

/// <summary>Yeni profil fotoğrafını işleyip saklar, kullanıcıya bağlar ve yeni adresi döner.</summary>
public class UpdateProfilePictureCommandHandler : IRequestHandler<UpdateProfilePictureCommand, Result<string>>
{
    private readonly IUsersDbContext _context;
    private readonly IProfileImageStore _images;
    private readonly ILocalizedMessageProvider _messageProvider;

    public UpdateProfilePictureCommandHandler(IUsersDbContext context, IProfileImageStore images, ILocalizedMessageProvider messageProvider)
    {
        _context = context;
        _images = images;
        _messageProvider = messageProvider;
    }

    public async Task<Result<string>> Handle(UpdateProfilePictureCommand request, CancellationToken cancellationToken)
    {
        var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == request.UserId, cancellationToken);
        if (user == null)
            return Result<string>.Failure(_messageProvider.GetUserMessage("Users:UserNotFound"), HttpStatusCode.NotFound);

        string url;
        try
        {
            url = await _images.StoreAsync(request.Content, request.Length, cancellationToken);
        }
        catch (ProfileImageValidationException ex)
        {
            return Result<string>.Failure(ex.Message, (HttpStatusCode)ex.StatusCode);
        }

        user.SetProfilePicture(url);
        _context.AddIntegrationEvent(new UserProfileUpdatedIntegrationEvent(user.Id, user.Username, url));
        await _context.SaveChangesAsync(cancellationToken);
        return Result<string>.Success(url);
    }
}
