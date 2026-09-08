using Combince.Modules.PostComments.Core.Features.Comments.Commands.CreateComment;
using Combince.Modules.PostComments.Core.Features.Comments.Commands.DeleteComment;
using Combince.Modules.PostComments.Core.Features.Comments.Commands.LikeComment;
using Combince.Modules.PostComments.Core.Features.Comments.Commands.UpdateComment;
using Combince.Modules.PostComments.Core.Features.Comments.Queries.GetCommentReplies;
using Combince.Modules.PostComments.Core.Features.Comments.Queries.GetPostComments;
using Combince.Modules.PostComments.Core.Common; 
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

namespace Combince.Modules.PostComments.Presentation.Controllers;

/// <summary>
/// Kombinlere (Post) ait yorum yapma, yanıtlama, beğenme, güncelleme, silme ve listeleme işlemlerini yönetir.
/// </summary>
[ApiController]
[Route("api/posts/{postId}/comments")]
public class PostCommentsController : ControllerBase
{
    private readonly IMediator _mediator;

    public PostCommentsController(IMediator mediator)
    {
        _mediator = mediator;
    }

    /// <summary>
    /// Belirtilen kombine yeni bir yorum veya yoruma yanıt ekler.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> CreateComment([FromRoute] Guid postId, [FromBody] CreateCommentRequest request)
    {
        var command = new CreateCommentCommand(postId, request.UserId, request.Content, request.ParentCommentId);
        var result = await _mediator.Send(command);
        return ProcessResult(result);
    }

    /// <summary>
    /// Mevcut bir yorumu günceller.
    /// </summary>
    [HttpPut("{commentId:guid}")]
    public async Task<IActionResult> UpdateComment([FromRoute] Guid postId, [FromRoute] Guid commentId, [FromBody] UpdateCommentRequest request)
    {
        var command = new UpdateCommentCommand(commentId, request.UserId, request.NewContent);
        var result = await _mediator.Send(command);
        return ProcessResult(result);
    }

    /// <summary>
    /// Belirtilen kombine (Post) ait yapılmış olan ana yorumları ters kronolojik sırayla ve sayfalama mimarisine uygun olarak getirir.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<Result<List<CommentDto>>>> GetPostComments(
        [FromRoute] Guid postId,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var query = new GetPostCommentsQuery(postId, pageNumber, pageSize);
        var result = await _mediator.Send(query, cancellationToken);

        return result;
    }

    /// <summary>
    /// Belirtilen yorumun alt yanıtlarını (Replies) getirir.
    /// </summary>
    [HttpGet("{commentId:guid}/replies")]
    public async Task<ActionResult<Result<List<CommentDto>>>> GetCommentReplies(
        [FromRoute] Guid postId,
        [FromRoute] Guid commentId,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var query = new GetCommentRepliesQuery(commentId, pageNumber, pageSize);
        var result = await _mediator.Send(query, cancellationToken);

        return result;
    }

    /// <summary>
    /// Belirtilen yorumu beğenir.
    /// </summary>
    [HttpPost("{commentId:guid}/likes")]
    public async Task<IActionResult> LikeComment(
        [FromRoute] Guid postId,
        [FromRoute] Guid commentId,
        [FromBody] LikeCommentRequest request)
    {
        var command = new LikeCommentCommand(commentId, request.UserId);
        var result = await _mediator.Send(command);
        return ProcessResult(result);
    }

    /// <summary>
    /// Belirtilen yorumun beğenisini kaldırır.
    /// </summary>
    [HttpDelete("{commentId:guid}/likes")]
    public async Task<IActionResult> UnlikeComment(
        [FromRoute] Guid postId,
        [FromRoute] Guid commentId,
        [FromQuery] Guid userId)
    {
        var command = new UnlikeCommentCommand(commentId, userId);
        var result = await _mediator.Send(command);
        return ProcessResult(result);
    }

    /// <summary>
    /// Belirtilen yorumu sistemden pasife çeker (Soft Delete). Varsa alt yanıtları ve beğenileri de pasife çekilir.
    /// </summary>
    [HttpDelete("{commentId:guid}")]
    public async Task<IActionResult> DeleteComment([FromRoute] Guid postId, [FromRoute] Guid commentId, [FromQuery] Guid userId)
    {
        var command = new DeleteCommentCommand(commentId, userId);
        var result = await _mediator.Send(command);
        return ProcessResult(result);
    }

    /// <summary>
    /// Servis sonuçlarını uygun HTTP durum kodlarına haritalayan merkezi metot.
    /// </summary>
    private IActionResult ProcessResult<T>(Result<T> result)
    {
        if (result.IsSuccess)
        {
            return Ok(result.Value);
        }

        return result.StatusCode switch
        {
            HttpStatusCode.NotFound => NotFound(result),
            HttpStatusCode.BadRequest => BadRequest(result),
            HttpStatusCode.Unauthorized => Unauthorized(result),
            HttpStatusCode.Forbidden => Forbid(),
            _ => StatusCode((int)HttpStatusCode.InternalServerError, result)
        };
    }
}

public record CreateCommentRequest(Guid UserId, string Content, Guid? ParentCommentId = null);
public record UpdateCommentRequest(Guid UserId, string NewContent);
public record LikeCommentRequest(Guid UserId);