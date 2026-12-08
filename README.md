# Toptec.Notifications

[![CI](https://github.com/HamedSanaei/Toptec.Notifications/actions/workflows/ci.yml/badge.svg)](https://github.com/HamedSanaei/Toptec.Notifications/actions/workflows/ci.yml)

کتابخانه مستقل و قابل استفاده مجدد Toptec برای ثبت پایدار و ارسال غیرهم‌زمان اعلان‌ها با **Clean Architecture، SQL Server Outbox و ADO.NET**. این کتابخانه در Process برنامه مصرف‌کننده (مانند Insurance AI) اجرا می‌شود؛ سرویس مستقل، API، CLI یا Container اختصاصی ندارد.

| مشخصه | وضعیت نسخه 0.1.0 |
|---|---|
| Target Framework | net8.0 و net10.0 |
| Persistence | Microsoft.Data.SqlClient / ADO.NET در ClientSdk و Infrastructure |
| ORM | ندارد؛ هیچ وابستگی مستقیم یا انتقالی به EF Core |
| Schema / Payload | هر دو نسخه 1، مستقل از نسخه NuGet |
| Provider واقعی | Telegram (TextContent)، Direct / HTTP Proxy / SOCKS5 |
| کانال‌های آینده | قرارداد SMS، Email و Push؛ بدون Sender داخلی |
| تضمین تحویل | At-Least-Once؛ نه Exactly-Once |
| Migration | SQL نسخه‌بندی‌شده، Idempotent و مستقل از Runtime |

پنج Package نسخه 0.1.0 قابل Build و Pack هستند. وضعیت CI از Badge و [Actions](https://github.com/HamedSanaei/Toptec.Notifications/actions) قابل مشاهده است؛ انتشار Registry و تأیید Telegram واقعی در محیط مقصد جداگانه انجام می‌شوند.

## معماری و مسیر داده

~~~mermaid
flowchart LR
    subgraph Host["Consumer Host — In-process"]
        B["Business operation"]
        SDK["ClientSdk<br/>ADO.NET Publisher"]
        W["Hosting<br/>BackgroundService"]
        A["Application<br/>Dispatch + Retry"]
        I["Infrastructure<br/>ADO.NET Store + Telegram"]
        B -->|After business commit| SDK
        W --> A --> I
    end
    DB[("SQL Server<br/>notifications.OutboxMessages<br/>SchemaVersions")]
    TG["Telegram Bot API"]
    M["External deployment<br/>V001 SQL migration"]
    SDK -->|INSERT / Idempotency| DB
    I -->|Claim / Fenced update| DB
    I -->|Send text| TG
    M -.->|Apply before startup| DB
    classDef host fill:#dbeafe,stroke:#2563eb,color:#1e3a8a
    classDef persist fill:#dcfce7,stroke:#16a34a,color:#14532d
    classDef ext fill:#f3e8ff,stroke:#9333ea,color:#581c87
    classDef deploy fill:#fef3c7,stroke:#d97706,color:#78350f
    class B,W,A host
    class SDK,I,DB persist
    class TG ext
    class M deploy
~~~

| Package | مسئولیت | وابستگی پروژه‌ای |
|---|---|---|
| Domain | مدل‌ها، Value Objectها، Payload و نتیجه Publish | ندارد |
| Application | قرارداد Store، Dispatcher، Retry Policy و نتیجه Delivery | Domain |
| ClientSdk | ثبت DI و Publisher مستقل ADO.NET | Domain |
| Infrastructure | Store اتمیک SQL، Schema Probe و Telegram Provider | Domain، Application |
| Hosting | Fluent DI و BackgroundService | Application، ClientSdk، Infrastructure |

## نصب و راه‌اندازی سریع

### ۱. آماده‌سازی دیتابیس

اسکریپت [V001__InitialOutbox.sql](database/migrations/V001__InitialOutbox.sql) را روی **دیتابیس مصرف‌کننده** با حساب دارای مجوز DDL و خارج از تراکنش موجود اجرا کنید. ابتدا نام دیتابیس و Backup را بررسی کنید. نمونه Windows integrated authentication:

~~~powershell
sqlcmd -S "<server>" -d "<consumer-database>" -E -b -i database/migrations/V001__InitialOutbox.sql
~~~

اسکریپت در Schema ثابت notifications دو جدول OutboxMessages و SchemaVersions را ایجاد می‌کند. اجرای دوباره روی ساختار سازگار نسخه ۱ داده‌ها را تغییر نمی‌دهد. Schemaهای ناقص یا ناسازگار رد می‌شوند. Runtime هیچ DDL یا Migration اجرا نمی‌کند. راهنمای کامل: [database/README.md](database/README.md).

### ۲. نصب پکیج‌ها

پس از آماده شدن Feed خصوصی یا خروجی Pack محلی، فقط دو Package رسمی را در Host نصب کنید:

~~~bash
dotnet add package Toptec.Notifications.ClientSdk --version 0.1.0
dotnet add package Toptec.Notifications.Hosting --version 0.1.0
~~~

برای برنامه‌ای که فقط اعلان ثبت می‌کند ClientSdk کافی است؛ Hosting و Provider برای پردازش لازم‌اند.

### ۳. ثبت Fluent DI در Host

~~~csharp
using Toptec.Notifications.ClientSdk.DependencyInjection;
using Toptec.Notifications.Hosting.DependencyInjection;

builder.Services
    .AddToptecNotifications(o =>
    {
        o.SourceSystem = "InsuranceAI";
        o.ConnectionString = builder.Configuration
            .GetConnectionString("Notifications")!;
        o.Enqueue.Timeout = TimeSpan.FromSeconds(5);
    })
    .AddBackgroundProcessing(o =>
    {
        o.Enabled = true;
        o.BatchSize = 20;
        o.MaxConcurrency = 2;
        o.PollingInterval = TimeSpan.FromSeconds(5);
        o.LeaseDuration = TimeSpan.FromMinutes(2);
    })
    .AddTelegram(o =>
    {
        o.BotToken = builder.Configuration["Notifications:Telegram:BotToken"]!;
        o.DefaultChatId = builder.Configuration["Notifications:Telegram:DefaultChatId"];
    });
~~~

Connection String، Bot Token و Proxy Password را از Secret Store یا Environment Variable تأمین کنید. Replicaهای یک SourceSystem باید نام دقیق و تنظیمات Provider یکسان داشته باشند. SourceSystemهای متفاوت نباید فقط از نظر Case یا Collation دیتابیس متفاوت باشند.

### ۴. انتشار اعلان

در سرویس مصرف‌کننده INotificationPublisher را از DI دریافت کنید و **پس از Commit عملیات کسب‌وکار** فراخوانی کنید:

~~~csharp
using Toptec.Notifications.ClientSdk.Abstractions;
using Toptec.Notifications.Domain.Abstractions;
using Toptec.Notifications.Domain.Entities;
using Toptec.Notifications.Domain.Enums;

var result = await publisher.PublishAsync(new NotificationMessage
{
    Channel = NotificationChannel.Telegram,
    Content = new TextContent("Payment received."),
    IdempotencyKey = $"payment:{paymentId}:received",
    CorrelationId = $"payment:{paymentId}"
}, cancellationToken);
~~~

| نتیجه | معنی |
|---|---|
| Queued | ثبت درخواست جدید تأیید شده است؛ هنوز ارسال نشده |
| AlreadyExists | همین درخواست قبلاً ثبت شده است |
| IdempotencyConflict | همان کلید با Payload متفاوت استفاده شده |
| Failed | ثبت تأیید نشده؛ ممکن است نتیجه مبهم باشد |

کلید را برای Retry همان رخداد ثابت نگه دارید. خطای I/O ثبت اعلان به Failed تبدیل می‌شود؛ ورودی نامعتبر یا Cancellation فراخواننده ممکن است Exception ایجاد کند. Outbox از تراکنش کسب‌وکار مستقل است؛ شکست ثبت اعلان فروش را Rollback نمی‌کند، اما فاصله Commit فروش تا Publish باید توسط مصرف‌کننده Reconcile شود.

## چرخه پردازش و محدودیت‌ها

~~~mermaid
stateDiagram-v2
    [*] --> Pending
    Pending --> Processing: Atomic claim
    Processing --> Processing: Reclaim expired lease
    Processing --> RetryScheduled: Transient failure
    RetryScheduled --> Processing: Due retry
    Processing --> Sent: Provider acknowledged
    Processing --> DeadLetter: Permanent / exhausted / invalid payload
    Sent --> [*]
    DeadLetter --> [*]
~~~

Claim با Transaction کوتاه، LockToken جدید و ساعت UTC دیتابیس انجام می‌شود. هیچ ارسال HTTP داخل Transaction نیست. تغییر وضعیت فقط با SourceSystem، Token و Lease معتبر مجاز است. Retry با Backoff و RetryAfter مدیریت می‌شود؛ توقف بین پذیرش Provider و ثبت Sent ممکن است به ارسال تکراری منجر شود. پاک‌سازی خودکار، بازپخش DeadLetter و تمدید Lease در نسخه اول وجود ندارند. برای Retention و مانیتورینگ عملیاتی سیاست مستقل تعریف کنید.

## توسعه، Build و تست

پیش‌نیاز: .NET SDK 10 مطابق global.json، Runtimeهای .NET 8 و 10، Python 3 برای بررسی بسته‌ها، دسترسی NuGet و SQL Server تستی (SQL Server 2022 در CI تست شده است؛ نسخه‌های دیگر نیازمند اعتبارسنجی هستند).

~~~powershell
dotnet restore Toptec.Notifications.sln
dotnet build Toptec.Notifications.sln -c Release --no-restore
$env:TOPTEC_NOTIFICATIONS_TEST_CONNECTION_STRING = 'Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=true;TrustServerCertificate=true'
dotnet test Toptec.Notifications.sln -c Release --no-build
dotnet pack Toptec.Notifications.sln -c Release --no-build -o artifacts/packages
python scripts/verify-packages.py artifacts/packages
$cache = "artifacts/consumer-cache-$([Guid]::NewGuid().ToString('N'))"
dotnet restore samples/Consumer/Consumer.csproj --packages $cache
dotnet build samples/Consumer/Consumer.csproj -c Release --no-restore
python scripts/verify-no-ef.py
~~~

تست‌های SQL با دیتابیس موقت اجرا می‌شوند؛ بدون Connection String تست‌های وابسته به SQL Skip می‌شوند و نتیجه کامل محسوب نمی‌شود. از دیتابیس Production برای تست استفاده نکنید. CI هر دو Framework را Build/Test می‌کند، پنج Package و XML Documentation را اعتبارسنجی می‌کند، نمونه Consumer را با Cache تازه می‌سازد و SQL نسخه‌بندی‌شده را در artifacts/packages/migrations منتشر می‌کند.

## ساختار ریپازیتوری

~~~text
src/                         Five runtime libraries
tests/                       Unit, architecture, integration, SDK tests
database/migrations/         Versioned SQL source of truth
database/README.md           Deployment and compatibility guide
samples/Consumer/            Package-based consumer sample
scripts/                     Package and dependency verification
docs/                        Persian technical documentation
.github/workflows/ci.yml     GitHub CI
.gitlab-ci.yml                GitLab CI configuration
Directory.Build.props        Multi-target, XML documentation, warnings as errors
Directory.Packages.props     Central package management
~~~

## مستندات

| سند | محتوا |
|---|---|
| [راهنمای مستندات](docs/README.md) | نقشه مطالعه و وضعیت فعلی |
| [طراحی فنی](docs/TECHNICAL-DESIGN.md) | معماری و مرز وابستگی‌ها |
| [قراردادهای هسته](docs/CORE-CONTRACTS.md) | مدل‌ها و قواعد |
| [Fluent DI و Integration](docs/FLUENT-DI-AND-INTEGRATION.md) | نصب، تنظیم و Publish |
| [دیتابیس و Migration](docs/DATABASE-OUTBOX-AND-MIGRATIONS.md) | SQL، Idempotency، Lease و Schema |
| [Telegram](docs/TELEGRAM-AND-CHANNELS.md) | مقصد، Proxy، Retry و Secretها |
| [Hosting](docs/HOSTING-AND-RELEASE.md) | چرخه پردازش و انتشار |
| [Logging](docs/LOGGING-AND-ERROR-HANDLING.md) | EventId و مدیریت خطا |
| [NuGet](docs/NUGET-VERSIONING-AND-TARGETS.md) | نسخه‌بندی و وابستگی‌ها |
| [تست و عملیات](docs/TESTING-DEPLOYMENT-AND-OPERATIONS.md) | CI و استقرار |
| [تصمیمات معماری](docs/DECISIONS.md) | ADRها |
| [برنامه پیاده‌سازی](docs/IMPLEMENTATION-PLAN.md) | چهار مرحله و معیار پذیرش |
| [نمونه مصرف‌کننده](samples/Consumer/README.md) | اجرای محلی از Package |
