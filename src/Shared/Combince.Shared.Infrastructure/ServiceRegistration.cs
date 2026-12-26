using Combince.Modules.Social.Infrastructure.Consumers;
using Combince.Modules.Users.Infrastructure.Messaging.Consumers;
using Combince.Shared.Core.Abstractions;
using Combince.Shared.Infrastructure.Messaging;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using StackExchange.Redis;
using ZiggyCreatures.Caching.Fusion; // Güncel namespace yapısı

namespace Combince.Shared.Infrastructure;

public static class ServiceRegistration
{
    public static IServiceCollection AddSharedInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {

        services.AddScoped<IEventBus, EventBus>();
        // 1. SQL Server Altyapısı
        var mssqlConnectionString = configuration.GetConnectionString("DefaultConnection");

        // 2. MongoDB Altyapısı
        var mongoConnectionString = configuration.GetConnectionString("MongoConnection");
        services.AddSingleton<IMongoClient>(_ => new MongoClient(mongoConnectionString));

        // 3. Redis ve FusionCache Altyapısı (L1/L2 Hibrit Önbellekleme)
        var redisConnectionString = configuration.GetConnectionString("RedisConnection");
        if (!string.IsNullOrEmpty(redisConnectionString))
        {
            var multiplexer = ConnectionMultiplexer.Connect(redisConnectionString);
            services.AddSingleton<IConnectionMultiplexer>(multiplexer);

            // En güncel ve hatasız FusionCache konfigürasyon yapısı:
            services.AddFusionCache()
                .WithOptions(options =>
                {
                    // Varsayılan süre ayarı artık bu nesne üzerinden yönetiliyor
                    options.DefaultEntryOptions = new FusionCacheEntryOptions
                    {
                        Duration = TimeSpan.FromMinutes(2)
                    };
                })
                .WithNewtonsoftJsonSerializer(); // Doğrudan extension metot ile serileştiriciyi bağlıyoruz
        }

        // 4. Mesaj kuyruğu (MassTransit)
        // Olaylar modüllerin outbox tablolarından OutboxProcessor ile buraya iletilir.
        // ConnectionStrings:RabbitMq tanımlıysa RabbitMQ (kalıcı kuyruk, birden çok API örneği, üretim),
        // değilse bellek içi taşıyıcı (geliştirme/test) kullanılır. Kod iki durumda da aynıdır.
        var rabbitConnectionString = configuration.GetConnectionString("RabbitMq");
        services.AddMassTransit(x =>
        {
            x.SetKebabCaseEndpointNameFormatter();
            x.AddConsumeObserver<Combince.Shared.Messaging.EventLoggingObserver>();
            // Sadece "Combince" ile başlayan projelerdeki tüketicileri tara
            x.AddConsumers(AppDomain.CurrentDomain.GetAssemblies()
                .Where(a => a.FullName != null && a.FullName.StartsWith("Combince"))
                .ToArray());

            void ConfigureReliability(IBusFactoryConfigurator cfg)
            {
                // Geçici hata (kilitlenme, bağlantı kopması) -> kısa aralıklarla tekrar dene.
                // Hâlâ olmuyorsa mesaj dakikalar sonra yeniden teslim edilir; tüketiciler Inbox ile idempotenttir.
                cfg.UseDelayedRedelivery(r => r.Intervals(TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(10)));
                cfg.UseMessageRetry(r => r.Exponential(5, TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(200)));
            }

            if (!string.IsNullOrWhiteSpace(rabbitConnectionString))
            {
                x.AddDelayedMessageScheduler();
                x.UsingRabbitMq((context, cfg) =>
                {
                    cfg.Host(new Uri(rabbitConnectionString));
                    cfg.UseDelayedMessageScheduler();
                    ConfigureReliability(cfg);
                    cfg.ConfigureEndpoints(context);
                });
            }
            else
            {
                x.AddDelayedMessageScheduler();
                x.UsingInMemory((context, cfg) =>
                {
                    cfg.UseDelayedMessageScheduler();
                    ConfigureReliability(cfg);
                    cfg.ConfigureEndpoints(context);
                });
            }
        });

        return services;
    }
}