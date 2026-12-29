using Combince.Shared.Messaging;
using Combince.Modules.Posts.Core.Abstractions;
using Combince.Modules.Posts.Core.Features.Posts.Commands;
using Combince.Modules.Posts.Core.Features.Posts.Queries.GetPosts;
using Combince.Modules.Posts.Core.Features.Themes;
using Combince.Modules.Posts.Infrastructure.Themes;
using Combince.Modules.Posts.Infrastructure.Media;
using Combince.Modules.Posts.Infrastructure.Moderation;
using Combince.Modules.Posts.Infrastructure.Persistence;
using Combince.Modules.Posts.Infrastructure.Services;
using Combince.Shared.Core.Contracts;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Combince.Modules.Posts.Infrastructure;

public static class PostsModuleExtensions
{
    public static IServiceCollection AddPostsModule(this IServiceCollection services, IConfiguration configuration)
    {
        // SQL Server + transactional outbox (olaylar iş verisiyle aynı transaction'da yazılır, arka planda yayınlanır)
        services.AddModuleDbContext<PostsDbContext>(configuration.GetConnectionString("DefaultConnection"));

        services.AddScoped<IPostsDbContext>(provider => provider.GetRequiredService<PostsDbContext>());

        services.AddHttpContextAccessor();
        services.Configure<MediaOptions>(configuration.GetSection(MediaOptions.SectionName));
        services.AddSingleton<VideoProcessor>();
        services.AddScoped<IMediaService, LocalMediaService>();
        services.AddScoped<IMediaUrlBuilder, MediaUrlBuilder>();
        services.AddScoped<IProfileImageStore, ProfileImageStore>();
        services.AddScoped<PostDtoEnricher>();
        services.AddScoped<IPostLookup, PostLookup>();
        // Görsel denetim: yerel çıplaklık modeli (ONNX). "MediaModeration:Enabled": false ile kapatılır.
        services.Configure<MediaModerationOptions>(configuration.GetSection(MediaModerationOptions.SectionName));
        services.AddSingleton<IMediaModerator, OnnxMediaModerator>();
        services.AddScoped<WeeklyThemeFinalizer>();
        services.AddScoped<ThemeResultMapper>();
        // Biten haftanın kazananını (rozet) kimse uygulamayı açmasa da zamanında seçer
        services.AddHostedService<WeeklyThemeFinalizerService>();
        services.AddSingleton<ILocalizedMessageProvider, JsonMessageProvider>();
        services.AddValidatorsFromAssembly(typeof(CreatePostCommand).Assembly);

        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(typeof(CreatePostCommand).Assembly);
        });

        return services;
    }
}
