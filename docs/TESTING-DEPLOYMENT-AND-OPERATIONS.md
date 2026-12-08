# تست، استقرار و عملیات

## ۱. هدف

این سند مسیر اعتبارسنجی نسخه 0.1.0، استقرار در پروژه مصرف‌کننده و نکات عملیاتی را مشخص می‌کند.

## ۲. مدل اجرا

Hosting یک Class Library است. BackgroundService آن در همان Process پروژه مصرف‌کننده اجرا می‌شود.

در نسخه اول موارد زیر وجود ندارند:
- Worker Executable مستقل.
- NuGet Tool یا CLI.
- Docker Container مستقل.
- Supervisor و Self-Healing.
- Process جداگانه برای ارسال اعلان.

Insurance AI Host مسئول اجرای BackgroundService است.

## ۳. چرخه راه‌اندازی و اجرا

~~~mermaid
flowchart TD
    Start["Insurance AI Host Start"]
    DI["ثبت Fluent DI"]
    Hosted["شروع Notifications BackgroundService"]
    Config["اعتبارسنجی تنظیمات"]
    DB["تست اتصال دیتابیس"]
    Schema["بررسی Schema notifications"]
    Poll["Polling و Claim Outbox"]
    Dispatch["Dispatch پیام"]
    Provider["Telegram Provider"]
    Update["ثبت نتیجه در Outbox"]
    Delay["Polling Delay"]
    Shutdown["Graceful Shutdown"]

    Start --> DI --> Hosted --> Config --> DB --> Schema --> Poll
    Poll --> Dispatch --> Provider --> Update --> Delay --> Poll
    Hosted --> Shutdown

    classDef host fill:#dbeafe,stroke:#2563eb,color:#1e3a8a,stroke-width:2px
    classDef package fill:#dcfce7,stroke:#16a34a,color:#14532d,stroke-width:2px
    classDef db fill:#fee2e2,stroke:#dc2626,color:#7f1d1d,stroke-width:2px
    classDef external fill:#f3e8ff,stroke:#9333ea,color:#581c87,stroke-width:2px

    class Start,DI host
    class Hosted,Config,Schema,Dispatch,Delay,Shutdown package
    class DB,Poll,Update db
    class Provider external
~~~

## ۴. ترتیب استقرار

1. نسخه موردنظر ClientSdk و Hosting انتخاب شود.
2. Private NuGet Feed در Pipeline مصرف‌کننده در دسترس باشد.
3. دو Package رسمی در پروژه‌های مربوطه نصب شوند.
4. Configuration و Secretهای Telegram در محیط مقصد تنظیم شوند.
5. Migration Script نسخه موردنظر از database/migrations یا CI Artifact همان نسخه دریافت شود.
6. Script پس از Backup و بررسی مقصد روی دیتابیس مصرف‌کننده با حساب مجاز DDL، در Session اختصاصی بدون تراکنش موجود اجرا شود.
7. Insurance AI Build و Deploy شود.
8. پس از Startup، لاگ شروع Notifications، تست دیتابیس و Schema بررسی شود.
9. پردازش Outbox و ارسال Telegram با پیام آزمایشی کنترل‌شده تست شود.

Migration قبل از Deploy نسخه‌ای که به Schema جدید نیاز دارد اجرا می‌شود. Hosting در Startup Migration اجرا نمی‌کند.

## ۵. تست‌های معماری

- Domain به هیچ پروژه‌ای وابسته نباشد.
- Application فقط به Domain وابسته باشد.
- Infrastructure به Application و Domain وابسته باشد.
- هیچ پکیج Runtime به EF Core وابسته نباشد و ClientSdk به Telegram.Bot وابسته نباشد.
- Hosting فقط نقطه اتصال Host و اجزای داخلی باشد.
- هیچ Circular Dependency وجود نداشته باشد.
- هیچ وابستگی به IdentityServer، ASP.NET Core Endpoint یا Insurance AI وجود نداشته باشد.

## ۶. تست‌های ClientSdk

- ثبت موفق پیام در Outbox.
- نتیجه Queued.
- تشخیص AlreadyExists.
- تشخیص IdempotencyConflict.
- نتیجه Failed در خطای ثبت.
- بازگرداندن Failed و ثبت Log در خطای Outbox؛ بدون Retry یا Recovery خودکار در ClientSdk.
- عدم استفاده از EF Core.
- عدم استفاده از Transaction فروش.
- عدم Rollback عملیات کسب‌وکار.

## ۷. تست‌های دیتابیس و پردازش

- اجرای Migration روی دیتابیس خالی.
- اجرای دوباره Idempotent Script.
- تشخیص SchemaVersion ناسازگار.
- Claim اتمیک با چند پردازشگر.
- اعتبارسنجی LockToken هنگام Update.
- آزادسازی پیام پس از انقضای Lease.
- RetryScheduled و DeadLetter.
- عدم باز ماندن Transaction در زمان ارسال HTTP.
- تست سناریوی توقف Process پس از ارسال و پیش از ثبت Sent.

## ۸. تست‌های Logging و Host

- شروع BackgroundService با Log واضح.
- ثبت شروع تست دیتابیس.
- ثبت موفقیت و شکست تست دیتابیس.
- ثبت بررسی Schema.
- ثبت Exception غیرمنتظره با Critical.
- عدم انتشار Exception از ExecuteAsync به Host.
- عدم تغییر HostOptions عمومی مصرف‌کننده.
- عدم فراخوانی StopApplication یا Environment.Exit.
- عدم ثبت Secretها.
- توقف کنترل‌شده با CancellationToken.

## ۹. تست‌های Telegram

- ارسال Direct.
- ارسال از طریق HTTP Proxy.
- ارسال از طریق SOCKS5.
- Timeout.
- خطای DNS یا اتصال.
- Rate Limit و RetryAfter.
- Token نامعتبر.
- Chat ID نامعتبر.
- عدم افشای Secret در Log.

## ۱۰. تست Multi-Target

تمام پنج پروژه باید روی هر دو Target Build شوند. تست‌های مرتبط نیز باید در CI برای net8.0 و net10.0 اجرا شوند.

~~~mermaid
flowchart TB
    Source["Source"]
    Matrix{"Target Framework"}
    Net8["Build & Test net8.0"]
    Net10["Build & Test net10.0"]
    Pack["Pack پنج پروژه"]
    Integration["نصب در Consumer Sample"]
    Publish["Publish Private Feed"]

    Source --> Matrix
    Matrix --> Net8
    Matrix --> Net10
    Net8 --> Pack
    Net10 --> Pack
    Pack --> Integration --> Publish

    classDef source fill:#dbeafe,stroke:#2563eb,color:#1e3a8a,stroke-width:2px
    classDef test fill:#fef3c7,stroke:#d97706,color:#78350f,stroke-width:2px
    classDef publish fill:#dcfce7,stroke:#16a34a,color:#14532d,stroke-width:2px

    class Source,Matrix source
    class Net8,Net10,Integration test
    class Pack,Publish publish
~~~

## ۱۱. چند Replica

اگر Insurance AI چند Replica داشته باشد، در هر Replica یک BackgroundService اجرا می‌شود. این رفتار مجاز است، مشروط بر اینکه Claim دیتابیس اتمیک باشد و Lease و LockToken درست عمل کنند.

در نسخه اول نیازی به Leader Election یا Supervisor نیست. دیتابیس مرجع هماهنگی پردازشگرهاست.

## ۱۲. مشاهده‌پذیری عملیاتی

اپراتور باید بتواند با Logها پاسخ این پرسش‌ها را پیدا کند:

- آیا Notifications در Host شروع شده است؟
- آیا اتصال دیتابیس موفق بوده است؟
- Schema معتبر است؟
- پردازشگر فعال است؟
- چند پیام پردازش شده‌اند؟
- چند پیام در Retry هستند؟
- کدام پیام‌ها DeadLetter شده‌اند؟
- آخرین خطای Telegram چه بوده است؟
- آیا BackgroundService به دلیل خطای داخلی متوقف شده است؟

برای این کار Logهای ساختاریافته و Metrics پردازش باید در نسخه اول در نظر گرفته شوند. Metrics نباید جایگزین Logهای واضح شوند.

## ۱۳. محدودیت‌های عملیاتی

- خاموشی Insurance AI پردازش اعلان را نیز متوقف می‌کند.
- Outbox تا اجرای مجدد Host پیام‌ها را نگه می‌دارد.
- خطای ثبت Outbox باید توسط مصرف‌کننده Reconcile شود.
- ارسال خارجی At-Least-Once است.
- Exception Boundary جلوی انتشار خطاهای Notifications را می‌گیرد، اما خرابی کل Process را مهار نمی‌کند.
- هیچ Restart خودکاری درون Notifications وجود ندارد.

## ۱۴. چک‌لیست پذیرش نسخه 0.1.0

### معماری و Package
- [x] پنج پروژه و پنج Package وجود دارند.
- [x] فقط ClientSdk و Hosting ورودی رسمی هستند.
- [ ] Insurance AI فقط دو Package را مستقیم نصب می‌کند.
- [x] همه پروژه‌ها net8.0 و net10.0 را پشتیبانی می‌کنند.

### دیتابیس
- [x] Schema ثابت notifications است.
- [x] Migration فقط در database/migrations نگهداری می‌شود.
- [x] SQL Script تست‌شده در Pipeline بدون تولید مجدد منتشر می‌شود.
- [x] Startup فقط اتصال و Schema را بررسی می‌کند.

### اجرا و خطا
- [x] BackgroundService در Process مصرف‌کننده اجرا می‌شود.
- [x] Supervisor و Self-Healing وجود ندارند.
- [x] Exception Boundary پیاده‌سازی و تست شده است.
- [x] خطاهای Notifications باعث توقف Host نمی‌شوند.

### Logging
- [x] روشن شدن سرویس Log می‌شود.
- [x] تست دیتابیس Log می‌شود.
- [x] نتیجه Schema Log می‌شود.
- [x] خطاهای Host Boundary با Critical ثبت می‌شوند.
- [ ] Secretها در Log ظاهر نمی‌شوند.

### Telegram
- [x] Direct، HTTP Proxy و SOCKS5 تست شده‌اند.
- [x] Default Chat ID و Recipient Resolver کار می‌کنند.
- [x] Retry و DeadLetter تست شده‌اند.


## کنترل‌های اجرایی فعلی

تست SQL با TOPTEC_NOTIFICATIONS_TEST_CONNECTION_STRING و حساب مجاز ایجاد و حذف دیتابیس موقت انجام می‌شود. Skip شدن تست SQL در اجرای محلی به معنی تأیید Persistence نیست. CI هر دو Framework، پنج NuGet، XML، نمونه Consumer و نبود وابستگی EF Core را بررسی می‌کند و SQL Scriptها را منتشر می‌کند. تست سازگاری دیتابیس نسخه ۱ قبلی، Migration هم‌زمان، Schema ناقص، تراکنش فعال و Index دارای IGNORE_DUP_KEY، Fencing و خطای Sender در DI در مجموعه Integration قرار دارد. تأیید عملی Telegram، استقرار Insurance AI و سیاست Retention همچنان مسئولیت محیط مقصد است.
