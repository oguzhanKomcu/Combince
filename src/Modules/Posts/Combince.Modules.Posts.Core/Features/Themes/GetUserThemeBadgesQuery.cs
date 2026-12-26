using Combince.Modules.Posts.Core.Abstractions;
using Combince.Modules.Posts.Core.Common;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Posts.Core.Features.Themes;

/// <summary>Bir kullanıcının kazandığı haftalık tema rozetleri, en yeni önce.</summary>
public record GetUserThemeBadgesQuery(Guid UserId) : IRequest<Result<List<ThemeResultDto>>>;

public class GetUserThemeBadgesQueryHandler : IRequestHandler<GetUserThemeBadgesQuery, Result<List<ThemeResultDto>>>
{
    private const int MaxBadges = 100;

    private readonly IPostsDbContext _context;
    private readonly ThemeResultMapper _mapper;

    public GetUserThemeBadgesQueryHandler(IPostsDbContext context, ThemeResultMapper mapper)
    {
        _context = context;
        _mapper = mapper;
    }

    public async Task<Result<List<ThemeResultDto>>> Handle(GetUserThemeBadgesQuery request, CancellationToken cancellationToken)
    {
        var results = await _context.ThemeResults.AsNoTracking()
            .Where(r => r.WinnerUserId == request.UserId)
            .OrderByDescending(r => r.WeekStart)
            .Take(MaxBadges)
            .ToListAsync(cancellationToken);

        return Result<List<ThemeResultDto>>.Success(await _mapper.MapAsync(results, cancellationToken));
    }
}
