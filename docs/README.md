# مستندات فنی Toptec.Notifications

**نسخه محصول:** 0.1.0  
**وضعیت:** راهنمای پیاده‌سازی موجود و محدودیت‌های نسخه اول
**زبان مستندات:** فارسی  
**محل مستندات:** پوشه docs در مخزن Toptec.Notifications

## به این مخزن خوش آمدید

Toptec.Notifications یک کتابخانه قابل استفاده مجدد برای ثبت و ارسال اعلان‌هاست. در نسخه اول، ارسال واقعی فقط از طریق Telegram انجام می‌شود؛ اما قراردادهای عمومی برای کانال‌هایی مانند SMS و Email نیز تعریف می‌شوند تا اضافه کردن آن‌ها در آینده بدون تغییر اساسی در هسته سیستم ممکن باشد.

این محصول از نظر کد، Solution، نسخه‌بندی و انتشار NuGet مستقل است؛ اما در زمان اجرا به‌صورت یک کتابخانه داخل Process برنامه مصرف‌کننده، مانند Insurance AI، میزبانی می‌شود. هیچ سرویس اجرایی مستقل، Container جداگانه یا Worker CLI در نسخه اول وجود ندارد.

## نقشه راه مطالعه مستندات

| فایل | موضوع | مناسب برای |
|---|---|---|
| [TECHNICAL-DESIGN.md](TECHNICAL-DESIGN.md) | سند جامع طراحی فنی و معماری | همه اعضای تیم |
| [CORE-CONTRACTS.md](CORE-CONTRACTS.md) | مدل‌های Domain، قراردادهای Application و قواعد اعتبارسنجی هسته | توسعه‌دهندگان هسته |
| [FLUENT-DI-AND-INTEGRATION.md](FLUENT-DI-AND-INTEGRATION.md) | نصب Packageها، Fluent DI و استفاده در Insurance AI | توسعه‌دهندگان مصرف‌کننده |
| [DATABASE-OUTBOX-AND-MIGRATIONS.md](DATABASE-OUTBOX-AND-MIGRATIONS.md) | Outbox، تراکنش، Idempotency و Migration | توسعه‌دهندگان دیتابیس و Backend |
| [LOGGING-AND-ERROR-HANDLING.md](LOGGING-AND-ERROR-HANDLING.md) | لاگ‌ها، تست اتصال دیتابیس و مرز خطای Host | توسعه‌دهندگان و عملیات |
| [NUGET-VERSIONING-AND-TARGETS.md](NUGET-VERSIONING-AND-TARGETS.md) | پنج Package، انتشار خصوصی، نسخه‌بندی و Multi-Target | نگه‌داران کتابخانه |
| [TELEGRAM-AND-CHANNELS.md](TELEGRAM-AND-CHANNELS.md) | Telegram Provider، Proxy و قرارداد کانال‌ها | توسعه‌دهندگان Provider |
| [TESTING-DEPLOYMENT-AND-OPERATIONS.md](TESTING-DEPLOYMENT-AND-OPERATIONS.md) | تست، CI/CD، استقرار و عملیات | توسعه‌دهندگان و DevOps |
| [HOSTING-AND-RELEASE.md](HOSTING-AND-RELEASE.md) | پیاده‌سازی Task 4، Worker، Retry و انتشار | توسعه‌دهندگان و DevOps |
| [DECISIONS.md](DECISIONS.md) | فهرست تصمیمات قطعی و مرزهای نسخه اول | همه اعضای تیم |

## تصویر کلی معماری

~~~mermaid
flowchart TB
    subgraph Consumer["برنامه مصرف‌کننده — یک Process"]
        direction TB
        Business["منطق کسب‌وکار Insurance AI"]
        SDK["ClientSdk<br/>ثبت درخواست در Outbox با ADO.NET"]
        Hosting["Hosting<br/>BackgroundService"]
        App["Application<br/>پردازش و Dispatch"]
        Infra["Infrastructure<br/>ADO.NET و Telegram"]
        Business --> SDK
        Hosting --> App
        App --> Infra
    end

    DB[("دیتابیس مصرف‌کننده<br/>Schema: notifications")]
    TG["Telegram Bot API"]

    SDK --> DB
    Infra --> DB
    Infra --> TG

    classDef consumer fill:#e0f2fe,stroke:#0284c7,color:#0c4a6e,stroke-width:2px
    classDef sdk fill:#dcfce7,stroke:#16a34a,color:#14532d,stroke-width:2px
    classDef internal fill:#fef3c7,stroke:#d97706,color:#78350f,stroke-width:2px
    classDef external fill:#f3e8ff,stroke:#9333ea,color:#581c87,stroke-width:2px
    classDef database fill:#fee2e2,stroke:#dc2626,color:#7f1d1d,stroke-width:2px

    class Business,Hosting consumer
    class SDK sdk
    class App,Infra internal
    class DB database
    class TG external
~~~

## تصمیمات اصلی در یک نگاه

- پنج پروژه مستقل در Solution: Domain، Application، Infrastructure، Hosting و ClientSdk.
- هر پنج پروژه به‌صورت Private NuGet Package منتشر می‌شوند.
- فقط ClientSdk و Hosting نقطه ورود رسمی مصرف‌کننده هستند؛ Insurance AI فقط همین دو Package را مستقیماً Reference می‌کند.
- هر پنج پروژه از net8.0 و net10.0 پشتیبانی می‌کنند.
- نام Schema در نسخه اول ثابت و غیرقابل تنظیم است: notifications.
- Outbox در دیتابیس همان پروژه مصرف‌کننده قرار می‌گیرد.
- ClientSdk و Infrastructure از ADO.NET استفاده می‌کنند؛ Migration مستقل در database/migrations نگهداری می‌شود.
- SQL Migration فقط در database/migrations نگهداری می‌شود؛ CI همان فایل تست‌شده را منتشر و Deployment مصرف‌کننده آن را اجرا می‌کند.
- Hosting یک Class Library است و BackgroundService را داخل Host موجود Insurance AI اجرا می‌کند.
- Self-Healing، Supervisor، Worker مستقل، CLI و Docker مستقل در نسخه اول وجود ندارند.
- خطاهای BackgroundService باید در مرز خود سرویس مدیریت و ثبت شوند و به Host مصرف‌کننده انتشار پیدا نکنند.
- لاگ‌های راه‌اندازی، تست اتصال دیتابیس، بررسی Schema، پردازش و خطاهای Host باید از طریق ILogger و Categoryهای مشخص خود پکیج ثبت شوند.
- Telegram.Bot فقط در Infrastructure استفاده می‌شود.
- تنظیمات HTTP Proxy و SOCKS5 در سطح Telegram Provider هستند.
- هیچ API Endpoint، Authentication یا وابستگی به IdentityServer در محصول وجود ندارد.

## نکته مهم درباره وضعیت سند

چهار مرحله اصلی پیاده‌سازی شده‌اند. این اسناد نسخه فعلی را توضیح می‌دهند؛ قابلیت‌های آینده، محدودیت‌ها و موارد نیازمند تأیید محیط مقصد جداگانه مشخص شده‌اند. ساخت Package به معنی انتشار در Registry نیست. [README اصلی](../README.md) نقطه شروع نصب و [راهنمای Migration](../database/README.md) مرجع استقرار دیتابیس است.

## برنامه پیاده‌سازی

تقسیم کار نسخه اول به چهار تسک مستقل، ترتیب وابستگی و معیارهای پذیرش در [IMPLEMENTATION-PLAN.md](IMPLEMENTATION-PLAN.md) ثبت شده است.
