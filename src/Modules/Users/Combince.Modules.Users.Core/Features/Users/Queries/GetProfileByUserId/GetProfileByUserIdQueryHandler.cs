using System.Net;
using Combince.Modules.Users.Core.Abstractions;
using Combince.Modules.Users.Core.Common;
using Combince.Shared.Core.Contracts;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Users.Core.Features.Users.Queries.GetProfileByUserId;

public record GetProfileByUserIdQuery(Guid UserId) : IRequest<Result<UserProfileDto>>;

public record UserProfileDto(
    Guid Id,
    string Email,
    string Username,
    string? FullName,
    string? Bio,
    string? ProfilePictureUrl,
    DateTime CreatedAt,
    bool IsActive,
    int FollowersCount,
    int FollowingCount,
    double UserScore)
{
    /// <summary>Kullanıcının gönderilerine puan vermiş farklı kişi sayısı.</summary>
    public int RatersCount { get; init; }
}


public class GetProfileByUserIdQueryHandler : IRequestHandler<GetProfileByUserIdQuery, Result<UserProfileDto>>
{
    private readonly IUsersDbContext _context;
    private readonly ILocalizedMessageProvider _messageProvider;

    private readonly IPostLookup _posts;
    private readonly IUserRatingLookup _ratings;

    public GetProfileByUserIdQueryHandler(IUsersDbContext context, ILocalizedMessageProvider messageProvider,
        IPostLookup posts, IUserRatingLookup ratings)
    {
        _context = context;
        _messageProvider = messageProvider;
        _posts = posts;
        _ratings = ratings;
    }

    public async Task<Result<UserProfileDto>> Handle(GetProfileByUserIdQuery request, CancellationToken cancellationToken)
    {
        var userProfile = await _context.Users
            .Where(u => u.Id == request.UserId && u.IsActive)
            .Select(u => new UserProfileDto(
                u.Id,
                u.Email,
                u.Username,
                u.FullName,
                u.Bio,
                u.ProfilePictureUrl,
                u.CreatedAt,
                u.IsActive,
                u.FollowersCount,
                u.FollowingCount,
                u.UserScore
            ))
            .FirstOrDefaultAsync(cancellationToken);

        if (userProfile == null)
        {
            var errorMessage = _messageProvider.GetUserMessage("UserNotFoundOrPassive");

            return Result<UserProfileDto>.Failure(errorMessage, HttpStatusCode.NotFound);
        }

        var postIds = await _posts.GetActivePostIdsByUserAsync(request.UserId, cancellationToken);
        var raters = await _ratings.CountDistinctRatersAsync(postIds, cancellationToken);

        return Result<UserProfileDto>.Success(userProfile with { RatersCount = raters });
    }
}