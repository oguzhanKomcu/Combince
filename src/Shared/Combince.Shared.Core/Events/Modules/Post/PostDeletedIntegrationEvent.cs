using System;

namespace Combince.Shared.Core.Events.Modules.Post;

public record PostDeletedIntegrationEvent(Guid PostId, DateTime DeletedAt);
