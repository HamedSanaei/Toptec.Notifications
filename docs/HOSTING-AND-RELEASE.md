# پیاده‌سازی Hosting، DI و آمادگی انتشار (Task 4)

نسخه: 0.1.1 | تاریخ: ۸ دسامبر ۲۰۲۶

## معماری و مسیر اجرا

Hosting یک Class Library درون Process برنامه مصرف‌کننده است؛ فقط ClientSdk و Hosting مستقیماً نصب می‌شوند. نمونه واقعی مصرف‌کننده در [samples/Consumer](../samples/Consumer/README.md) قرار دارد.

~~~mermaid
flowchart TD
    Start["Host / Fluent DI"] --> Enabled{"Enabled؟"}
    Enabled -->|خیر| Stop["توقف فقط پردازش اعلان"]
    Enabled -->|بله| Validate["اعتبارسنجی گزینه‌های پردازش و Telegram"]
    Validate -->|نامعتبر| Stop
    Validate -->|معتبر| Connect["اتصال Async به SQL Server"]
    Connect -->|قطعی| Wait["انتظار PollingInterval"]
    Wait --> Connect
    Connect -->|موفق| Schema{"Schema ثابت و نسخه ۱؟"}
    Schema -->|خیر| Stop
    Schema -->|بله| Claim["Claim موجی؛ حداکثر MaxConcurrency"]
    Claim --> Dispatch["Dispatch در Scope جداگانه هر پیام"]
    Dispatch --> Success{"ارسال موفق؟"}
    Success -->|بله| Sent["Sent با LockToken"]
    Success -->|خیر| Retry{"خطای موقت و بودجه تلاش؟"}
    Retry -->|بله| Schedule["RetryScheduled"]
    Retry -->|خیر| Dead["DeadLetter"]
    Sent --> Poll["Poll بعدی"]
    Schedule --> Poll
    Dead --> Poll
    Poll --> Claim
    classDef blue fill:#dbeafe,stroke:#2563eb,color:#1e3a8a
    classDef green fill:#dcfce7,stroke:#16a34a,color:#14532d
    classDef amber fill:#fef3c7,stroke:#d97706,color:#78350f
    classDef red fill:#fee2e2,stroke:#dc2626,color:#7f1d1d
    class Start,Enabled,Validate,Connect,Schema,Claim,Dispatch blue
    class Sent,Success green
    class Wait,Retry,Schedule,Poll amber
    class Stop,Dead red
~~~

## قرارداد Fluent

~~~csharp
using Toptec.Notifications.ClientSdk.DependencyInjection;
using Toptec.Notifications.Hosting.DependencyInjection;
using Toptec.Notifications.Infrastructure.Telegram; // فقط برای ProxyType در صورت نیاز

services.AddToptecNotifications(o =>
{
    o.SourceSystem = "InsuranceAI";
    o.ConnectionString = configuration.GetConnectionString("DefaultConnection")!;
})
.AddBackgroundProcessing(o =>
{
    o.Enabled = true;
    o.BatchSize = 20;
    o.MaxConcurrency = 2;
    o.PollingInterval = TimeSpan.FromSeconds(5);
    o.LeaseDuration = TimeSpan.FromMinutes(2);
    o.Retry.MaxAttempts = 8;
    o.Retry.InitialDelay = TimeSpan.FromSeconds(30);
    o.Retry.MaxDelay = TimeSpan.FromMinutes(30);
})
.AddTelegram(o =>
{
    o.BotToken = configuration["Notifications:Telegram:BotToken"]!;
    o.DefaultChatId = configuration["Notifications:Telegram:DefaultChatId"];
    o.RequestTimeout = TimeSpan.FromSeconds(30);
});
~~~

- هنگام ثبت DI اتصال SQL یا Telegram برقرار نمی‌شود. AddToptecNotifications طبق قرارداد Task 1 ورودی نامعتبر و ثبت تکراری را همان زمان رد می‌کند؛ اعتبارسنجی Worker و Telegram بعد از شروع BackgroundService انجام می‌شود.
- ثبت دوباره AddBackgroundProcessing و AddTelegram بدون ساخت نمونه دوم نادیده گرفته می‌شود (تنظیمات اولین ثبت حفظ می‌شوند).
- با Enabled=false پردازش و تست اتصال انجام نمی‌شود؛ Publisher همچنان Outbox را ثبت می‌کند. اگر Provider یک کانال ثبت نشده باشد، پیام آن کانال با CHANNEL_NOT_CONFIGURED به DeadLetter می‌رود.
- در Startup فقط جدول‌های OutboxMessages، SchemaVersions و رکورد نسخه ۱ بررسی می‌شوند؛ هیچ Migration اجرا نمی‌شود.
- خطای SQL قابل بازیابی موجب Poll مجدد و بررسی دوباره اتصال می‌شود؛ ناسازگاری Schema و خطای پیش‌بینی‌نشده پردازش را متوقف می‌کنند، نه Host. هیچ HostOptions یا StopApplication تغییر نمی‌کند.
- Logger مصرف‌کننده استفاده می‌شود؛ برای استثناهای غیرمنتظره، نوع Exception و برای SQL شماره خطا ثبت می‌شود، نه Message خام، ConnectionString، Token، ProxyPassword یا Payload. عمداً StackTrace خام نیز ثبت نمی‌شود تا احتمال افشای جزئیات حساس کاهش یابد.

## رفتار Retry و Lease

Claim در موج‌های حداکثر MaxConcurrency انجام می‌شود تا پیام‌ها با Lease فعال در صف محلی منتظر نمانند. هر پیام Scope مستقل دارد؛ هر عملیات SQL یک Connection مستقل از Pool می‌گیرد و Connection بین Taskهای هم‌زمان مشترک نیست. مهلت ارسال از زمان سپری‌شده یکنواخت (Stopwatch) پس از شروع Claim محاسبه می‌شود، نه اختلاف ساعت UTC میزبان و SQL Server. در Shutdown ارسال جدید لغو می‌شود، ولی نتیجه‌ای که Provider بالفعل تأیید کرده تا پایان Lease فرصت ثبت دارد. Host مطابق ShutdownTimeout خود منتظر می‌ماند؛ قطع اجباری همچنان ممکن است. تغییر وضعیت با LockToken انجام می‌شود و Lease منقضی شده توسط Claim بعدی بازیابی می‌شود.

Retry از تأخیر نمایی استفاده می‌کند: InitialDelay × 2^(AttemptCount-1) تا سقف MaxDelay. RetryAfter اعلام‌شده توسط Provider اگر بزرگ‌تر باشد بر سقف محلی اولویت دارد. در خطای دائمی یا رسیدن به MaxAttempts، پیام به DeadLetter می‌رود. در صورت ارسال موفق به Telegram و قطع فرآیند پیش از ثبت Sent، امکان ارسال تکراری باقی است؛ تضمین At-Least-Once است.

## اعتبارسنجی و انتشار

~~~bash
dotnet restore Toptec.Notifications.sln
dotnet build Toptec.Notifications.sln -c Release --no-restore
dotnet test Toptec.Notifications.sln -c Release --no-build
dotnet pack Toptec.Notifications.sln -c Release --no-build -o artifacts/packages
python scripts/verify-packages.py artifacts/packages
dotnet restore samples/Consumer/Consumer.csproj --packages artifacts/consumer-cache
dotnet build samples/Consumer/Consumer.csproj -c Release --no-restore
mkdir -p artifacts/packages/migrations
cp database/migrations/V*.sql artifacts/packages/migrations/
~~~

برای اجرای Integration Test واقعی، TOPTEC_NOTIFICATIONS_TEST_CONNECTION_STRING باید به SQL Server تستی با مجوز ایجاد و حذف دیتابیس‌های موقت اشاره کند. Pipelineهای GitHub و GitLab از SQL Server موقت CI استفاده می‌کنند و پنج NuGet Package و SQL Script را به‌عنوان Artifact نگه می‌دارند. اعتبارنامه SQL در CI صرفاً برای Container موقت تست است و برای محیط واقعی قابل استفاده نیست.

این مرحله آماده‌سازی انتشار است، نه انتشار در Registry تولید یا اتصال واقعی Insurance AI. ارسال زنده Telegram به مقصد واقعی آزمایش نشده؛ تست‌های Provider از Transport آزمایشی استفاده می‌کنند. موفقیت Pipeline راه‌دور باید پس از Push از نتیجه Jobها تأیید شود.

## بازبینی نهایی و Hardening

- ثبت Sent، RetryScheduled و DeadLetter فقط با LockToken معتبر و Lease منقضی‌نشده بر اساس ساعت SQL Server امکان‌پذیر است.
- خطای SQL که در Exception دیگری پوشانده شده است نیز در مرز چرخه تشخیص داده می‌شود. شکست Rollback نباید خطای اصلی را پنهان کند (EventId 1701).
- RetryPolicy پارامتر نامعتبر را رد کرده و برای تأخیرهای بسیار بزرگ از محاسبه اشباع‌شونده بدون سرریز استفاده می‌کند.
- در نبود ILogger در DI ساده، Publisher از NullLogger استفاده می‌کند؛ در Host عادی Logger همان Host تزریق می‌شود.
- Telegram HTTP redirect خودکار ندارد تا درخواست به مقصد ثانویه منتقل نشود.
- نمونه NuGet از Package Source Mapping و Cache جداگانه استفاده می‌کند. برای آزمون محلی تکراری با نسخه یکسان، مسیر Cache تازه انتخاب شود.
- Worker فقط پیام‌های SourceSystem ثبت‌شده خود را Claim می‌کند و تغییر وضعیت نیز به همان منبع محدود است. نام منبع باید ثابت، با حروف دقیق یکسان در Replicaهای همان سرویس و متمایز از سایر سرویس‌ها طبق Collation دیتابیس باشد. Replicaهای یک SourceSystem باید Bot/DefaultChatId همسان داشته باشند. در استقرار مشترک، تمام Workerهای قدیمی بدون فیلتر باید پیش از فعال‌سازی منابع جدید متوقف یا به‌روزرسانی شوند.
- ارسال خارجی کماکان At-Least-Once است. تست‌ها از SQL Server تستی و Provider/Transport آزمایشی استفاده می‌کنند؛ ارسال واقعی به Telegram تولید تأیید نشده است.

## بازبینی تکمیلی

- خطای پیش‌بینی‌نشده Dispatch یک پیام با کد DISPATCH_UNEXPECTED_ERROR طبق سیاست Retry همان پیام مدیریت می‌شود؛ Worker ادامه می‌دهد. خطای واقعی SQL همچنان در مرز چرخه پردازش مدیریت می‌شود.
- اگر Provider نتیجه موفق همراه شناسه بیش از ۲۵۶ کاراکتر برگرداند، Sent بدون شناسه ثبت می‌شود تا پیام موفق بی‌دلیل تکرار نشود. کد خطای بیش از ۱۲۸ کاراکتر با PROVIDER_ERROR_CODE_INVALID جایگزین می‌شود و نوع و RetryAfter حفظ می‌شوند.
- EventIdهای 1504 تا 1506 برای این موارد اضافه شده‌اند؛ مقادیر نامعتبر و متن خام Exception وارد Log نمی‌شوند.
- Enqueue.Timeout مهلت کل عملیات I/O شامل اتصال، درج و خواندن رکورد تکراری است. انقضای مهلت داخلی Failed می‌دهد، ولی لغو توسط فراخواننده OperationCanceledException ایجاد می‌کند. در وضعیت مبهم ثبت، تکرار با همان IdempotencyKey انجام شود.

در ساختار جدید EF Core و ابزار dotnet-ef کاملاً حذف شده‌اند. Artifact Migration از فایل نسخه‌بندی‌شده تست‌شده کپی می‌شود. قرارداد Fluent مصرف‌کننده و نسخه منطقی Schema=1 ثابت مانده است. سازنده سطح پایین SqlServerNotificationOutboxStore اکنون Connection String می‌گیرد؛ APIهای ORM سابق حذف شده‌اند. جزئیات استقرار: [Database migration guide](../database/README.md).

## بازبینی پس از حذف ORM

- حل Dispatcher و Sender از DI در مرز خطای هر پیام انجام می‌شود؛ Exception پیش‌بینی‌نشده آن با DISPATCH_UNEXPECTED_ERROR و Retry محدود مدیریت می‌شود.
- اگر بودجه Lease پیش از Dispatch تمام شده باشد EventId 1401 ثبت می‌شود و پیام برای Reclaim باقی می‌ماند.
- قبل از انتشار هر Commit، CI فایل‌های project.assets.json هر پنج کتابخانه، چهار پروژه تست و نمونه را با verify-no-ef.py کنترل می‌کند. نمونه Consumer باید با Cache تازه Restore شود؛ dotnet run --no-build از Restore ناخواسته جلوگیری می‌کند.
- GitHub CI ریفکتور 3f03b1b موفق بوده است. انتشار Registry، اجرای GitLab و ارسال واقعی Telegram به محیط مقصد وابسته‌اند.
