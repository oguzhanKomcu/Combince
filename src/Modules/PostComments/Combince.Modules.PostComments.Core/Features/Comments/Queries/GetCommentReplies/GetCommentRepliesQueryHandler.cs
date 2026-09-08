using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Combince.Modules.PostComments.Core.Abstractions;
using Combince.Modules.PostComments.Core.Common;
using Combince.Modules.PostComments.Core.Features.Comments.Queries.GetPostComments;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.PostComments.Core.Features.Comments.Queries.GetCommentReplies;

public record GetCommentRepliesQuery(Guid CommentId, int PageNumber = 1, int PageSize = 10) : IRequest<Result<List<CommentDto>>>;

public class GetCommentRepliesQueryValidator : AbstractValidator<GetCommentRepliesQuery>
{
    public GetCommentRepliesQueryValidator(ILocalizedMessageProvider messageProvider)
    {
        RuleFor(x => x.CommentId)
            .NotEmpty()
            .WithMessage(_ => messageProvider.GetMessage("ValidationMessages", "PostComments:CommentIdNotEmpty"));

        RuleFor(x => x.PageNumber)
            .GreaterThan(0)
            .WithMessage(_ => messageProvider.GetMessage("ValidationMessages", "PostComments:PageNumberGreaterThanZero"));

        RuleFor(x => x.PageSize)
            .GreaterThan(0)
            .LessThanOrEqualTo(50)
            .WithMessage(_ => messageProvider.GetMessage("ValidationMessages", "PostComments:PageSizeRangeInvalid"));
    }
}

public class GetCommentRepliesQueryHandler : IRequestHandler<GetCommentRepliesQuery, Result<List<CommentDto>>>
{
    private readonly IPostCommentsDbContext _context;

    public GetCommentRepliesQueryHandler(IPostCommentsDbContext context)
    {
        _context = context;
    }

    public async Task<Result<List<CommentDto>>> Handle(GetCommentRepliesQuery request, CancellationToken cancellationToken)
    {
        var replies = await _context.Comments
            .Where(c => c.ParentCommentId == request.CommentId)
            .OrderBy(c => c.CreatedAt)
            .Skip((request.PageNumber - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(c => new CommentDto(
                c.Id,
                c.UserId,
                c.Content,
                c.CreatedAt,
                c.UpdatedAt,
                c.LikeCount,
                0,
                c.ParentCommentId))
            .ToListAsync(cancellationToken);

        return Result<List<CommentDto>>.Success(replies);
    }
}
