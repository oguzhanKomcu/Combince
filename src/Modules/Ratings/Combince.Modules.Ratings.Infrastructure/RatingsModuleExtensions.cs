using Combince.Shared.Messaging;
using Combince.Modules.Ratings.Core.Abstractions;
using Combince.Modules.Ratings.Core.Common;
using Combince.Modules.Ratings.Core.Features.Ratings.Commands.RatePost;
using Combince.Modules.Ratings.Infrastructure.Persistence;
using Combince.Modules.Ratings.Infrastructure.Services;
using FluentValidation; 
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Combince.Modules.Ratings.Infrastructure;

public static class RatingsModuleExtensions
{
    public static IServiceCollection AddRatingsModule(this IServiceCollection services, IConfiguration configuration)
    {
        // SQL Server + transactional outbox (olaylar iş verisiyle aynı transaction'da yazılır, arka planda yayınlanır)
        services.AddModuleDbContext<RatingsDbContext>(configuration.GetConnectionString("DefaultConnection"));
        services.AddSingleton<ILocalizedMessageProvider, JsonMessageProvider>();
        services.AddScoped<IRatingsDbContext>(provider => provider.GetRequiredService<RatingsDbContext>());
        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(RatePostCommand).Assembly));
        services.AddScoped<Combince.Shared.Core.Contracts.IUserRatingLookup, Services.UserRatingLookup>();
        services.AddValidatorsFromAssembly(typeof(RatePostCommand).Assembly);

        return services;
    }
}