# Toptec.Notifications

کتابخانه مستقل اعلان‌های Toptec با معماری Clean Architecture و الگوی Outbox.

در نسخه اول، ارسال واقعی فقط از طریق Telegram انجام خواهد شد. قراردادهای عمومی برای کانال‌های آینده مانند SMS و Email در نظر گرفته می‌شوند. این محصول در زمان اجرا به‌صورت In-Process در Host مصرف‌کننده اجرا می‌شود و Microservice یا Worker مستقل نیست.

> **وضعیت فعلی:** قراردادهای هسته، Outbox و Persistence، Telegram Provider و Hosting/Fluent DI پیاده‌سازی شده‌اند. نسخه 0.1.0 برای Pack و بررسی انتشار آماده است؛ نتیجه CI راه‌دور و انتشار Registry جداگانه تأیید می‌شوند. [راهنمای Hosting](docs/HOSTING-AND-RELEASE.md) و [نمونه مصرف‌کننده](samples/Consumer/README.md).

## ساختار Solution

    Toptec.Notifications/
    ├── src/
    │   ├── Toptec.Notifications.Domain/
    │   ├── Toptec.Notifications.Application/
    │   ├── Toptec.Notifications.Infrastructure/
    │   ├── Toptec.Notifications.Hosting/
    │   └── Toptec.Notifications.ClientSdk/
    ├── tests/
    │   ├── Toptec.Notifications.UnitTests/
    │   ├── Toptec.Notifications.IntegrationTests/
    │   ├── Toptec.Notifications.ArchitectureTests/
    │   └── Toptec.Notifications.ClientSdk.Tests/
    ├── docs/
    ├── .github/workflows/
    ├── .gitlab-ci.yml
    ├── Directory.Build.props
    ├── Directory.Packages.props
    ├── global.json
    ├── NuGet.Config
    └── Toptec.Notifications.sln

## تصمیمات کلیدی

- پنج پروژه اصلی و پنج NuGet Package مستقل.
- فقط ClientSdk و Hosting ورودی رسمی مصرف‌کننده هستند.
- همه پروژه‌های اصلی و تست‌ها net8.0 و net10.0 را هدف می‌گیرند.
- Hosting یک Class Library است و BackgroundService را در Process مصرف‌کننده اجرا می‌کند.
- Outbox در دیتابیس مصرف‌کننده و در Schema ثابت notifications قرار می‌گیرد.
- ClientSdk و Infrastructure برای تمام عملیات SQL از ADO.NET استفاده می‌کنند و هیچ پکیجی به EF Core وابسته نیست.
- Migrationها در Infrastructure نگهداری و به‌صورت SQL Artifact تحویل می‌شوند؛ در Startup اجرا نمی‌شوند.
- Telegram.Bot فقط در Infrastructure مجاز است.
- خطای ثبت اعلان نباید عملیات کسب‌وکار را Rollback کند.
- تضمین ارسال خارجی At-Least-Once است، نه Exactly-Once.
- هیچ API Endpoint، Authentication، Worker مستقل یا Docker مستقل در محدوده نسخه اول نیست.

جزئیات معماری در پوشه [docs](docs/README.md) و قراردادهای هسته در [docs/CORE-CONTRACTS.md](docs/CORE-CONTRACTS.md) قرار دارند.

## پیش‌نیازها

- .NET SDK 10.0
- دسترسی به NuGet.org برای Restore وابستگی‌ها

## Build و Test

    dotnet restore Toptec.Notifications.sln
    dotnet build Toptec.Notifications.sln --configuration Release --no-restore
    dotnet test Toptec.Notifications.sln --configuration Release --no-build

## برنامه پیاده‌سازی

چهار مرحله و معیارهای پذیرش در [docs/IMPLEMENTATION-PLAN.md](docs/IMPLEMENTATION-PLAN.md) تعریف شده‌اند و هر مرحله به‌صورت یک GitHub Issue مستقل پیگیری می‌شود.
