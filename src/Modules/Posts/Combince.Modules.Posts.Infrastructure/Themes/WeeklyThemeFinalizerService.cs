using Combince.Modules.Posts.Core.Features.Themes;
using Combince.Shared.Core.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Combince.Modules.Posts.Infrastructure.Themes;

/// <summary>
/// Arka planda biten haftaları kapatır: açılışta ve sonra 10 dakikada bir, son birkaç haftadan kazananı
/// seçilmemiş olanları seçer (sunucu hafta dönümünde kapalıysa da kaçırılmaz). Kapatma idempotent olduğu için
/// birden çok sunucu ya da aynı anda gelen bir istek sorun yaratmaz.
/// </summary>
public class WeeklyThemeFinalizerService : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(10);

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<WeeklyThemeFinalizerService> _logger;

    public WeeklyThemeFinalizerService(IServiceScopeFactory scopes, ILogger<WeeklyThemeFinalizerService> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Uygulama açılırken migration'ların bitmesine fırsat ver
        try { await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken); }
        catch (OperationCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await FinalizeEndedWeeksAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Haftalık tema kapatılamadı, sonraki turda tekrar denenecek");
            }

            try { await Task.Delay(Interval, stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }

    private async Task FinalizeEndedWeeksAsync(CancellationToken ct)
    {
        var (_, currentStart, _) = WeeklyThemeCatalog.ForInstant(DateTime.UtcNow);
        using var scope = _scopes.CreateScope();
        var finalizer = scope.ServiceProvider.GetRequiredService<WeeklyThemeFinalizer>();

        for (int i = BusinessRules.Themes.FinalizeLookbackWeeks; i >= 1; i--)
        {
            var result = await finalizer.FinalizeAsync(currentStart.AddDays(-7 * i), ct);
            if (result.WinnerUserId.HasValue && (DateTime.UtcNow - result.DecidedAt) < TimeSpan.FromMinutes(1))
                _logger.LogInformation("Haftalık tema #{Tag} kazananı seçildi: gönderi {PostId}", result.Tag, result.WinnerPostId);
        }
    }
}
