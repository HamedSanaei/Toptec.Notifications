# لاگ‌گیری و مدیریت خطا

## ۱. هدف و الزام اصلی

روشن شدن Notifications، تست اتصال دیتابیس، بررسی Schema، شروع و توقف پردازش و تمام خطاهای مرتبط با BackgroundService باید در Logger خود Package به شکل واضح، ساختاریافته و قابل جست‌وجو ثبت شوند.

منظور از Logger خود Package این است که کد Notifications از ILogger استفاده کند و Category و EventId متعلق به Notifications داشته باشد. مقصد نهایی لاگ از Logging Provider موجود در Host مصرف‌کننده تأمین می‌شود؛ بنابراین نیازی به نصب یا راه‌اندازی Log Provider جداگانه داخل Package نیست.

## ۲. مسیر ثبت لاگ

~~~mermaid
flowchart LR
    Service["Notifications Components"]
    Logger["ILogger<T>"]
    Host["Logging Pipeline در Insurance AI"]
    Provider["Console / Serilog / Provider مصرف‌کننده"]
    Sink["فایل، کنسول یا سامانه مرکزی"]

    Service --> Logger --> Host --> Provider --> Sink

    classDef package fill:#dcfce7,stroke:#16a34a,color:#14532d,stroke-width:2px
    classDef host fill:#dbeafe,stroke:#2563eb,color:#1e3a8a,stroke-width:2px
    classDef sink fill:#fef3c7,stroke:#d97706,color:#78350f,stroke-width:2px

    class Service,Logger package
    class Host,Provider host
    class Sink sink
~~~

## ۳. Categoryهای پیشنهادی

| Category | کاربرد |
|---|---|
| Toptec.Notifications.Hosting.Startup | شروع و اعتبارسنجی راه‌اندازی |
| Toptec.Notifications.Hosting.Database | تست اتصال و بررسی Schema |
| Toptec.Notifications.Hosting.BackgroundService | چرخه اجرای BackgroundService و مرز Exception |
| Toptec.Notifications.Application.Processing | پردازش Batch و تغییر وضعیت پیام |
| Toptec.Notifications.Infrastructure.Persistence | عملیات دیتابیس |
| Toptec.Notifications.Infrastructure.Telegram | ارسال Telegram و خطاهای Provider |
| Toptec.Notifications.ClientSdk.Publishing | ثبت درخواست و نتیجه PublishAsync |

## ۴. قواعد عمومی لاگ

- از Structured Logging استفاده شود؛ متن لاگ نباید تنها منبع اطلاعات باشد.
- EventIdها ثابت و در نسخه‌های بعدی پایدار نگه داشته شوند.
- MessageId، SourceSystem، Channel، CorrelationId و AttemptCount در صورت وجود ثبت شوند.
- Connection String، Bot Token، Proxy Password و Payload حساس هرگز ثبت نشوند.
- Exception اصلی برای خطاهای فنی همراه Stack Trace ثبت شود؛ اما داده حساس داخل Exception باید پالایش شود.
- لاگ موفقیت و شکست تست دیتابیس باید از هم قابل تشخیص باشد.
- لاگ شروع و توقف BackgroundService باید مستقل از لاگ‌های Host باشد.
- خطاهای Notifications نباید بی‌صدا بلعیده شوند.

## ۵. جدول رویدادهای ضروری

| رویداد | سطح | اطلاعات ساختاریافته |
|---|---|---|
| شروع راه‌اندازی Notifications | Information | SourceSystem، نسخه Package |
| شروع BackgroundService | Information | BatchSize، PollingInterval، MaxConcurrency |
| شروع تست اتصال دیتابیس | Information | SourceSystem، نام مرحله |
| اتصال دیتابیس موفق | Information | مدت زمان تست |
| اتصال دیتابیس ناموفق | Error | مدت زمان، Exception پالایش‌شده |
| شروع بررسی Schema | Information | Schema ثابت، نسخه مورد انتظار |
| Schema سازگار | Information | نسخه جاری و نسخه پشتیبانی‌شده |
| Schema ناسازگار | Critical | نسخه جاری و مورد انتظار |
| شروع پردازش Batch | Debug یا Information | تعداد پیام و شناسه پردازش |
| ارسال موفق Telegram | Information | MessageId، ProviderMessageId |
| Retry ارسال | Warning | AttemptCount، NextAttemptAt، ErrorCode |
| انتقال به DeadLetter به دلیل خطای Provider | Error | MessageId، ErrorCode |
| رد Payload خراب یا پشتیبانی‌نشده در Claim | Warning | MessageId، ErrorCode، ExceptionType |
| خطای پردازش قابل بازیابی | Error | مرحله، Exception |
| خطای غیرمنتظره در مرز BackgroundService | Critical | Exception و وضعیت سرویس |
| خاموش شدن کنترل‌شده | Information | علت توقف |

## ۶. شناسه‌های پایدار رویدادها (EventId)

شناسه‌ها باید در کد به‌صورت ثابت تعریف شوند و در Releaseهای بعدی برای رویداد دیگری دوباره استفاده نشوند.

| EventId | نام رویداد | سطح |
|---:|---|---|
| 1000 | NotificationsStartupStarted | Information |
| 1001 | NotificationsConfigurationValidated | Information |
| 1100 | DatabaseConnectivityCheckStarted | Information |
| 1101 | DatabaseConnectivityCheckSucceeded | Information |
| 1102 | DatabaseConnectivityCheckFailed | Error |
| 1200 | SchemaValidationStarted | Information |
| 1201 | SchemaValidationSucceeded | Information |
| 1202 | SchemaValidationFailed | Critical |
| 1300 | BackgroundProcessingStarted | Information |
| 1301 | BackgroundProcessingStopping | Information |
| 1302 | BackgroundProcessingStopped | Information |
| 1399 | BackgroundServiceUnhandledException | Critical |
| 1400 | ProcessingCycleFailed | Error |
| 1401 | NotificationLeaseElapsed | Warning |
| 1402 | NotificationClaimLost | Warning |
| 1403 | NotificationBatchClaimed | Debug |
| 1500 | TelegramDeliverySucceeded | Information |
| 1501 | TelegramRetryScheduled | Warning |
| 1502 | TelegramMessageDeadLettered | Error |
| 1503 | TelegramDeliveryFailed | Warning یا Error بر اساس نوع خطا |
| 1504 | NotificationDispatchFailed | Error |
| 1505 | ProviderMessageIdRejected | Warning |
| 1506 | ProviderErrorCodeRejected | Warning |
| 1600 | OutboxPublishQueued | Information |
| 1601 | OutboxPublishAlreadyExists | Information |
| 1602 | OutboxPublishFailed | Error |
| 1603 | OutboxIdempotencyConflict | Warning |
| 1700 | OutboxPayloadRejected | Warning |
| 1701 | OutboxRollbackFailed | Warning |

## ۷. ترتیب راه‌اندازی و تست دیتابیس

~~~mermaid
flowchart TD
    Start["Host شروع به کار می‌کند"]
    LogStart["Log: شروع Notifications"]
    Config{"تنظیمات معتبر است؟"}
    ConfigFail["Critical Log<br/>پردازش Notifications متوقف"]
    DbTest["تست Async اتصال دیتابیس"]
    DbOk{"اتصال موفق است؟"}
    DbFail["Error Log<br/>تلاش مجدد در Poll بعدی"]
    DbWait["انتظار تا PollingInterval"]
    Schema["بررسی Schema و SchemaVersion"]
    SchemaOk{"سازگار است؟"}
    SchemaFail["Critical Log<br/>پردازش Notifications متوقف"]
    Run["Information Log<br/>شروع Outbox Processing"]
    Stop["توقف کنترل‌شده"]

    Start --> LogStart --> Config
    Config -->|خیر| ConfigFail --> Stop
    Config -->|بله| DbTest --> DbOk
    DbOk -->|خیر| DbFail --> DbWait --> DbTest
    DbOk -->|بله| Schema --> SchemaOk
    SchemaOk -->|خیر| SchemaFail --> Stop
    SchemaOk -->|بله| Run

    classDef success fill:#dcfce7,stroke:#16a34a,color:#14532d,stroke-width:2px
    classDef warning fill:#fef3c7,stroke:#d97706,color:#78350f,stroke-width:2px
    classDef failure fill:#fee2e2,stroke:#dc2626,color:#7f1d1d,stroke-width:2px
    classDef neutral fill:#dbeafe,stroke:#2563eb,color:#1e3a8a,stroke-width:2px

    class Run success
    class DbFail,DbWait warning
    class ConfigFail,SchemaFail failure
    class Start,LogStart,Config,DbTest,DbOk,Schema,SchemaOk,Stop neutral
~~~

تست دیتابیس نباید در Constructor یا هنگام ثبت DI اجرا شود. عملیات باید Async و در چرخه عمر BackgroundService انجام شود تا Startup اصلی Host به عملیات شبکه یا دیتابیس وابسته نشود.

## ۷. مرز مدیریت Exception در BackgroundService

این الزام قطعی است: Exceptionهای Notifications نباید از ExecuteAsync به Host مصرف‌کننده انتشار پیدا کنند.

الگوی مفهومی:

~~~csharp
protected override async Task ExecuteAsync(
    CancellationToken stoppingToken)
{
    logger.LogInformation(
        "Notifications background processing is starting.");

    try
    {
        await RunProcessingLoopAsync(stoppingToken);
    }
    catch (OperationCanceledException)
        when (stoppingToken.IsCancellationRequested)
    {
        logger.LogInformation(
            "Notifications background processing stopped gracefully.");
    }
    catch (Exception ex)
    {
        logger.LogCritical(
            "Notifications processing stopped: {ExceptionType}.",
            ex.GetType().Name);
    }
}
~~~

کد واقعی باید علاوه بر این مرز بیرونی، خطاهای موقت هر چرخه را نیز در همان چرخه مدیریت کند تا خطای موقت دیتابیس باعث پایان دائمی پردازش نشود.

### رفتار پیشنهادی

- خطای اتصال دیتابیس: Error Log و تلاش مجدد در Poll بعدی.
- خطای موقت یک پیام: Retry مطابق Policy.
- خطای دائمی پیام: DeadLetter.
- تنظیمات نامعتبر: Critical Log و توقف قابلیت Notifications؛ نه Host.
- Schema ناسازگار: Critical Log و توقف پردازش Notifications؛ نه Host.
- Exception غیرمنتظره در پردازش: Critical Log و پایان BackgroundService؛ بدون انتشار Exception به Host.
- Cancellation ناشی از خاموشی Host: Information Log و خروج طبیعی.

این رفتار Supervisor یا Self-Healing نیست. هیچ Restart یا راه‌اندازی مجدد خودکار انجام نمی‌شود.

## ۸. جدول اثر خطا بر Host

| خطا | رفتار Notifications | اثر مورد انتظار بر Insurance AI |
|---|---|---|
| خطای ثبت Outbox | Failed + Log | فروش Rollback نمی‌شود |
| قطعی دیتابیس در Poll | Error Log و تلاش در Poll بعدی | Host فعال می‌ماند |
| قطعی Telegram | Retry پیام | Host فعال می‌ماند |
| Proxy نامعتبر یا قطع | ثبت خطا و Retry طبق Policy | Host فعال می‌ماند |
| Bot Token نامعتبر | خطای Provider؛ توقف یا عدم موفقیت ارسال طبق طبقه‌بندی | Host فعال می‌ماند |
| Chat ID نامعتبر | خطای دائمی و DeadLetter | Host فعال می‌ماند |
| Schema ناسازگار | توقف پردازش Notifications | Host فعال می‌ماند |
| تنظیمات محلی نامعتبر | توقف پردازش Notifications | Host فعال می‌ماند |
| Exception غیرمنتظره داخل BackgroundService | Critical Log و پایان سرویس | Exception به Host نشت نمی‌کند |

## ۹. نکته مهم درباره Host

این طراحی تضمین می‌کند خطاهای مدیریت‌شده داخل Notifications باعث Shutdown شدن Host نشوند. اما هیچ کتابخانه In-Process نمی‌تواند توقف کل Process به دلیل Out of Memory، خرابی Runtime، Kill شدن Process یا Exceptionهای خارج از محدوده خود را به‌طور کامل مهار کند.

Notifications نباید HostOptions عمومی مصرف‌کننده را تغییر دهد، StopApplication یا Environment.Exit فراخوانی کند یا رفتار سایر BackgroundServiceهای مصرف‌کننده را تغییر دهد.

## ۱۰. Logهای نمونه

~~~text
[Information] Notifications startup started.
SourceSystem=InsuranceAI ProductVersion=0.1.0

[Information] Notifications database connectivity check started.
SourceSystem=InsuranceAI

[Information] Notifications database connectivity check succeeded.
SourceSystem=InsuranceAI DurationMs=42

[Information] Notifications schema validation succeeded.
Schema=notifications CurrentSchemaVersion=1

[Information] Notifications background processing started.
BatchSize=20 PollingIntervalSeconds=5 MaxConcurrency=2

[Error] Notifications database polling failed.
SourceSystem=InsuranceAI RetryOnNextPoll=true

[Critical] Notifications processing stopped because schema is incompatible.
Schema=notifications ExpectedVersion=1 ActualVersion=0

[Information] Notifications background processing stopped gracefully.
~~~

این نمونه‌ها قالب مورد انتظار را نشان می‌دهند؛ متن و EventId نهایی باید در کد ثابت و تست شوند.

## ۱۱. معیار پذیرش Logging

- [x] شروع Notifications با Information ثبت شود.
- [x] شروع تست دیتابیس ثبت شود.
- [x] موفقیت تست دیتابیس ثبت شود.
- [x] شکست تست دیتابیس با شماره خطای SQL و بدون متن خام Exception ثبت شود.
- [x] شروع و نتیجه بررسی Schema ثبت شود.
- [x] شروع و توقف BackgroundService ثبت شود.
- [x] خطای غیرمنتظره با Critical ثبت شود.
- [x] Exception از BackgroundService به Host انتشار پیدا نکند.
- [ ] هیچ Secret یا Connection String در Log دیده نشود.
- [x] Category و EventIdها پایدار و قابل جست‌وجو باشند.

## ۱۲. وضعیت پیاده‌سازی Task 4

رویدادهای 1000، 1001، 1100–1102، 1200–1202، 1300–1302، 1399، 1400، 1501 و 1502 در NotificationWorker ثبت شده‌اند. 1401 برای پایان Lease، 1402 برای LockToken یا Lease از دست‌رفته هنگام ثبت هر تغییر وضعیت و 1403 برای Claim Batch افزوده شده‌اند. Category واقعی Worker برابر Toptec.Notifications.Hosting.BackgroundProcessing.NotificationWorker است. برای جلوگیری از افشای Secret، نوع Exception یا شماره خطای SQL ثبت می‌شود؛ Message و StackTrace خام Exception ثبت نمی‌شوند. جدول Categoryهای قبلی پیشنهادی است. مسیر واقعی پردازش و محدودیت‌ها در [HOSTING-AND-RELEASE.md](HOSTING-AND-RELEASE.md) ثبت شده‌اند.

## مرز خطای پیام در نسخه فعلی

EventId 1504 خطاهای ساخت Dispatcher/Sender در DI و خطاهای غیرمنتظره Dispatch را با نوع Exception و شناسه اعلان ثبت می‌کند؛ نتیجه DISPATCH_UNEXPECTED_ERROR طبق RetryPolicy همان پیام مدیریت می‌شود. EventId 1401 هم قبل از Dispatch و هم هنگام اتمام بودجه Lease ثبت می‌شود. خطای غیرمنتظره در سطح چرخه (نه پیام) ممکن است Worker را متوقف کند؛ Host متوقف نمی‌شود و Supervisor داخلی وجود ندارد. متن خام Exception، Payload و Secret عمداً در Log ثبت نمی‌شوند؛ مصرف‌کننده نیز نباید داده حساس را در CorrelationId یا SourceSystem قرار دهد.
