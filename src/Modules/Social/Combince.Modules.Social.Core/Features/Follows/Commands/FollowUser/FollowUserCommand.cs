using Combince.Shared.Core.Contracts;
using Combince.Shared.Core.Messaging;
using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Combince.Modules.Social.Core.Entities;
using Combince.Modules.Social.Core.Common;
using Combince.Modules.Social.Core.Abstractions;
using Combince.Shared.Core.Abstractions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Combince.Modules.Social.Core.Features.Follows.Commands.FollowUser;

public record UserFollowedIntegrationEvent(Guid FollowId, Guid FollowerId, Guid FollowingId, DateTime FollowedAt);

public record FollowUserCommand(Guid FollowerId, Guid FollowingId) : IRequest<Result<FollowUserResponse>>;

public record FollowUserResponse(Guid FollowId);

public class FollowUserCommandValidator : AbstractValidator<FollowUserCommand>
{
    public FollowUserCommandValidator(ILocalizedMessageProvider messageProvider)
    {
        RuleFor(x => x.FollowerId)
            .NotEmpty()
            .WithMessage(messageProvider.GetMessage("ValidationMessages", "Social:FollowerIdRequired"));

        RuleFor(x => x.FollowingId)
            .NotEmpty()
            .WithMessage(messageProvider.GetMessage("ValidationMessages", "Social:FollowingIdRequired"));

        RuleFor(x => x).Must(x => x.FollowerId != x.FollowingId)
            .WithMessage(messageProvider.GetMessage("ValidationMessages", "Social:CannotFollowYourself"));
    }
}

public class FollowUserCommandHandler : IRequestHandler<FollowUserCommand, Result<FollowUserResponse>>
{
    private readonly ISocialDbContext _context;
    private readonly IUserSummaryLookup _users;
    private readonly ILocalizedMessageProvider _messageProvider;

    public FollowUserCommandHandler(
        ISocialDbContext context,
        IUserSummaryLookup users,
        ILocalizedMessageProvider messageProvider)
    {
        _context = context;
        _users = users;
        _messageProvider = messageProvider;
    }

    public async Task<Result<FollowUserResponse>> Handle(FollowUserCommand request, CancellationToken cancellationToken)
    {
        bool isAlreadyFollowing = await _context.Follows
            .AnyAsync(f => f.FollowerId == request.FollowerId && f.FollowingId == request.FollowingId, cancellationToken);

        // Kural: takip idempotenttir (çift dokunma hata üretmez)
        if (isAlreadyFollowing)
        {
            var existingId = await _context.Follows.Where(f => f.FollowerId == request.FollowerId && f.FollowingId == request.FollowingId).Select(f => f.Id).FirstAsync(cancellationToken);
            return Result<FollowUserResponse>.Success(new FollowUserResponse(existingId));
        }

        // Kural: takip edilecek kullanıcı sistemde olmalı.
        // Kaynak Users modülüdür (SocialUsers kopyası olayla sonradan dolar; yeni kayıt olmuş kullanıcıyı da bulabilmek için).
        var target = await _users.GetSummariesAsync(new[] { request.FollowingId }, cancellationToken);
        if (!target.ContainsKey(request.FollowingId))
            return Result<FollowUserResponse>.Failure("Takip edilmek istenen kullanıcı bulunamadı.", HttpStatusCode.NotFound);

        var follow = new Follow(request.FollowerId, request.FollowingId);
        _context.Follows.Add(follow);

        // Takip kaydı ve "takip edildi" olayı tek transaction'da yazılır (outbox).
        // Sayaçlar (Users) ve bildirim (Social) bu olayı asenkron tüketir.
        _context.AddIntegrationEvent(new UserFollowedIntegrationEvent(
            follow.Id,
            follow.FollowerId,
            follow.FollowingId,
            follow.CreatedAt));

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Çift dokunma: eşzamanlı ikinci istek unique index'e takılır. Sonuç zaten "takip ediliyor", olay da bir kez yazıldı.
            var winnerId = await _context.Follows.Where(f => f.FollowerId == request.FollowerId && f.FollowingId == request.FollowingId)
                .Select(f => f.Id).FirstOrDefaultAsync(cancellationToken);
            if (winnerId == Guid.Empty) throw;
            return Result<FollowUserResponse>.Success(new FollowUserResponse(winnerId));
        }

        var response = new FollowUserResponse(follow.Id);
        return Result<FollowUserResponse>.Success(response);
    }
}