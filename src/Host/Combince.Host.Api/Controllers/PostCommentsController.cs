using Combince.Modules.PostComments.Core.Common;
using Combince.Modules.PostComments.Core.Features.Comments.Commands.CreateComment;
using Combince.Modules.PostComments.Core.Features.Comments.Commands.DeleteComment;
using Combince.Modules.PostComments.Core.Features.Comments.Commands.LikeComment;
using Combince.Modules.PostComments.Core.Features.Comments.Commands.UpdateComment;
using Combince.Modules.PostComments.Core.Features.Comments.Queries.GetPostComments;
using Combince.Shared.Core.Contracts;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Combince.Host.Api.Controllers;

// UserId alanları geriye dönük uyumluluk için duruyor ama YOK SAYILIR; kimlik JWT'den gelir.
public record CreateCommentRequest(string Content, Guid? ParentCommentId = null, Guid? UserId = null);
public record UpdateCommentRequest(string NewContent, Guid? UserId = null);
public record LikeCommentRequest(Guid? UserId = null);

[ApiController]
[Route("api/posts/{postId:guid}/comments")]
public class PostCommentsController : ApiControllerBase
{
    private readonly IMediator _mediator;
    public PostCommentsController(IMediator mediator) => _mediator = mediator;

    [Authorize]
    [HttpPost]
    [EnableRateLimiting(BusinessRules.RateLimits.Comments)]
    public async Task<IActionResult> CreateComment([FromRoute] Guid postId, [FromBody] CreateCommentRequest request, CancellationToken ct)
    {
        var result = await _mediator.Send(new CreateCommentCommand(postId, RequiredUserId, request.Content, request.ParentCommentId), ct);
        return Respond(result.IsSuccess, result.Value, result.Error, result.StatusCode);
    }

    [Authorize]
    [HttpPut("{commentId:guid}")]
    [EnableRateLimiting(BusinessRules.RateLimits.Writes)]
    public async Task<IActionResult> UpdateComment([FromRoute] Guid postId, [FromRoute] Guid commentId, [FromBody] UpdateCommentRequest request, CancellationToken ct)
    {
        var result = await _mediator.Send(new UpdateCommentCommand(commentId, RequiredUserId, request.NewContent, postId), ct);
        return Respond(result.IsSuccess, result.Value, result.Error, result.StatusCode);
    }

    /// <summary>Ana yorumlar (en yeni önce). Yazar bilgisi ve "beğendim mi" dahil.</summary>
    [HttpGet]
    public async Task<ActionResult<Result<List<CommentDto>>>> GetPostComments([FromRoute] Guid postId,
        [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 10, CancellationToken ct = default)
        => await _mediator.Send(new GetPostCommentsQuery(postId, pageNumber, pageSize, CurrentUserId), ct);

    /// <summary>Bir yorumun yanıtları (eskiden yeniye).</summary>
    [HttpGet("{commentId:guid}/replies")]
    public async Task<ActionResult<Result<List<CommentDto>>>> GetCommentReplies([FromRoute] Guid postId, [FromRoute] Guid commentId,
        [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 10, CancellationToken ct = default)
        => await _mediator.Send(new GetCommentRepliesQuery(commentId, pageNumber, pageSize, CurrentUserId, postId), ct);

    [Authorize]
    [HttpPost("{commentId:guid}/likes")]
    [EnableRateLimiting(BusinessRules.RateLimits.Writes)]
    public async Task<IActionResult> LikeComment([FromRoute] Guid postId, [FromRoute] Guid commentId, CancellationToken ct)
    {
        var result = await _mediator.Send(new LikeCommentCommand(commentId, RequiredUserId, postId), ct);
        return Respond(result.IsSuccess, result.Value, result.Error, result.StatusCode);
    }

    [Authorize]
    [HttpDelete("{commentId:guid}/likes")]
    [EnableRateLimiting(BusinessRules.RateLimits.Writes)]
    public async Task<IActionResult> UnlikeComment([FromRoute] Guid postId, [FromRoute] Guid commentId, CancellationToken ct)
    {
        var result = await _mediator.Send(new UnlikeCommentCommand(commentId, RequiredUserId, postId), ct);
        return Respond(result.IsSuccess, result.Value, result.Error, result.StatusCode);
    }

    /// <summary>Yorumu siler: yorum sahibi veya kombin sahibi.</summary>
    [Authorize]
    [HttpDelete("{commentId:guid}")]
    public async Task<IActionResult> DeleteComment([FromRoute] Guid postId, [FromRoute] Guid commentId, CancellationToken ct)
    {
        var result = await _mediator.Send(new DeleteCommentCommand(commentId, RequiredUserId, postId), ct);
        return Respond(result.IsSuccess, result.Value, result.Error, result.StatusCode);
    }
}
