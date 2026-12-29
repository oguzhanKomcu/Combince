# Combince — Fotpu backend

Fotpu (genel amaçlı fotoğraf/video sosyal uygulaması) için .NET 10 modüler monolit. Mobil istemci: `../app` — bkz. `../app/CLAUDE.md`.

- Dil: kullanıcıyla **Türkçe** konuş. Kod, commit mesajı ve tanımlayıcılar İngilizce.
- API dokümanı: `api_documentation.md` — yeni/değişen endpoint'i buraya da yaz.

## Teknoloji

.NET 10, EF Core 10 (SQL Server; lokalde LocalDB), MediatR (CQRS), FluentValidation, MassTransit (lokalde in-memory, prod'da RabbitMQ), outbox/inbox, `IMemoryCache`/Redis.

## Yapı

- `src/Host/Combince.Host.Api` — başlangıç projesi, controller'lar, `appsettings.json`
- `src/Gateway/` — API gateway
- `src/Modules/<Modül>/` — `Posts`, `Ratings`, `Interactions`, `PostComments`, `Social`, `Users`; her modül:
  - `*.Core` — `Entities/`, `Features/` (Commands/Queries + handler + validator), `Abstractions/` (ör. `IPostsDbContext`), `Common/` (`Result<T>`)
  - `*.Infrastructure` — `Persistence/` (DbContext), `Migrations/`, `Messaging/` (consumer'lar), arka plan servisleri, `<Modül>ModuleExtensions.cs` (DI kaydı)
- `src/Shared/` — `Shared.Core` (`Contracts/BusinessRules.cs` = tüm limitler/sabitler), `Shared.Infrastructure`, `Shared.Messaging` (entegrasyon event'leri)
- `tests/Combince.Api.Tests` — `ApiFactory` ile uçtan uca entegrasyon testleri

## Mimari kurallar

- Modüller birbirinin DbContext'ine/entity'sine erişmez; iletişim entegrasyon event'leri veya `Shared` içindeki arayüzlerle (ör. `IUserSummaryLookup`).
- İş mantığı `Core/Features` içindeki MediatR handler'larında; controller ince kalır, `Result<T>` döner.
- Sayısal kurallar (limit, min oy, cache süresi) koda gömülmez, `BusinessRules`'a eklenir.
- Puan/beğeni gibi yan etkiler event ile (outbox); consumer'lar idempotent olmalı.
- Global `IsActive` query filter var; silinmiş kayıtları görmek gerekiyorsa bilerek kapat.
- Zamanlar UTC; sıralama dönemleri Türkiye takvimine göre (UTC+3, hafta pazartesi başlar). DB'den okunan `DateTime`'ı `SpecifyKind(Utc)` ile işaretle.
- Yeni özellikte test yaz (`tests/Combince.Api.Tests`).

## Çalıştırma (lokal)

İlk kurulumda görsel denetim modelini indir (87 MB, git'te yok; yoksa denetim kapalı çalışır ve `NsfwClassifierTests` düşer):

```powershell
powershell -File models/download-models.ps1
```

```powershell
$env:ASPNETCORE_URLS = 'http://localhost:5041'
$env:Media__PublicBaseUrl = 'http://localhost:5041'   # cihazlar adb reverse tcp:5041 ile ulaşır
dotnet run --project src/Host/Combince.Host.Api --no-launch-profile
```

Veritabanı LocalDB; migration'lar açılışta uygulanabilir (ApplyMigrations). Docker ile tam yığın: `docker-compose.yml` (SQL Server, Redis, RabbitMQ).

## Build / test

```powershell
dotnet build Combince.slnx
dotnet test Combince.slnx
```

- Çalışan backend DLL'leri kilitler: build/test öncesi durdur.

## Migration

```powershell
dotnet ef migrations add <Ad> --project src/Modules/<Modül>/Combince.Modules.<Modül>.Infrastructure --startup-project src/Host/Combince.Host.Api --context <Modül>DbContext
```

## Git

- Varsayılan branch `master`. Her iş yeni bir feature branch'te; commit serbest, **push ve merge sadece açık onayla**.
- Parola/anahtar içeren dosyaları commit'leme; `appsettings.json` değişikliklerini commit öncesi kontrol et.
