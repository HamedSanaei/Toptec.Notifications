# طراحی دیتابیس، Outbox و Migration

## ۱. هدف

این سند ساختار ذخیره‌سازی Notifications را توضیح می‌دهد. Outbox در دیتابیس همان پروژه مصرف‌کننده قرار می‌گیرد؛ بنابراین در نسخه اول Insurance AI دیتابیس جدیدی ایجاد نمی‌شود.

Notifications فقط Schema اختصاصی خود را در دیتابیس مصرف‌کننده مدیریت می‌کند.

## ۲. تصمیم قطعی Schema

نام Schema در نسخه اول همیشه notifications است.

- نام Schema توسط مصرف‌کننده قابل تنظیم نیست.
- Connection String توسط مصرف‌کننده تعیین می‌شود.
- جداول Notifications داخل Schema اختصاصی notifications ساخته می‌شوند.
- این تصمیم باعث یکسان بودن Migration Script و قرارداد دیتابیس در همه مصرف‌کنندگان می‌شود.

~~~mermaid
flowchart TB
    DB[("Consumer Database")]
    Business["dbo<br/>جداول کسب‌وکار"]
    N["notifications<br/>Schema ثابت"]

    Outbox["OutboxMessages"]
    Version["SchemaVersions"]
    History["__EFMigrationsHistory"]

    DB --> Business
    DB --> N
    N --> Outbox
    N --> Version
    N --> History

    classDef business fill:#dbeafe,stroke:#2563eb,color:#1e3a8a,stroke-width:2px
    classDef notification fill:#dcfce7,stroke:#16a34a,color:#14532d,stroke-width:2px
    classDef db fill:#fee2e2,stroke:#dc2626,color:#7f1d1d,stroke-width:2px

    class Business business
    class N,Outbox,Version,History notification
    class DB db
~~~

## ۳. مالکیت دیتابیس

| موضوع | مسئول |
|---|---|
| انتخاب دیتابیس و Connection String | مصرف‌کننده |
| انتخاب نام Schema | Notifications؛ ثابت notifications |
| تعریف جدول‌ها | Infrastructure |
| تعریف و نگهداری Migration | Infrastructure |
| تولید SQL Script | Pipeline Notifications |
| اجرای Script | Deployment مصرف‌کننده |
| بررسی سازگاری Schema | Hosting/Infrastructure |
| اجرای Migration در Startup | انجام نمی‌شود |

## ۴. جدول OutboxMessages

ساختار زیر مدل منطقی پیشنهادی نسخه اول است. نوع دقیق SQL و طول فیلدها باید در Entity Configuration و Migration تثبیت شود.

| ستون | کاربرد |
|---|---|
| Id | شناسه یکتای پیام |
| SourceSystem | نام سیستم ثبت‌کننده، مانند InsuranceAI |
| Channel | کانال مقصد |
| Recipient | مقصد صریح؛ در صورت خالی بودن Default Chat ID قابل استفاده است |
| Payload | محتوای سریال‌شده پیام |
| PayloadVersion | نسخه قرارداد Payload |
| PayloadHash | Hash محتوا برای تشخیص تعارض Idempotency |
| IdempotencyKey | کلید جلوگیری از ثبت تکراری |
| CorrelationId | شناسه رهگیری |
| Status | وضعیت پردازش |
| AttemptCount | تعداد تلاش‌های ارسال |
| NextAttemptAt | زمان مجاز تلاش بعدی |
| LockedUntil | زمان انقضای Lease |
| LockToken | شناسه مالک Claim |
| CreatedAt | زمان ثبت |
| UpdatedAt | زمان آخرین تغییر |
| SentAt | زمان ارسال موفق |
| LastErrorCode | کد آخرین خطا |
| LastError | توضیح پالایش‌شده آخرین خطا |
| ProviderMessageId | شناسه پیام برگشتی از Provider |

توکن ربات، رمز Proxy و Connection String نباید در Payload یا ستون‌های Outbox ذخیره شوند.

## ۵. SchemaVersions و Migration History

دو مفهوم از هم جدا هستند:

1. Migration History نشان می‌دهد کدام Migrationهای EF Core روی دیتابیس اعمال شده‌اند.
2. SchemaVersions نسخه منطقی Schema مورد انتظار Notifications را نگهداری می‌کند.

در نسخه اول، SchemaVersion اولیه برابر 1 است. Hosting در Startup مقدار ثبت‌شده را با نسخه‌های پشتیبانی‌شده خود مقایسه می‌کند.

جدول تاریخچه EF Core نیز در Schema اختصاصی notifications قرار می‌گیرد.

## ۶. وضعیت‌های پیام

~~~mermaid
stateDiagram-v2
    [*] --> Pending
    Pending --> Processing: Claim اتمیک
    Processing --> Sent: ارسال موفق
    Processing --> RetryScheduled: خطای موقت
    Processing --> DeadLetter: خطای دائمی یا اتمام تلاش
    RetryScheduled --> Processing: زمان Retry
    Processing --> Pending: Lease منقضی شده
    Sent --> [*]
    DeadLetter --> [*]
~~~

| وضعیت | توضیح |
|---|---|
| Pending | آماده پردازش |
| Processing | توسط یک پردازشگر Claim شده |
| RetryScheduled | ارسال ناموفق موقت و زمان تلاش بعدی مشخص شده |
| Sent | Provider ارسال را پذیرفته است |
| DeadLetter | پیام با خطای دائمی یا اتمام تلاش قابل ارسال نیست |

## ۷. Idempotency

Unique Index باید ترکیب SourceSystem، Channel و IdempotencyKey را یکتا کند.

رفتار مورد انتظار:

- کلید جدید: ثبت پیام و بازگرداندن Queued.
- کلید موجود با PayloadHash یکسان: بازگرداندن AlreadyExists.
- کلید موجود با PayloadHash متفاوت: بازگرداندن IdempotencyConflict.

این کنترل باید در دیتابیس نیز تضمین شود؛ صرفاً بررسی قبل از Insert در کد کافی نیست، چون چند درخواست هم‌زمان ممکن است از بررسی عبور کنند.

## ۸. Claim اتمیک و Lease

در صورت اجرای چند Replica از Insurance AI، چند BackgroundService ممکن است هم‌زمان Outbox را Poll کنند. Claim باید اتمیک باشد تا یک پیام در یک بازه Lease فقط در اختیار یک پردازشگر قرار گیرد.

~~~mermaid
sequenceDiagram
    participant W1 as پردازشگر Replica A
    participant DB as SQL Server
    participant W2 as پردازشگر Replica B

    W1->>DB: Claim دسته پیام‌ها
    DB-->>W1: پیام‌ها + LockToken A
    W2->>DB: Claim دسته پیام‌ها
    DB-->>W2: فقط پیام‌های Claim نشده
    W1->>DB: ثبت نتیجه با LockToken A
    DB-->>W1: Update موفق
~~~

قواعد ضروری:

- Claim و تغییر وضعیت اولیه در یک تراکنش کوتاه انجام شود.
- ارسال HTTP به Telegram داخل تراکنش دیتابیس انجام نشود.
- هر Claim یک LockToken مستقل داشته باشد.
- Update نتیجه فقط با LockToken معتبر انجام شود.
- پیام Processing با Lease منقضی‌شده دوباره قابل Claim باشد.
- در پردازش‌های طولانی، تمدید Lease در صورت نیاز پیش‌بینی شود.
- از قفل‌گذاری مناسب SQL Server برای جلوگیری از Claim هم‌زمان استفاده شود.

## ۹. تراکنش مستقل از فروش

Outbox Write در ClientSdk با Connection و تراکنش مستقل انجام می‌شود. این تراکنش با تراکنش فروش مشترک نیست.

~~~mermaid
flowchart LR
    Sale["ثبت فروش"]
    Commit["Commit فروش"]
    Publish["PublishAsync"]
    Outbox["Transaction مستقل Outbox"]
    Result["Queued / Failed"]

    Sale --> Commit --> Publish --> Outbox --> Result

    classDef business fill:#dbeafe,stroke:#2563eb,color:#1e3a8a,stroke-width:2px
    classDef outbox fill:#dcfce7,stroke:#16a34a,color:#14532d,stroke-width:2px
    classDef result fill:#fef3c7,stroke:#d97706,color:#78350f,stroke-width:2px

    class Sale,Commit business
    class Publish,Outbox outbox
    class Result result
~~~

اگر Outbox Write شکست بخورد، فروش Rollback نمی‌شود. ClientSdk خطا را به Result از نوع Failed تبدیل و Log می‌کند؛ برای ثبت Outbox Retry یا Recovery خودکار انجام نمی‌دهد. بازیابی و تلاش مجدد در صورت نیاز، بر عهده مصرف‌کننده است.

## ۱۰. تضمین تحویل و ارسال تکراری

Outbox درخواست را تا زمان پردازش نگه می‌دارد؛ اما تضمین Exactly-Once برای ارسال خارجی وجود ندارد.

سناریوی مبهم: Telegram پیام را پذیرفته است، اما Process قبل از ثبت Sent متوقف شده است. پس از انقضای Lease، پیام ممکن است دوباره ارسال شود.

بنابراین رفتار نسخه اول At-Least-Once است. مصرف‌کننده باید احتمال ارسال تکراری در این پنجره را بپذیرد.

## ۱۱. Retry و DeadLetter

Retry ارسال در لایه پردازش Notifications انجام می‌شود. سیاست باید شامل موارد زیر باشد:

- حداکثر تعداد تلاش.
- فاصله اولیه و حداکثر فاصله Retry.
- Backoff.
- رعایت RetryAfter در پاسخ Rate Limit تلگرام.
- تشخیص خطاهای موقت و دائمی.
- انتقال به DeadLetter پس از اتمام تلاش یا خطای دائمی.

Retry ثبت Outbox در ClientSdk از Retry ارسال Telegram جداست.

## ۱۲. Retention و پاک‌سازی

سیاست Retention باید قابل تنظیم و مستند باشد. حذف رکوردهای Sent نباید بدون بررسی باعث از بین رفتن سابقه Idempotency شود. یکی از راه‌ها نگهداری کلیدهای Idempotency در ساختاری مستقل برای بازه اعتبار تعریف‌شده است.

مدت نگهداری و روش پاک‌سازی، پارامتر عملیاتی است که پیش از Release باید مقدار نهایی آن مشخص شود.

## ۱۳. Migration Script

هیچ Worker CLI و دستور migrate در نسخه اول وجود ندارد.

Pipeline Notifications از Migrationهای Infrastructure یک SQL Script نسخه‌دار و Idempotent تولید می‌کند؛ برای مثال:

~~~text
artifacts/
└── 0.1.0/
    └── notifications-migration-0.1.0.sql
~~~

Deployment پروژه مصرف‌کننده این Script را روی دیتابیس خودش اجرا می‌کند.

### مسیر Migration

~~~mermaid
flowchart LR
    M["Infrastructure Migrations"]
    CI["Notifications CI"]
    SQL["Idempotent SQL Script"]
    Deploy["Consumer Deployment"]
    DB[("Consumer DB")]
    Check["Startup Schema Check"]

    M --> CI --> SQL --> Deploy --> DB --> Check

    classDef source fill:#dbeafe,stroke:#2563eb,color:#1e3a8a,stroke-width:2px
    classDef artifact fill:#fef3c7,stroke:#d97706,color:#78350f,stroke-width:2px
    classDef database fill:#fee2e2,stroke:#dc2626,color:#7f1d1d,stroke-width:2px
    classDef check fill:#dcfce7,stroke:#16a34a,color:#14532d,stroke-width:2px

    class M,CI source
    class SQL,Deploy artifact
    class DB database
    class Check check
~~~

## ۱۴. بررسی اتصال و Schema در Startup

Hosting در شروع پردازش:

1. شروع سرویس را Log می‌کند.
2. تنظیمات محلی را اعتبارسنجی می‌کند.
3. تست اتصال دیتابیس را به‌صورت Async انجام می‌دهد.
4. نتیجه تست اتصال را با مدت زمان و اطلاعات غیرحساس Log می‌کند.
5. پس از اتصال موفق، Schema و SchemaVersion را بررسی می‌کند.
6. در صورت سازگاری، Polling آغاز می‌شود.
7. در صورت قطعی موقت دیتابیس، خطا ثبت می‌شود و بررسی در چرخه بعدی تکرار می‌شود.
8. در صورت ناسازگاری قطعی Schema، پردازش Notifications متوقف می‌شود؛ Host مصرف‌کننده متوقف نمی‌شود.

## ۱۵. معیار پذیرش دیتابیس

- [ ] Schema در تمام محیط‌ها notifications باشد.
- [ ] ClientSdk هیچ Migrationای اجرا نکند.
- [ ] Migration فقط در Infrastructure نگهداری شود.
- [ ] Script نسخه‌دار در CI تولید شود.
- [ ] SchemaVersions و EF Migration History قابل بررسی باشند.
- [ ] Claim در اجرای چند Replica اتمیک باشد.
- [ ] LockToken در Update نتیجه بررسی شود.
- [ ] ارسال Telegram داخل Transaction دیتابیس نباشد.
- [ ] خطای Outbox باعث Rollback فروش نشود.
