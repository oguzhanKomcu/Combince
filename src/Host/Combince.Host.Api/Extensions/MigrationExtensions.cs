using Combince.Modules.PostComments.Infrastructure.Persistence;
using Combince.Modules.Posts.Infrastructure.Persistence;
using Combince.Modules.Ratings.Infrastructure.Persistence;
using Combince.Modules.Social.Infrastructure.Persistence;
using Combince.Modules.Users.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Combince.Host.Api.Extensions;

public static class MigrationExtensions
{
    public static async Task ApplyMigrationsAsync(this WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        var logger = services.GetRequiredService<ILogger<WebApplication>>();

        var dbContexts = new List<DbContext>
        {
            services.GetRequiredService<UsersDbContext>(),
            services.GetRequiredService<PostsDbContext>(),
            services.GetRequiredService<PostCommentsDbContext>(),
            services.GetRequiredService<RatingsDbContext>(),
            services.GetRequiredService<SocialDbContext>()
        };

        logger.LogInformation("Applying pending migrations for all modules...");

        foreach (var context in dbContexts)
        {
            var contextName = context.GetType().Name;
            logger.LogInformation("Migrating database associated with context {ContextName}...", contextName);

            // Retry policy for waiting for SQL Server container
            int retries = 15;
            int delayMs = 3000;
            for (int i = 0; i < retries; i++)
            {
                try
                {
                    await context.Database.MigrateAsync();
                    logger.LogInformation("Context {ContextName} successfully migrated.", contextName);
                    break;
                }
                catch (Exception ex)
                {
                    logger.LogWarning("Migration failed for context {ContextName} on attempt {Attempt}/{MaxRetries}. Retrying in {DelayMs}ms... Error: {Message}", 
                        contextName, i + 1, retries, delayMs, ex.Message);
                    
                    if (i == retries - 1)
                    {
                        logger.LogError(ex, "Failed to apply migrations for context {ContextName} after {MaxRetries} attempts.", contextName, retries);
                        throw;
                    }
                    await Task.Delay(delayMs);
                }
            }
        }
        logger.LogInformation("All database migrations applied successfully.");
    }
}
