using MassTransit;
using Microsoft.Extensions.Logging;

namespace Combince.Shared.Messaging;

/// <summary>
/// Her işlenen olayı tek satırla loglar: hangi olay, hangi tüketici kuyruğu, ne kadar sürdü.
/// Üretimde olay akışını izlemek ve hata ayıklamak için (log toplama aracında "event" ile aranabilir).
/// </summary>
public sealed class EventLoggingObserver : IConsumeObserver
{
    private readonly ILogger<EventLoggingObserver> _logger;
    public EventLoggingObserver(ILogger<EventLoggingObserver> logger) => _logger = logger;

    public Task PreConsume<T>(ConsumeContext<T> context) where T : class => Task.CompletedTask;

    public Task PostConsume<T>(ConsumeContext<T> context) where T : class
    {
        var elapsed = context.SentTime.HasValue ? (DateTime.UtcNow - context.SentTime.Value).TotalMilliseconds : 0;
        _logger.LogInformation("[event] {Event,-38} -> {Consumer,-30} {Elapsed,5:0} ms",
            typeof(T).Name.Replace("IntegrationEvent", ""), Endpoint(context), elapsed);
        return Task.CompletedTask;
    }

    public Task ConsumeFault<T>(ConsumeContext<T> context, Exception exception) where T : class
    {
        _logger.LogWarning(exception, "[event] {Event} -> {Consumer} BAŞARISIZ (tekrar denenecek)",
            typeof(T).Name.Replace("IntegrationEvent", ""), Endpoint(context));
        return Task.CompletedTask;
    }

    private static string Endpoint(ConsumeContext context) =>
        context.ReceiveContext.InputAddress?.AbsolutePath.Trim('/') ?? "?";
}
