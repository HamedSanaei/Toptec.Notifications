# برنامه پیاده‌سازی Toptec.Notifications

این برنامه چهار مرحله تکمیل‌شده نسخه 0.1.0 و معیارهای پذیرش آن‌ها را ثبت می‌کند. محدوده‌ها بر اساس اسناد طراحی موجود در همین پوشه تعریف شده‌اند. ترتیب اجرا و وابستگی تسک‌ها باید حفظ شود.

## ترتیب و وابستگی

| تسک | عنوان | وابستگی |
|---|---|---|
| 1 | Project Foundation & Core Contracts | ندارد |
| 2 | Outbox & Persistence | تسک 1 |
| 3 | Telegram Provider | تسک‌های 1 و 2 |
| 4 | Hosting, DI & Release Readiness | تسک‌های 2 و 3 |

## Task 1 — Project Foundation & Core Contracts

### هدف
تکمیل هسته مستقل دامنه و قراردادهای عمومی بدون ورود به جزئیات دیتابیس، Telegram یا چرخه اجرای BackgroundService.

### محدوده کار
- تثبیت ساختار پنج پروژه و جهت وابستگی‌ها مطابق Clean Architecture.
- تعریف مدل‌ها و قراردادهای مشترک Notification شامل Channel، Envelope، Payload Version، Recipient، SourceSystem و Correlation/Idempotency.
- تعریف نتیجه‌های Publish شامل Queued، AlreadyExists، Failed و IdempotencyConflict.
- تعریف قراردادهای Application برای Dispatch، Channel Sender و طبقه‌بندی خطاها.
- تعریف قواعد اعتبارسنجی دامنه و مرزهای API عمومی.
- تکمیل تست‌های Unit و Architecture برای استقلال Domain و جلوگیری از Circular Dependency.

### معیارهای پذیرش
- [x] Domain هیچ وابستگی پروژه‌ای یا زیرساختی نداشته باشد.
- [x] Application فقط به Domain وابسته باشد.
- [x] قراردادهای مشترک در یک محل مرجع تعریف شده باشند.
- [x] هیچ وابستگی به Insurance AI، ASP.NET Core، IdentityServer، EF Core یا Telegram.Bot در Domain/Application وجود نداشته باشد.
- [x] تمام پنج پروژه روی net8.0 و net10.0 Build شوند.
- [x] تست‌های Unit و Architecture برای قواعد اصلی اضافه و سبز باشند.

جزئیات قراردادهای پیاده‌سازی‌شده در [CORE-CONTRACTS.md](CORE-CONTRACTS.md) ثبت شده‌اند.

## Task 2 — Outbox & Persistence

### هدف
تکمیل مسیر ثبت اعلان، ذخیره‌سازی پایدار و Claim امن پیام‌ها با SQL Server.

### محدوده کار
- پیاده‌سازی ClientSdk با ADO.NET و Microsoft.Data.SqlClient.
- طراحی و پیاده‌سازی Schema ثابت notifications و جداول OutboxMessages و SchemaVersions؛ تاریخچه قبلی فقط برای سازگاری حفظ می‌شود.
- Persistence کامل ADO.NET در Infrastructure و SQL Migration مستقل در database/migrations (جایگزین طرح اولیه EF Core).
- پیاده‌سازی Idempotency با Unique Index و تشخیص تعارض PayloadHash.
- پیاده‌سازی Atomic Claim، Lease، LockToken و بازیابی پیام‌های Claim‌شده با Lease منقضی‌شده.
- پیاده‌سازی وضعیت‌های Pending، Processing، RetryScheduled، Sent و DeadLetter.
- جداسازی تراکنش Outbox از تراکنش کسب‌وکار و عدم Retry/Recovery خودکار در ClientSdk.
- تولید و تست SQL Migration Script نسخه‌دار و Idempotent.

### معیارهای پذیرش
- [x] ClientSdk فاقد وابستگی به EF Core و Telegram.Bot باشد.
- [x] Migration فقط در database/migrations تعریف شود.
- [x] Schema در تمام محیط‌ها notifications باشد و قابل تنظیم نباشد.
- [x] اجرای دوباره Migration Script V001 روی SQL Server ایمن باشد.
- [x] Idempotency در سطح دیتابیس با Unique Index و PayloadHash تضمین شود.
- [x] Claim چند پردازشگر با Lease و LockToken از پردازش هم‌زمان یک پیام جلوگیری کند.
- [x] خطای Outbox باعث Rollback عملیات کسب‌وکار نشود.
- [x] تست‌های Unit و Integration مربوط به Persistence روی net8.0 و net10.0 سبز باشند.

جزئیات SQL، Indexها، Stateها و Migration Script در [DATABASE-OUTBOX-AND-MIGRATIONS.md](DATABASE-OUTBOX-AND-MIGRATIONS.md) ثبت شده‌اند. Integration Testها با SQL Server LocalDB، اجرای دوباره Script، Idempotency، جداسازی Transaction، Claim هم‌زمان، بازیابی Lease منقضی‌شده و کنترل LockToken را بررسی می‌کنند.

## Task 3 — Telegram Provider

### هدف
پیاده‌سازی تنها کانال واقعی نسخه اول و اتصال آن به قرارداد عمومی Application.

### محدوده کار
- پیاده‌سازی TelegramSender و کلاس‌های کمکی Provider در Infrastructure.
- ساخت Telegram Client و HttpClient اختصاصی برای Provider.
- پشتیبانی از اتصال مستقیم، HTTP Proxy و SOCKS5.
- پیاده‌سازی Recipient Resolver با اولویت مقصد صریح بر DefaultChatId.
- اعتبارسنجی Bot Token، DefaultChatId و تنظیمات Proxy.
- تبدیل خطاهای Telegram به مدل خطای عمومی و تشخیص خطاهای موقت/دائمی.
- رعایت Rate Limit و RetryAfter در سیاست Retry متعلق به Application.
- حفظ قراردادهای عمومی برای SMS، Email و Push بدون پیاده‌سازی Provider آن‌ها.

### معیارهای پذیرش
- [x] Telegram.Bot فقط در Infrastructure باشد.
- [x] هیچ Token یا Proxy Password در Log، Exception یا Outbox ذخیره نشود.
- [x] Recipient صریح بر مقصد پیش‌فرض اولویت داشته باشد.
- [x] Direct، HTTP Proxy و SOCKS5 تست شوند.
- [x] Rate Limit، RetryAfter، Timeout و خطاهای دائمی پوشش داده شوند.
- [x] تست‌های Provider و Error Mapping سبز باشند.

## Task 4 — Hosting, DI & Release Readiness

### هدف
اتصال اجزای پیاده‌سازی‌شده به Host مصرف‌کننده و آماده‌سازی Packageها و Pipeline انتشار.

### محدوده کار
- تکمیل Fluent API شامل AddToptecNotifications، AddBackgroundProcessing و AddTelegram.
- ثبت سرویس‌ها در DI بدون اتصال به دیتابیس در زمان Registration.
- پیاده‌سازی BackgroundService درون‌فرآیندی با Polling، Batch، Concurrency و Graceful Shutdown.
- اعتبارسنجی تنظیمات و تست Async اتصال دیتابیس در چرخه BackgroundService.
- بررسی Schema و SchemaVersion در Startup بدون اجرای Migration.
- پیاده‌سازی Exception Boundary تا خطای Notifications به Host مصرف‌کننده انتشار پیدا نکند.
- تکمیل Structured Logging و EventIdهای پایدار؛ عدم ثبت Secretها.
- تکمیل تست‌های Integration و Consumer Sample.
- Pack کردن پنج NuGet Package با نسخه هماهنگ 0.1.0 و بررسی Dependency Metadata.
- تکمیل GitHub Actions و GitLab CI برای Restore، Build، Test، Pack و انتشار SQL Artifact.

### معیارهای پذیرش
- [x] Hosting یک Class Library باشد و Worker/CLI مستقل ایجاد نشود.
- [x] فقط ClientSdk و Hosting ورودی رسمی مصرف‌کننده باشند.
- [x] خطای Notifications باعث Shutdown شدن Host یا تغییر HostOptions عمومی نشود.
- [x] Startup هیچ Migrationای اجرا نکند.
- [x] هر پنج پروژه و تست‌ها روی هر دو Target Framework سبز باشند.
- [x] پنج Package با نسخه یکسان تولید شوند.
- [x] Consumer Sample فقط دو Package رسمی را مستقیماً Reference کند.
- [x] Pipeline GitHub برای ریفکتور ADO.NET (3f03b1b) با موفقیت اجرا شده است؛ وضعیت Commitهای جدید از Actions بررسی شود.

جزئیات پیاده‌سازی و اجرای محلی در [HOSTING-AND-RELEASE.md](HOSTING-AND-RELEASE.md) آمده است. نتیجه GitHub CI ریفکتور ADO.NET در [Run 48060872256](https://github.com/HamedSanaei/Toptec.Notifications/actions/runs/48060872256) موفق است. اجرای GitLab CI و انتشار Registry جداگانه نیازمند تأیید است.

## پیگیری تسک‌ها در GitHub

- [Task 1 — Project Foundation & Core Contracts](https://github.com/HamedSanaei/Toptec.Notifications/issues/1)
- [Task 2 — Outbox & Persistence](https://github.com/HamedSanaei/Toptec.Notifications/issues/2)
- [Task 3 — Telegram Provider](https://github.com/HamedSanaei/Toptec.Notifications/issues/3)
- [Task 4 — Hosting, DI & Release Readiness](https://github.com/HamedSanaei/Toptec.Notifications/issues/4)
