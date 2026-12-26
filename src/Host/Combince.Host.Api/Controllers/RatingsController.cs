using Combince.Modules.Ratings.Core.Features.Ratings.Commands.RatePost;
using Combince.Modules.Ratings.Core.Features.Ratings.Commands.RemoveRating;
using Combince.Modules.Ratings.Core.Features.Ratings.Queries.GetRatingSummary;
using Combince.Shared.Core.Contracts;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Combince.Host.Api.Controllers;

public record RatePostRequest(Guid PostId, double Score);

[ApiController]
[Route("api/ratings")]
public class RatingsController : ApiControllerBase
{
    private readonly IMediator _mediator;
    public RatingsController(IMediator mediator) => _mediator = mediator;

    /// <summary>Kombine 1–10 arası (0.5 adımlı) puan verir veya puanını günceller. Kendi kombinine puan verilemez.</summary>
    [Authorize]
    [HttpPost]
    [EnableRateLimiting(BusinessRules.RateLimits.Writes)]
    public async Task<IActionResult> RatePost([FromBody] RatePostRequest request, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new RatePostCommand(request.PostId, RequiredUserId, request.Score), cancellationToken);
        return Respond(result.IsSuccess, result.Value, result.Error, result.StatusCode);
    }

    /// <summary>Verilen puanı geri çeker.</summary>
    [Authorize]
    [HttpDelete("{postId:guid}")]
    [EnableRateLimiting(BusinessRules.RateLimits.Writes)]
    public async Task<IActionResult> RemoveRating([FromRoute] Guid postId, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new RemoveRatingCommand(postId, RequiredUserId), cancellationToken);
        return Respond(result.IsSuccess, result.Value, result.Error, result.StatusCode);
    }

    /// <summary>Ortalama, oy sayısı, 1–10 dağılımı ve (giriş yapılmışsa) kullanıcının puanı.</summary>
    [HttpGet("{postId:guid}/summary")]
    public async Task<IActionResult> GetSummary([FromRoute] Guid postId, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new GetRatingSummaryQuery(postId, CurrentUserId), cancellationToken);
        return Respond(result.IsSuccess, result.Value, result.Error, result.StatusCode);
    }
}
