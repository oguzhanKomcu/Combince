namespace Combince.Shared.Core.Events.Modules.User;

/// <summary>Kullanıcı adı veya profil fotoğrafı değişti; kopyasını tutan modüller (Social) güncellenir.</summary>
public record UserProfileUpdatedIntegrationEvent(Guid UserId, string Username, string? ProfilePictureUrl);
