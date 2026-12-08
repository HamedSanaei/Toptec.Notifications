# دفتر تصمیمات معماری (Architecture Decision Register)

این فایل خلاصه تصمیمات توافق‌شده برای نسخه اول Toptec.Notifications است. هدف آن جلوگیری از تغییر ناخواسته معماری در زمان پیاده‌سازی است.

## ۱. هویت و استقلال محصول

| شناسه | تصمیم قطعی |
|---|---|
| ADR-001 | Toptec.Notifications Repository و Solution مستقل دارد. |
| ADR-002 | معماری داخلی Clean Architecture است. |
| ADR-003 | محصول در نسخه اول Microservice اجرایی نیست. |
| ADR-004 | Notifications داخل Process برنامه مصرف‌کننده میزبانی می‌شود. |
| ADR-005 | هیچ API Endpoint یا Authentication وجود ندارد. |
| ADR-006 | هیچ وابستگی به IdentityServer یا Insurance AI وجود ندارد. |

## ۲. ساختار پروژه

پنج پروژه اصلی:

1. Toptec.Notifications.Domain
2. Toptec.Notifications.Application
3. Toptec.Notifications.Infrastructure
4. Toptec.Notifications.Hosting
5. Toptec.Notifications.ClientSdk

Hosting یک Class Library است، نه Worker Executable.

## ۳. Packageها و انتشار

| شناسه | تصمیم قطعی |
|---|---|
| ADR-010 | هر پنج پروژه به‌صورت Private NuGet Package منتشر می‌شوند. |
| ADR-011 | فقط ClientSdk و Hosting ورودی رسمی مصرف‌کننده هستند. |
| ADR-012 | Insurance AI فقط دو Package رسمی را مستقیم Reference می‌کند. |
| ADR-013 | Domain، Application و Infrastructure وابستگی انتقالی هستند. |
| ADR-014 | نسخه Release اولیه همه Packageها 0.1.0 است. |
| ADR-015 | تمام پنج پروژه Multi-Target هستند: net8.0 و net10.0. |

## ۴. دیتابیس و Outbox

| شناسه | تصمیم قطعی |
|---|---|
| ADR-020 | Outbox در دیتابیس پروژه مصرف‌کننده قرار می‌گیرد. |
| ADR-021 | نام Schema در نسخه اول ثابت notifications است. |
| ADR-022 | Connection String از سمت مصرف‌کننده تنظیم می‌شود. |
| ADR-023 | ClientSdk و Infrastructure فقط از ADO.NET استفاده می‌کنند؛ EF Core در هیچ پروژه‌ای مجاز نیست. |
| ADR-024 | Migration فقط در database/migrations به‌صورت SQL نسخه‌بندی‌شده نگهداری می‌شود. |
| ADR-025 | ClientSdk هیچ Migrationای اجرا نمی‌کند. |
| ADR-026 | Pipeline همان SQL Script تست‌شده را منتشر و Deployment مصرف‌کننده آن را اجرا می‌کند. |
| ADR-027 | Schema Version در دیتابیس ثبت می‌شود. |
| ADR-028 | Hosting هنگام Startup اتصال و سازگاری Schema را بررسی می‌کند؛ Migration اجرا نمی‌کند. |
| ADR-029 | ارسال خارجی داخل Transaction دیتابیس انجام نمی‌شود. |
| ADR-030 | خطای ثبت Outbox نباید فروش را Rollback کند. |

## ۵. اجرا و مدیریت خطا

| شناسه | تصمیم قطعی |
|---|---|
| ADR-040 | BackgroundService داخل Host مصرف‌کننده اجرا می‌شود. |
| ADR-041 | Worker مستقل، CLI و NuGet Tool وجود ندارند. |
| ADR-042 | Docker مستقل برای Notifications وجود ندارد. |
| ADR-043 | Supervisor و Self-Healing وجود ندارند. |
| ADR-044 | Exceptionهای Notifications در مرز BackgroundService مدیریت می‌شوند. |
| ADR-045 | خطاهای Notifications نباید به Host مصرف‌کننده انتشار پیدا کنند. |
| ADR-046 | تنظیمات عمومی HostOptions مصرف‌کننده تغییر نمی‌کند. |
| ADR-047 | خطای غیرقابل بازیابی می‌تواند پردازش Notifications را متوقف کند، اما نباید Host را متوقف کند. |
| ADR-048 | خطای موقت دیتابیس با Log و تلاش در Poll بعدی مدیریت می‌شود. |

## ۶. Logging

| شناسه | تصمیم قطعی |
|---|---|
| ADR-050 | Notifications از Microsoft.Extensions.Logging استفاده می‌کند. |
| ADR-051 | Category و EventId لاگ‌ها متعلق به Package هستند. |
| ADR-052 | شروع سرویس، تست اتصال دیتابیس و نتیجه آن باید واضح Log شوند. |
| ADR-053 | بررسی Schema و ناسازگاری آن باید واضح Log شود. |
| ADR-054 | Exceptionهای مرز Host باید با Critical ثبت شوند. |
| ADR-055 | Token، Password، Connection String و Payload حساس نباید Log شوند. |
| ADR-056 | Log Provider از Host مصرف‌کننده تأمین می‌شود؛ Provider جدا داخل Package ساخته نمی‌شود. |

## ۷. Telegram و Channelها

| شناسه | تصمیم قطعی |
|---|---|
| ADR-060 | فقط Telegram در نسخه اول پیاده‌سازی واقعی دارد. |
| ADR-061 | قرارداد عمومی SMS، Email و سایر Channelها تعریف می‌شود. |
| ADR-062 | Telegram.Bot فقط در Infrastructure قرار دارد. |
| ADR-063 | Bot Token و Default Chat ID از مصرف‌کننده دریافت می‌شوند. |
| ADR-064 | Default Chat ID در تنظیمات Telegram Provider است. |
| ADR-065 | Proxy در سطح Telegram Provider تنظیم می‌شود. |
| ADR-066 | HTTP Proxy و SOCKS5 پشتیبانی می‌شوند. |
| ADR-067 | ClientSdk به Telegram.Bot وابسته نیست. |

## ۸. قراردادهای Publish و Delivery

| شناسه | تصمیم قطعی |
|---|---|
| ADR-070 | PublishAsync درخواست را در Outbox ثبت می‌کند؛ ارسال فوری را تضمین نمی‌کند. |
| ADR-071 | نتیجه‌ها شامل Queued، AlreadyExists، Failed و IdempotencyConflict هستند. |
| ADR-072 | Idempotency در سطح دیتابیس نیز تضمین می‌شود. |
| ADR-073 | Retry و DeadLetter ارسال Telegram در Notifications مدیریت می‌شوند و با ثبت Outbox در ClientSdk یکسان نیستند. |
| ADR-074 | Recovery خطای ثبت Outbox مسئولیت مصرف‌کننده است. |
| ADR-075 | خطاهای دائمی یا پیام‌های با تلاش‌های تمام‌شده به DeadLetter منتقل می‌شوند. |
| ADR-076 | تضمین ارسال خارجی At-Least-Once است، نه Exactly-Once. |
| ADR-077 | در سناریوی اعلان فروش Insurance AI، محتوای پیام باید هم حق‌بیمه و هم مبلغ واقعی پرداخت‌شده را داشته باشد؛ محاسبه و تهیه این مقادیر مسئولیت Insurance AI است، نه Notifications. |
| ADR-078 | ClientSdk در خطای ثبت Outbox فقط Failed و Log ارائه می‌کند؛ Retry و Recovery خودکار انجام نمی‌دهد و مسئولیت بازیابی با مصرف‌کننده است. |

## ۹. سه سطح Versioning

| سطح | مقدار اولیه |
|---|---|
| Product / NuGet | 0.1.0 |
| Database Schema | 1 |
| Payload Contract | 1 |

## ۱۰. مواردی که باید در پیاده‌سازی مقدار دقیق بگیرند

این موارد اصل معماری را تغییر نمی‌دهند، اما قبل از انتشار باید مقدار دقیق و تست‌شده داشته باشند:

- نسخه Patch هر Dependency.
- مدت Retention پیام‌های Sent و DeadLetter.
- مدت اعتبار کلید Idempotency.
- مقادیر پیش‌فرض Polling، Batch و Concurrency.
- جزئیات دقیق Error Classification برای Telegram.
- نام نهایی EventIdها و قالب پیام Log.
- سیاست دقیق برخورد با Token نامعتبر در سطح Provider.
- نسخه SQL فعلی V001 و مسیر Artifact مشخص است؛ برای V002 به بعد قرارداد ارتقا و اجرای مجدد باید طراحی شود.

هر تغییر در تصمیمات قطعی این دفتر باید ابتدا با ثبت یک ADR جدید یا اصلاح صریح ADR موجود انجام شود.

## تصمیم معماری تکمیلی: ADO.NET و SQL Migration مستقل

Persistence در ClientSdk و Infrastructure فقط با Microsoft.Data.SqlClient انجام می‌شود. تمام وابستگی‌ها، Entity Mappingها، DbContext و ابزار Migration مربوط به EF Core حذف شده‌اند. اسکریپت V001 در database/migrations منبع قطعی Schema است و CI همان فایل تست‌شده را منتشر می‌کند. نسخه منطقی Schema=1 بدون تغییر باقی می‌ماند؛ دیتابیس‌های قبلی بدون حذف داده یا تاریخچه پذیرفته می‌شوند. Runtime فقط Schema Probe انجام می‌دهد. قرارداد Fluent و Publisher ثابت هستند؛ APIهای سطح پایین ORM حذف شده‌اند.

## تصمیمات بازبینی تکمیلی

- ADR-024 و ADR-026 مطابق معماری جدید جایگزین شده‌اند؛ حفظ Fixture تاریخچه قدیمی فقط برای تست مهاجرت است.
- اسکریپت Migration باید در Session اختصاصی بدون تراکنش موجود و با IMPLICIT_TRANSACTIONS OFF اجرا شود.
- Unique Index نباید IGNORE_DUP_KEY داشته باشد؛ Publisher فقط وقتی درج یک ردیف تأیید شود Queued برمی‌گرداند.
- خطای ساخت Dispatcher/Sender در DI نیز خطای همان پیام است و از چرخه پردازش خارج نمی‌شود.
