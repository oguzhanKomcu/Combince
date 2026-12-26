using System;
using System.Collections.Generic;
using System.Text;

namespace Combince.Shared.Core.Events.Modules.PostRating
{
    /// <summary>
    /// Bir kullanıcının paylaştığı kombinlerin genel ortalaması (Küresel Kullanıcı Puanı) güncellendiğinde fırlatılır.
    /// </summary>
    public record UserRatingUpdatedIntegrationEvent(
        Guid UserId,
        double GlobalScore,
        int TotalVotesReceived,
        DateTime ComputedAt = default);
}
