# نصب و استفاده از Notifications در پروژه مصرف‌کننده

## ۱. هدف

این سند نشان می‌دهد یک پروژه مانند Insurance AI چگونه Notifications را نصب و پیکربندی می‌کند، BackgroundService را داخل Host موجود اجرا می‌کند و از ClientSdk برای انتشار پیام استفاده می‌کند.

مصرف‌کننده نباید با جزئیات داخلی ADO.NET، Repository، Telegram.Bot یا پردازش Outbox درگیر شود.

## ۲. دو Package رسمی مصرف‌کننده

Insurance AI فقط این دو Package را مستقیماً Reference می‌کند:

| Package | محل Reference | وظیفه |
|---|---|---|
| Toptec.Notifications.ClientSdk | پروژه Application مصرف‌کننده | انتشار اعلان و ثبت Outbox |
| Toptec.Notifications.Hosting | پروژه Host اجرایی، مانند API | اجرای BackgroundService و ثبت Providerها |

سه Package دیگر نیز در Private NuGet Registry منتشر می‌شوند، اما به‌صورت وابستگی انتقالی دریافت می‌شوند: Domain، Application و Infrastructure.

## ۳. نمودار نصب Packageها

~~~mermaid
flowchart TB
    ConsumerApp["InsuranceAI.Application"]
    ConsumerHost["InsuranceAI.API"]
    SDK["ClientSdk<br/>Package مستقیم"]
    Hosting["Hosting<br/>Package مستقیم"]
    Domain["Domain<br/>وابستگی انتقالی"]
    App["Notifications.Application<br/>وابستگی انتقالی"]
    Infra["Infrastructure<br/>وابستگی انتقالی"]

    ConsumerApp --> SDK
    ConsumerHost --> Hosting
    SDK --> Domain
    Hosting --> SDK
    Hosting --> App
    Hosting --> Infra
    App --> Domain
    Infra --> App

    classDef direct fill:#dcfce7,stroke:#16a34a,color:#14532d,stroke-width:2px
    classDef transitive fill:#fef3c7,stroke:#d97706,color:#78350f,stroke-width:2px
    classDef consumer fill:#dbeafe,stroke:#2563eb,color:#1e3a8a,stroke-width:2px

    class ConsumerApp,ConsumerHost consumer
    class SDK,Hosting direct
    class Domain,App,Infra transitive
~~~

## ۴. نسخه Packageها

نسخه Release اول 0.1.0 و نسخه فعلی 0.1.1 است. نسخه‌ها باید با هم هماهنگ باشند تا مجموعه وابستگی‌ها از یک Release سازگار دریافت شود.

در Directory.Packages.props پروژه مصرف‌کننده:

~~~xml
<Project>
  <ItemGroup>
    <PackageVersion Include="Toptec.Notifications.ClientSdk"
                    Version="0.1.1" />
    <PackageVersion Include="Toptec.Notifications.Hosting"
                    Version="0.1.1" />
  </ItemGroup>
</Project>
~~~

در پروژه Application:

~~~xml
<ItemGroup>
  <PackageReference Include="Toptec.Notifications.ClientSdk" />
</ItemGroup>
~~~

در پروژه Host اجرایی:

~~~xml
<ItemGroup>
  <PackageReference Include="Toptec.Notifications.Hosting" />
</ItemGroup>
~~~

Packageهای داخلی نباید به‌صورت مستقیم در Insurance AI نصب شوند؛ وابستگی‌های آن‌ها از Metadata پکیج‌های رسمی دریافت می‌شوند.

## ۵. طراحی Fluent Dependency Injection

نقطه ورود عمومی در ClientSdk تعریف می‌شود و یک NotificationsBuilder برمی‌گرداند. متدهای تکمیلی در Hosting به‌صورت Extension Method روی همان Builder تعریف می‌شوند.

~~~mermaid
flowchart LR
    Services["IServiceCollection"]
    Add["AddToptecNotifications"]
    Builder["NotificationsBuilder"]
    Processing["AddBackgroundProcessing"]
    Telegram["AddTelegram"]
    Result["ثبت سرویس‌ها در DI"]

    Services --> Add --> Builder --> Processing --> Telegram --> Result

    classDef start fill:#dbeafe,stroke:#2563eb,color:#1e3a8a,stroke-width:2px
    classDef builder fill:#dcfce7,stroke:#16a34a,color:#14532d,stroke-width:2px
    classDef finish fill:#fef3c7,stroke:#d97706,color:#78350f,stroke-width:2px

    class Services,Add start
    class Builder,Processing,Telegram builder
    class Result finish
~~~

### نمونه پیکربندی کامل

نمونه زیر قرارداد Fluent پیاده‌سازی‌شده است؛ namespaceهای ClientSdk.DependencyInjection و Hosting.DependencyInjection لازم‌اند. برای ProxyType از Infrastructure.Telegram (وابستگی انتقالی) استفاده کنید. [جزئیات Task 4](HOSTING-AND-RELEASE.md).

~~~csharp
services
    .AddToptecNotifications(options =>
    {
        options.SourceSystem = "InsuranceAI";

        options.ConnectionString =
            configuration.GetConnectionString("DefaultConnection")!;

        options.Enqueue.Timeout = TimeSpan.FromSeconds(5);
    })
    .AddBackgroundProcessing(options =>
    {
        options.Enabled = true;
        options.BatchSize = 20;
        options.MaxConcurrency = 2;
        options.PollingInterval = TimeSpan.FromSeconds(5);
        options.LeaseDuration = TimeSpan.FromMinutes(2);

        options.Retry.MaxAttempts = 8;
        options.Retry.InitialDelay = TimeSpan.FromSeconds(30);
        options.Retry.MaxDelay = TimeSpan.FromMinutes(30);
    })
    .AddTelegram(options =>
    {
        options.BotToken =
            configuration["Notifications:Telegram:BotToken"]!;

        options.DefaultChatId =
            configuration["Notifications:Telegram:DefaultChatId"]!;

        options.Proxy.Type = ProxyType.Socks5;
        options.Proxy.Host =
            configuration["Notifications:Telegram:Proxy:Host"];

        options.Proxy.Port = 1080;
    });
~~~

### مسئولیت متدها

| متد | مسئولیت | Package |
|---|---|---|
| AddToptecNotifications | تنظیم SourceSystem، Connection String و ثبت Publisher/Outbox Writer | ClientSdk |
| AddBackgroundProcessing | تنظیم Polling، Batch، Concurrency و ثبت BackgroundService | Hosting |
| AddTelegram | تنظیم Bot، Default Chat ID و Proxy و ثبت Provider | Hosting |

### ساختار Builder و محل Extension Methodها

کلاس Builder در ClientSdk تعریف می‌شود تا Hosting بدون معکوس کردن وابستگی، متدهای تکمیلی را به آن اضافه کند.

~~~csharp
public sealed class NotificationsBuilder
{
    public IServiceCollection Services { get; }

    internal NotificationsBuilder(IServiceCollection services)
    {
        Services = services;
    }
}
~~~

امضای متدهای تکمیلی به شکل زیر است:

~~~csharp
// ClientSdk
AddToptecNotifications(
    this IServiceCollection services,
    Action<NotificationsOptions> configure)
    : NotificationsBuilder;

// Hosting
AddBackgroundProcessing(
    this NotificationsBuilder builder,
    Action<BackgroundProcessingOptions> configure)
    : NotificationsBuilder;

AddTelegram(
    this NotificationsBuilder builder,
    Action<TelegramOptions> configure)
    : NotificationsBuilder;
~~~

متد اول در ClientSdk قرار دارد. دو متد بعدی Extension Methodهای Hosting هستند. هر متد همان Builder را برمی‌گرداند تا زنجیره Fluent حفظ شود.

### نکات قرارداد Fluent

- Schema در Optionها وجود ندارد؛ در نسخه اول ثابت و برابر notifications است.
- Connection String و اطلاعات حساس از سمت مصرف‌کننده تأمین می‌شوند.
- Default Chat ID در تنظیمات Telegram Provider قرار دارد.
- AddBackgroundProcessing باید از ثبت تکراری BackgroundService جلوگیری کند.
- ثبت سرویس‌ها نباید در زمان فراخوانی DI به دیتابیس متصل شود.
- تست اتصال دیتابیس و بررسی Schema در چرخه اجرای BackgroundService و به‌صورت Async انجام می‌شوند.
- متدها نباید تنظیمات عمومی Host مصرف‌کننده را تغییر دهند.

## ۶. محل ثبت DI

Fluent Registration باید در Composition Root برنامه مصرف‌کننده انجام شود؛ یعنی در پروژه‌ای که Host را اجرا می‌کند. در معماری معمول Insurance AI این محل پروژه API است، حتی اگر هیچ Endpoint جدیدی برای Notifications ساخته نشود.

ClientSdk در پروژه Application مصرف‌کننده Reference می‌شود تا Use Caseها بتوانند قرارداد Publisher را تزریق کنند.

## ۷. انتشار پیام از Application مصرف‌کننده

~~~csharp
public sealed class SaleNotificationHandler
{
    private readonly INotificationPublisher _publisher;

    public SaleNotificationHandler(
        INotificationPublisher publisher)
    {
        _publisher = publisher;
    }

    public async Task NotifySaleCreatedAsync(
        Guid saleId,
        string message,
        CancellationToken cancellationToken)
    {
        var result = await _publisher.PublishAsync(
            new NotificationMessage
            {
                Channel = NotificationChannel.Telegram,
                Content = new TextContent(message),
                IdempotencyKey = $"sale-{saleId}-created"
            },
            cancellationToken);

        // نتیجه باید توسط مصرف‌کننده بررسی و در صورت نیاز ثبت شود.
        // Failed به معنی شکست ثبت Outbox است، نه شکست فروش.
    }
}
~~~

در سناریوی اعلان فروش بیمه، متن اعلان باید هر دو مقدار «حق‌بیمه» و «مبلغ واقعی پرداخت‌شده» را شامل شود. استخراج، محاسبه و قالب‌بندی این دو مقدار بر عهده Insurance AI است؛ Notifications این اطلاعات را به‌عنوان محتوای عمومی دریافت، ذخیره و ارسال می‌کند و منطق بیمه‌ای آن‌ها را تفسیر نمی‌کند.

اگر Recipient صریح مشخص نشود، Telegram Provider از Default Chat ID استفاده می‌کند. اگر Recipient در پیام مشخص شده باشد، مقصد صریح بر مقصد پیش‌فرض اولویت دارد.

## ۸. معنی نتیجه PublishAsync

| نتیجه | معنی |
|---|---|
| Queued | درخواست با موفقیت در Outbox ثبت شده است |
| AlreadyExists | درخواست با همان کلید و محتوای یکسان قبلاً ثبت شده است |
| Failed | ثبت Outbox ناموفق بوده است |
| IdempotencyConflict | کلید یکسان با محتوای متفاوت استفاده شده است |

Queued به معنی ارسال موفق Telegram نیست؛ فقط یعنی درخواست برای پردازش بعدی ذخیره شده است.

## ۹. استقلال از تراکنش فروش

PublishAsync تراکنش فروش را به اشتراک نمی‌گذارد و باعث Commit یا Rollback آن نمی‌شود. اگر Outbox Write شکست بخورد، ClientSdk نتیجه Failed و Log مناسب ارائه می‌دهد؛ هیچ Retry یا Recovery خودکاری برای ثبت Outbox انجام نمی‌دهد. Recovery و تلاش مجدد در صورت نیاز، مسئولیت مصرف‌کننده است.

## ۱۰. خاموش کردن پردازش

با تنظیم Enabled روی false، BackgroundService اعلان‌ها پردازش را آغاز نمی‌کند. این تنظیم برای محیط‌هایی که فقط می‌خواهند درخواست‌ها را ثبت کنند یا در زمان نگهداری پردازش را غیرفعال کنند قابل استفاده است. در حالت Disabled، Worker اجرا نمی‌شود و Publisher همچنان تلاش می‌کند پیام را در Outbox ثبت کند؛ پیام ذخیره‌شده برای پردازش آینده باقی می‌ماند.

## ۱۱. مواردی که مصرف‌کننده نباید انجام دهد

- نصب مستقیم Telegram.Bot.
- ساخت Repository موازی یا تغییر مستقیم جدول Outbox.
- اجرای Migration در Startup.
- افزودن API Endpoint یا Authentication برای Notifications.
- قرار دادن Bot Token در کد یا فایل‌های Commitشده.
- انتظار ارسال فوری پیام از PublishAsync.

## نکات عملیاتی بازبینی تکمیلی

SourceSystem باید در همه Replicaهای همان برنامه دقیقاً یکسان و در برنامه‌های دیگر متمایز باشد. Worker فقط پیام‌های همین منبع را ارسال می‌کند. قبل از اشتراک دیتابیس بین منابع مختلف، همه نسخه‌های قدیمی Worker را متوقف یا به‌روزرسانی کنید. Enqueue.Timeout بودجه زمانی کل عملیات SQL است، نه مهلت جداگانه هر فرمان. زمان لغو I/O تابع پاسخ‌دهی Driver و SQL Server است و تضمین سخت زمان‌بندی نیست. در صورت Failed یا نتیجه نامشخص، برای تلاش مجدد همان IdempotencyKey را حفظ کنید.

## پیش‌نیاز استقرار و رفتار خطا

پیش از فعال‌سازی Worker، [V001 SQL Script](../database/migrations/V001__InitialOutbox.sql) را با حساب DDL روی دیتابیس مصرف‌کننده و در Session اختصاصی اجرا کنید. ClientSdk و Infrastructure هیچ EF Core یا Migration زمان اجرا ندارند. قرارداد ثبت DI ثابت است. در صورت Failure یا Cancellation مبهم از همان IdempotencyKey استفاده کنید؛ اگر ورودی از نظر Domain یا طول ستون نامعتبر باشد پیش از I/O Exception ایجاد می‌شود. تنظیمات DI را بعد از Registration تغییر ندهید. ساخت Sender در DI و خطای Dispatch در مرز همان پیام مدیریت می‌شوند.
