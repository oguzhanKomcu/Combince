using Combince.Shared.Messaging;
using Combince.Modules.Users.Core.Abstractions;
using Combince.Modules.Users.Core.Features.Users.Commands.RegisterUser;
using Combince.Modules.Users.Infrastructure.Consumers;
using Combince.Modules.Users.Infrastructure.Persistence;
using Combince.Modules.Users.Infrastructure.PipelineBehaviors;
using Combince.Modules.Users.Infrastructure.Security;
using Combince.Modules.Users.Infrastructure.Services;
using FluentValidation;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Combince.Modules.Users.Infrastructure;

public static class UsersModuleExtensions
{
    public static IServiceCollection AddUsersModule(this IServiceCollection services, IConfiguration configuration)
    {
        // SQL Server + transactional outbox (olaylar iş verisiyle aynı transaction'da yazılır, arka planda yayınlanır)
        services.AddModuleDbContext<UsersDbContext>(configuration.GetConnectionString("DefaultConnection"));

        services.AddScoped<IUsersDbContext>(provider => provider.GetRequiredService<UsersDbContext>());
        services.AddScoped<IPasswordHasher, PasswordHasher>();
        services.AddScoped<IJwtTokenService, JwtTokenService>();
        services.AddSingleton<IGoogleTokenVerifier, GoogleTokenVerifier>();
        services.AddSingleton<ILocalizedMessageProvider, JsonMessageProvider>();
        services.AddScoped<IUserValidationService, UserValidationService>();
        services.AddScoped<Combince.Shared.Core.Contracts.IUserSummaryLookup, Services.UserSummaryLookup>();

        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(typeof(RegisterUserCommand).Assembly);
            cfg.AddOpenBehavior(typeof(ValidationBehavior<,>));
        });

        services.AddValidatorsFromAssembly(typeof(RegisterUserCommand).Assembly);

        return services;
    }
}