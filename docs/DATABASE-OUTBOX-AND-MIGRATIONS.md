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

    DB --> Business
    DB --> N
    N --> Outbox
    N --> Version

    classDef business fill:#dbeafe,stroke:#2563eb,color:#1e3a8a,stroke-width:2px
    classDef notification fill:#dcfce7,stroke:#16a34a,color:#14532d,stroke-width:2px
    classDef db fill:#fee2e2,stroke:#dc2626,color:#7f1d1d,stroke-width:2px

    class Business business
    class N,Outbox,Version notification
    class DB db
~~~

## ۳. مالکیت دیتابیس

| موضوع | مسئول |
|---|---|
| انتخاب دیتابیس و Connection String | مصرف‌کننده |
| انتخاب نام Schema | Notifications؛ ثابت notifications |
| تعریف جدول‌ها | database/migrations |
| تعریف و نگهداری Migration | database/migrations |
| انتشار SQL Script نسخه‌بندی‌شده | Pipeline Notifications |
| اجرای Script | Deployment مصرف‌کننده |
| بررسی سازگاری Schema | Hosting/Infrastructure |
| اجرای Migration در Startup | انجام نمی‌شود |

## ۴. جدول OutboxMessages

ساختار نسخه اول در اسکریپت V001__InitialOutbox.sql تثبیت شده است:

| ستون | نوع SQL | محدودیت / کاربرد |
|---|---|---|
| Id | uniqueidentifier | کلید اصلی؛ شناسه یکتای پیام |
| SourceSystem | nvarchar(128) | سیستم ثبت‌کننده |
| Channel | tinyint | مقدار عددی NotificationChannel |
| Recipient | nvarchar(512) NULL | مقصد صریح |
| Payload | nvarchar(max) | JSON نسخه‌دار محتوا و metadata مرتبط |
| PayloadVersion | int | نسخه قرارداد Payload؛ بزرگ‌تر از صفر |
| PayloadHash | char(64) | SHA-256 به‌صورت Hex برای مقایسه Idempotency |
| IdempotencyKey | nvarchar(256) | کلید حساس به Case |
| CorrelationId | nvarchar(128) NULL | شناسه رهگیری |
| Status | tinyint | وضعیت چرخه عمر؛ مقادیر 1 تا 5 |
| AttemptCount | int | تعداد Claimها؛ مقدار اولیه صفر |
| NextAttemptAt | datetimeoffset(7) NULL | زمان مجاز تلاش بعدی |
| LockedUntil | datetimeoffset(7) NULL | پایان Lease پردازشگر |
| LockToken | uniqueidentifier NULL | مالکیت Claim جاری |
| CreatedAt | datetimeoffset(7) | زمان ثبت UTC |
| UpdatedAt | datetimeoffset(7) | زمان آخرین تغییر UTC |
| SentAt | datetimeoffset(7) NULL | زمان پذیرش موفق توسط Provider |
| LastErrorCode | nvarchar(128) NULL | کد امن و ماشینی آخرین خطا |
| LastError | nvarchar(2048) NULL | توضیح پالایش‌شده؛ بدون Secret |
| ProviderMessageId | nvarchar(256) NULL | شناسه برگشتی Provider |

Payload با قرارداد JSON ثابت و مستقل از Provider ذخیره می‌شود. در نسخه فعلی فقط TextContent پشتیبانی می‌شود. Hash از نسخه Payload، نوع و متن Content، Recipient و CorrelationId ساخته می‌شود؛ بنابراین تغییر هرکدام از این مقادیر با IdempotencyKey یکسان، تعارض محسوب می‌شود.

IdempotencyKey با Collation برابر Latin1_General_100_BIN2 ذخیره می‌شود تا رفتار Case-sensitive قرارداد Domain در دیتابیس نیز حفظ شود. Unique Index با نام UX_OutboxMessages_Idempotency ترکیب SourceSystem، Channel و IdempotencyKey را یکتا می‌کند. Index پردازش با نام IX_OutboxMessages_Claim مسیر انتخاب پیام‌های قابل Claim را پوشش می‌دهد.

Check Constraintها مقادیر Channel و Status، مثبت بودن PayloadVersion، غیرمنفی بودن AttemptCount و سازگاری LockToken/LockedUntil با Processing و NextAttemptAt با RetryScheduled را در سطح دیتابیس تضمین می‌کنند.

توکن ربات، رمز Proxy و Connection String نباید در Payload یا ستون‌های Outbox ذخیره شوند.

## ۵. SchemaVersions و تاریخچه نسخه

جدول SchemaVersions شامل Component به‌عنوان کلید اصلی، Version و UpdatedAt است. اسکریپت V001 رکورد Toptec.Notifications با Version برابر 1 را درج می‌کند. نسخه Schema مستقل از Product/NuGet و Payload Version است.

Runtime فقط جدول OutboxMessages، جدول SchemaVersions و رکورد نسخه منطقی را بررسی می‌کند. هیچ وابستگی به EF Core یا جدول __EFMigrationsHistory ندارد. در دیتابیس نسخه قبلی، جدول تاریخچه EF بدون تغییر باقی می‌ماند؛ در دیتابیس جدید اصلاً ایجاد نمی‌شود.

## ۶. وضعیت‌های پیام

~~~mermaid
stateDiagram-v2
    [*] --> Pending
    Pending --> Processing: Claim اتمیک
    Processing --> Sent: ارسال موفق
    Processing --> RetryScheduled: خطای موقت
    Processing --> DeadLetter: خطای دائمی یا اتمام تلاش
    RetryScheduled --> Processing: زمان Retry
    Processing --> Processing: Reclaim پس از انقضای Lease
    Sent --> [*]
    DeadLetter --> [*]
~~~

| وضعیت | مقدار ذخیره‌شده | توضیح |
|---|---:|---|
| Pending | 1 | آماده پردازش |
| Processing | 2 | توسط یک پردازشگر Claim شده و Lease فعال دارد |
| RetryScheduled | 3 | ارسال ناموفق موقت و زمان تلاش بعدی مشخص شده |
| Sent | 4 | Provider ارسال را پذیرفته است |
| DeadLetter | 5 | پیام با خطای دائمی یا اتمام تلاش قابل ارسال نیست |

مقادیر عددی Enum قرارداد دیتابیس هستند و نباید در نسخه‌های بعدی جابه‌جا شوند. Check Constraintها همین بازه را enforce می‌کنند.

## ۷. Idempotency

Unique Index با نام UX_OutboxMessages_Idempotency ترکیب SourceSystem، Channel و IdempotencyKey را یکتا می‌کند. ستون IdempotencyKey از Collation دودویی Latin1_General_100_BIN2 استفاده می‌کند تا Case-sensitive بودن قرارداد Domain حفظ شود.

ClientSdk ابتدا Insert انجام می‌دهد و Unique Constraint دیتابیس مرجع نهایی رقابت هم‌زمان است. در صورت خطای Duplicate Key، رکورد موجود خوانده و PayloadHash مقایسه می‌شود:

- کلید جدید: ثبت پیام و بازگرداندن Queued.
- کلید موجود با PayloadHash یکسان: بازگرداندن AlreadyExists.
- کلید موجود با PayloadHash متفاوت: بازگرداندن IdempotencyConflict.

PayloadHash از JSON پایدار شامل PayloadVersion، نوع و متن Content، Recipient و CorrelationId محاسبه می‌شود. بنابراین بررسی صرفاً در حافظه یا قبل از Insert انجام نمی‌شود و Unique Index از Race Condition جلوگیری می‌کند.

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

- Claim با یک دستور UPDATE اتمیک و CTE انجام می‌شود؛ انتخاب و تغییر وضعیت پیام از هم جدا نیستند.
- هر Claim داخل یک Transaction کوتاه انجام می‌شود و پیش از UPDATE یک Application Lock انحصاری و مشترک بین Replicaها می‌گیرد؛ این قفل فقط رقابت بین Batchهای Claim را سریالی می‌کند و پس از ثبت Claim آزاد می‌شود.
- Query از UPDLOCK، READPAST، ROWLOCK و READCOMMITTEDLOCK استفاده می‌کند تا پردازشگرها ردیف‌های قفل‌شده را رد کنند و با RCSI نیز سازگار بماند.
- زمان فعلی و پایان Lease از ساعت UTC دیتابیس محاسبه می‌شود.
- هر Claim یک LockToken جدید و مستقل دارد و AttemptCount را یک واحد افزایش می‌دهد.
- پیش از تحویل پیام به پردازشگر، SHA-256 ستون PayloadHash با محتوای Payload مقایسه و نسخه و metadata آن اعتبارسنجی می‌شود.
- پیام دارای Hash نامعتبر، JSON خراب، metadata ناسازگار یا PayloadVersion پشتیبانی‌نشده در همان Transaction به DeadLetter منتقل می‌شود تا یک پیام معیوب مانع Claim پیام‌های سالم نشود.
- Update نتیجه فقط با ترکیب Id، Status=Processing و LockToken معتبر انجام می‌شود؛ نتیجه Claim قدیمی پس از Reclaim دیگر قابل ثبت نیست.
- پیام Processing با LockedUntil منقضی‌شده دوباره قابل Claim است و LockToken جدید دریافت می‌کند.
- RetryScheduled فقط وقتی NextAttemptAt فرا رسیده باشد قابل Claim است.
- تمدید Lease فعلاً پشتیبانی نمی‌شود؛ RequestTimeout باید کمتر از Lease باشد.
- ارسال HTTP به Provider داخل تراکنش Claim یا دیتابیس انجام نمی‌شود.

## ۹. تراکنش مستقل از فروش

Outbox Write در ClientSdk با یک SqlConnection مستقل و با Enlist=false انجام می‌شود؛ بنابراین حتی در صورت وجود TransactionScope در مصرف‌کننده، Connection ثبت اعلان به تراکنش کسب‌وکار Enlist نمی‌شود. هر INSERT یک دستور مستقل و Atomic در SQL Server است و ClientSdk هیچ Retry یا Recovery خودکاری برای آن اجرا نمی‌کند.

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

در نسخه فعلی پاک‌سازی خودکار یا Retention قابل تنظیم پیاده‌سازی نشده است؛ سیاست نگهداری باید توسط عملیات تعیین شود. حذف رکوردهای Sent نباید بدون بررسی باعث از بین رفتن سابقه Idempotency شود. یکی از راه‌ها نگهداری کلیدهای Idempotency در ساختاری مستقل برای بازه اعتبار تعریف‌شده است.

مدت نگهداری و روش پاک‌سازی، تصمیم عملیاتی محیط مصرف‌کننده است؛ حذف بدون کنترل، سابقه Idempotency را از بین می‌برد.

## ۱۳. SQL Migration نسخه‌بندی‌شده

منبع قطعی DDL در مسیر زیر است:

~~~text
database/
├── README.md
└── migrations/
    └── V001__InitialOutbox.sql
~~~

اسکریپت V001 در یک تراکنش مستقل با XACT_ABORT و TRY/CATCH اجرا می‌شود. Application Lock مانع اجرای هم‌زمان Migration توسط چند Deployment می‌شود. در دیتابیس خالی، Schema ثابت و دو جدول و Indexها و Constraintها و رکورد Version=1 ساخته می‌شوند. در دیتابیس سازگار نسخه ۱، اسکریپت هیچ رکوردی را حذف، بازنویسی یا دوباره ایجاد نمی‌کند. ستون‌ها، نوع، طول، nullability، Collation کلید Idempotency، Indexها و وجود Constraintهای فعال و معتبر، Primary Key واقعی و غیرفعال بودن IGNORE_DUP_KEY بررسی می‌شوند؛ Schema ناقص یا نسخه نامعتبر باعث خطا و Rollback می‌شود. این اعتبارسنجی جایگزین بازبینی دستی تغییرات DDL غیرمجاز نیست.

Pipeline همان فایل تست‌شده را بدون تولید مجدد در artifacts/packages/migrations منتشر می‌کند. Deployment مصرف‌کننده باید اسکریپت را روی دیتابیس هدف با حساب مجاز DDL، در Session اختصاصی، خارج از تراکنش قبلی با IMPLICIT_TRANSACTIONS OFF و پیش از فعال کردن Worker اجرا کند. Runtime هیچ Migrationای اجرا نمی‌کند. برای دیتابیس قدیمی دارای نسخه ۱، V001 صرفاً سازگاری را بررسی می‌کند و تاریخچه و داده‌ها را حفظ می‌کند. اسکریپت قدیمی فقط Fixture تست است و نباید در Deployment جدید اجرا شود.

~~~mermaid
flowchart LR
    M["Versioned SQL source"]
    CI["Notifications CI"]
    SQL["Tested V001 artifact"]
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

- [x] Schema در تمام محیط‌ها notifications باشد.
- [x] ClientSdk هیچ Migrationای اجرا نکند.
- [x] Migration فقط در database/migrations نگهداری شود.
- [x] Script نسخه‌دار و Idempotent نگهداری و روی SQL Server دو بار اجرا شود.
- [x] SchemaVersions قابل بررسی باشد؛ تاریخچه قدیمی بدون تغییر حفظ شود.
- [x] Claim در اجرای هم‌زمان چند پردازشگر اتمیک باشد.
- [x] PayloadHash، نسخه و metadata هنگام Claim اعتبارسنجی شوند و Payload نامعتبر بدون متوقف کردن Batch به DeadLetter برود.
- [x] LockToken در Update نتیجه بررسی شود و Token قدیمی بعد از Reclaim رد شود.
- [x] ارسال خارجی داخل Transaction دیتابیس انجام نشود.
- [x] شکست Outbox باعث Rollback تراکنش کسب‌وکار نشود.

## اصلاحات بازبینی نهایی

ثبت نتیجه ارسال، زمان Retry و DeadLetter علاوه بر LockToken و وضعیت Processing، به فعال بودن Lease بر اساس ساعت دیتابیس وابسته است. پس از انقضا، حتی اگر Claim جدید انجام نشده باشد، مالک قبلی مجاز به تغییر وضعیت نیست. در خطای Claim، شکست احتمالی Rollback ثبت می‌شود و خطای اصلی حفظ خواهد شد. تغییر Schema یا Migration جدید برای این اصلاحات لازم نیست.
## تفکیک SourceSystem در Worker

Claim و تغییر وضعیت توسط Hosting به SourceSystem تنظیم‌شده محدود شده‌اند. مقایسه Claim با Collation دودویی انجام می‌شود تا پیام سرویس دیگر اشتباهاً ارسال نشود. نام منبع ثابت است؛ از نام‌های متمایز فقط از نظر بزرگی/کوچکی حروف یا سایر تفاوت‌های نامتمایز در Collation دیتابیس استفاده نکنید، زیرا Unique Index موجود برای SourceSystem از Collation دیتابیس پیروی می‌کند. API سطح پایین Store بدون فیلتر برای ابزارهای مدیریتی و تست باقی مانده است. این اصلاح به Migration جدید نیاز ندارد.

جست‌وجوی پیام تکراری در Publisher نیز SourceSystem را با Collation دودویی مقایسه می‌کند؛ در صورت برخورد Unique Index به علت نام‌های معادل در Collation دیتابیس، نتیجه Failed خواهد بود و شناسه پیام منبع دیگر برگردانده نمی‌شود.

## Persistence یکپارچه با ADO.NET

همه عملیات Publisher، Claim، Schema Probe و تغییر وضعیت با Microsoft.Data.SqlClient و پارامترهای SQL انجام می‌شوند. هر عملیات Connection مستقل با Enlist=false دارد. Claim تراکنش کوتاه ReadCommitted دارد و تغییر وضعیت با یک UPDATE و شرط SourceSystem، Processing، LockToken و Lease فعال بر اساس ساعت SQL Server انجام می‌شود. هیچ ORM یا DbContext در Runtime و تست‌ها وجود ندارد. OUTPUT INTO و SELECT COUNT(*) نتیجه دقیق تغییر ردیف را مستقل از شمارش ردیف‌های Trigger و NOCOUNT مشخص می‌کنند.

## سخت‌گیری در Migration و ثبت پیام

V001 تراکنش فعال یا IMPLICIT_TRANSACTIONS را قبل از تغییر تنظیمات Session با RAISERROR رد می‌کند تا تراکنش فراخواننده Rollback نشود. بررسی Index شامل is_primary_key، ignore_dup_key و is_hypothetical و بررسی ستون شامل computed/identity است. Publisher با OUTPUT INTO و SELECT COUNT(*) ثبت دقیق یک ردیف را تأیید می‌کند؛ اگر Index ناسازگار با IGNORE_DUP_KEY درج را بی‌صدا رد کند، نتیجه Failed خواهد بود، نه Queued. Runtime Probe سبک است و همه تعریف‌های DDL را بررسی نمی‌کند؛ V001 و بازبینی DBA لازم‌اند. Trigger سفارشی روی Outbox پشتیبانی رسمی ندارد؛ تغییرات دستی DDL ممنوع است.
