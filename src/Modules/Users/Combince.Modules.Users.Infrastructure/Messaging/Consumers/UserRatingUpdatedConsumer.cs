using Combince.Modules.Users.Infrastructure.Persistence;
using Combince.Shared.Core.Events.Modules.PostRating;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Text;

namespace Combince.Modules.Users.Infrastructure.Messaging.Consumers
{
    public class UserRatingUpdatedConsumer : IConsumer<UserRatingUpdatedIntegrationEvent>
    {
        private readonly UsersDbContext _dbContext;
        private readonly ILogger<UserRatingUpdatedConsumer> _logger;

        public UserRatingUpdatedConsumer(UsersDbContext dbContext, ILogger<UserRatingUpdatedConsumer> logger)
        {
            _dbContext = dbContext;
            _logger = logger;
        }

        public async Task Consume(ConsumeContext<UserRatingUpdatedIntegrationEvent> context)
        {
            var message = context.Message;

            _logger.LogInformation(
                "[Users Modülü] Kullanıcı küresel puan güncelleme eventi alındı. User: {UserId}, Yeni Puan: {GlobalScore}",
                message.UserId, message.GlobalScore);

            var user = await _dbContext.Users.FirstOrDefaultAsync(u => u.Id == message.UserId);

            if (user == null)
            {
                _logger.LogWarning("[Users Modülü] Puanı güncellenmek istenen kullanıcı sistemde bulunamadı: {UserId}", message.UserId);
                return;
            }
            user.UserScore = message.GlobalScore;

            await _dbContext.SaveChangesAsync();

            _logger.LogInformation("[Users Modülü] Kullanıcı {UserId} puanı başarıyla {GlobalScore} olarak güncellendi.", message.UserId, message.GlobalScore);
        }
    }
}
