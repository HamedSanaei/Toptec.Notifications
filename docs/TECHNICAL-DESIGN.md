# سند طراحی فنی (Technical Design Document)

**محصول:** Toptec.Notifications  
**نسخه طراحی:** 1.0  
**نسخه هدف محصول:** 0.1.0  
**Target Framework:** net8.0 و net10.0  
**وضعیت:** مبنای پیاده‌سازی نسخه اول

---

## ۱. هدف سند

این سند معماری و رفتار فنی Toptec.Notifications را به شکلی توضیح می‌دهد که توسعه‌دهنده‌ای که پیش‌تر با پروژه آشنا نبوده است بتواند اجزای سیستم، دلیل وجود هر پروژه، مسیر ثبت و ارسال پیام، نحوه استقرار و مسئولیت هر بخش را درک کند.

این سند مرجع تصمیمات فنی نسخه اول است. در صورت نیاز به تغییر هر تصمیم، ابتدا باید تغییر در سند ثبت و تأیید شود؛ سپس کد مطابق آن تغییر کند.

## ۲. مسئله‌ای که محصول حل می‌کند

برنامه مصرف‌کننده ممکن است پس از انجام یک عملیات کسب‌وکار، نیاز به ارسال پیام داشته باشد؛ برای مثال پس از ثبت فروش بیمه، یک پیام به کانال خصوصی Telegram ارسال شود.

ارسال مستقیم پیام در مسیر ثبت فروش مشکلاتی ایجاد می‌کند:

- قطعی اینترنت یا Telegram می‌تواند مسیر اصلی عملیات فروش را مختل کند.
- زمان پاسخ Provider می‌تواند درخواست کاربر را طولانی کند.
- اگر پیام ارسال نشود، ممکن است لازم باشد دوباره ارسال شود.
- ارسال تکراری یک اعلان باید کنترل شود.
- نباید خطای ارسال اعلان باعث Rollback شدن فروش شود.

Toptec.Notifications این مسئولیت را با الگوی Outbox از مسیر اصلی کسب‌وکار جدا می‌کند.

## ۳. اهداف نسخه اول

1. ارائه کتابخانه قابل استفاده مجدد و مستقل از Insurance AI.
2. ثبت درخواست اعلان در Outbox دیتابیس مصرف‌کننده.
3. پردازش Outbox در BackgroundService داخل Process همان مصرف‌کننده.
4. ارسال واقعی از طریق Telegram.
5. پشتیبانی از HTTP Proxy و SOCKS5 در سطح Telegram Provider.
6. تعریف قرارداد عمومی برای Channelهای آینده بدون پیاده‌سازی آن‌ها.
7. پشتیبانی از Idempotency، Retry و DeadLetter.
8. مدیریت و ثبت شفاف خطاهای Notifications بدون متوقف کردن Host مصرف‌کننده.
9. انتشار پنج پروژه به‌صورت NuGet خصوصی و معرفی دو Package به‌عنوان ورودی رسمی.
10. پشتیبانی هم‌زمان از net8.0 و net10.0.

## ۴. خارج از محدوده نسخه اول

موارد زیر عمداً در نسخه اول ساخته نمی‌شوند:

- اجرای Notifications به‌عنوان Microservice یا Process مستقل.
- Worker Executable، NuGet Tool یا CLI.
- Docker Image مستقل برای Notifications.
- Supervisor، Self-Healing یا مکانیزم Restart داخلی.
- API Endpoint و Authentication.
- IdentityServer یا هر نوع وابستگی به Identity مرکزی.
- پیاده‌سازی واقعی SMS، Email، Push یا سایر Providerها.
- اجرای خودکار Migration هنگام Startup.
- Rollback کردن عملیات کسب‌وکار مصرف‌کننده به دلیل خطای ثبت یا ارسال اعلان.

## ۵. تصمیم معماری: کتابخانه مستقل، اجرای درون‌فرآیندی

Toptec.Notifications از نظر توسعه و انتشار محصول مستقلی است؛ اما در نسخه اول سرویس مستقلی از نظر Process نیست.

Insurance AI تنها Host اجرایی است. Hosting Package یک BackgroundService به Host موجود اضافه می‌کند. با شروع Insurance AI، پردازش اعلان‌ها آغاز می‌شود و هنگام خاموش شدن Host، پردازش نیز به شکل کنترل‌شده متوقف می‌شود.

~~~mermaid
flowchart TB
    subgraph Process["Process واحد: Insurance AI"]
        direction TB
        API["Host موجود Insurance AI"]
        Business["Application و منطق کسب‌وکار"]
        SDK["Notifications.ClientSdk"]
        Hosted["Notifications.Hosting"]
        Processor["Application Processor"]
        Infrastructure["Notifications.Infrastructure"]

        API --> Business
        Business --> SDK
        API --> Hosted
        Hosted --> Processor
        Processor --> Infrastructure
    end

    DB[("دیتابیس Insurance AI<br/>notifications.OutboxMessages")]
    Telegram["Telegram Bot API"]

    SDK -->|"ثبت Outbox"| DB
    Infrastructure -->|"Claim و Update"| DB
    Infrastructure -->|"HTTPS / Proxy"| Telegram

    classDef host fill:#dbeafe,stroke:#2563eb,color:#1e3a8a,stroke-width:2px
    classDef public fill:#dcfce7,stroke:#16a34a,color:#14532d,stroke-width:2px
    classDef core fill:#fef3c7,stroke:#d97706,color:#78350f,stroke-width:2px
    classDef storage fill:#fee2e2,stroke:#dc2626,color:#7f1d1d,stroke-width:2px
    classDef external fill:#f3e8ff,stroke:#9333ea,color:#581c87,stroke-width:2px

    class API,Business host
    class SDK,Hosted public
    class Processor,Infrastructure core
    class DB storage
    class Telegram external
~~~

### پیامدهای این تصمیم

- استقرار ساده‌تر است؛ سرویس جداگانه‌ای وجود ندارد.
- منابع CPU و RAM با Insurance AI مشترک هستند.
- خاموش بودن Insurance AI به معنی توقف پردازش اعلان‌هاست؛ پیام‌ها در Outbox باقی می‌مانند.
- خطاهای داخل Notifications باید در مرز BackgroundService مهار شوند.
- خرابی کل Process، مانند Out of Memory یا توقف اجباری Process، با این معماری قابل جداسازی از Insurance AI نیست.
- در اجرای چند Replica، تمام Replicaها ممکن است BackgroundService داشته باشند؛ بنابراین Claim اتمیک و Lease الزامی است.

## ۶. ساختار Solution

~~~text
Toptec.Notifications/
├── Toptec.Notifications.sln
├── Directory.Build.props
├── Directory.Packages.props
├── global.json
├── NuGet.Config
│
├── src/
│   ├── Toptec.Notifications.Domain/
│   ├── Toptec.Notifications.Application/
│   ├── Toptec.Notifications.Infrastructure/
│   ├── Toptec.Notifications.Hosting/
│   └── Toptec.Notifications.ClientSdk/
│
├── tests/
│   ├── Toptec.Notifications.UnitTests/
│   ├── Toptec.Notifications.IntegrationTests/
│   ├── Toptec.Notifications.ArchitectureTests/
│   └── Toptec.Notifications.ClientSdk.Tests/
│
├── docs/
└── .gitlab-ci.yml
~~~

## ۷. مسئولیت پروژه‌ها

| پروژه | مسئولیت | نکته مهم |
|---|---|---|
| Domain | Entity، Value Object، Enum و قواعد دامنه | مستقل از فناوری |
| Application | پردازش پیام، Dispatch، Retry و قراردادهای پردازش | بدون وابستگی به Telegram.Bot یا EF Core |
| Infrastructure | ADO.NET Store، Schema Probe و Telegram Provider | محل وابستگی‌های فناوری |
| Hosting | BackgroundService، تنظیمات پردازش و ثبت DI | Class Library؛ نه Executable |
| ClientSdk | API عمومی انتشار اعلان و ثبت Outbox | بدون EF Core و Telegram.Bot |

### جهت وابستگی‌ها

~~~mermaid
flowchart TB
    Hosting["Hosting"]
    SDK["ClientSdk"]
    Infra["Infrastructure"]
    App["Application"]
    Domain["Domain"]

    Hosting --> Infra
    Hosting --> App
    Hosting --> SDK
    Infra --> App
    Infra --> Domain
    App --> Domain
    SDK --> Domain

    classDef outer fill:#dbeafe,stroke:#2563eb,color:#1e3a8a,stroke-width:2px
    classDef inner fill:#fef3c7,stroke:#d97706,color:#78350f,stroke-width:2px
    classDef core fill:#dcfce7,stroke:#16a34a,color:#14532d,stroke-width:2px

    class Hosting,SDK outer
    class Infra,App inner
    class Domain core
~~~

قانون اصلی: Domain به هیچ پروژه دیگری وابسته نیست. Application فقط Domain را می‌شناسد. Infrastructure جزئیات فنی را پیاده‌سازی می‌کند. Hosting نقطه اتصال پردازش پس‌زمینه به Host مصرف‌کننده است.

## ۸. قراردادهای عمومی و داخلی

قراردادهای مشترک پیام باید در یک محل مرجع تعریف شوند تا ClientSdk و Application مدل‌های متفاوتی از یک پیام نداشته باشند. این قراردادها شامل Channel، محتوای پیام، شناسه Idempotency، Recipient و نسخه Payload هستند.

ClientSdk فقط عملیات ثبت درخواست را ارائه می‌کند. Application و Infrastructure مسئول پردازش و ارسال هستند.

## ۹. چرخه عمر پیام

~~~mermaid
sequenceDiagram
    autonumber
    participant Biz as منطق کسب‌وکار
    participant SDK as ClientSdk
    participant DB as دیتابیس مصرف‌کننده
    participant BG as BackgroundService
    participant App as Application
    participant TG as Telegram

    Biz->>SDK: PublishAsync(message)
    SDK->>DB: ثبت مستقل Outbox
    DB-->>SDK: ذخیره موفق
    SDK-->>Biz: Queued
    Note over Biz,DB: عملیات فروش و ثبت Outbox تراکنش مشترک ندارند
    BG->>DB: Poll و Claim اتمیک
    DB-->>BG: پیام‌های قابل پردازش
    BG->>App: ProcessBatch
    App->>TG: ارسال پیام
    TG-->>App: نتیجه Provider
    App->>DB: ثبت Sent / Retry / DeadLetter
~~~

## ۱۰. تراکنش و استقلال از عملیات کسب‌وکار

ثبت Outbox در تراکنش مستقل انجام می‌شود. Notifications تراکنش فروش را باز نمی‌کند، به آن Enlist نمی‌شود و در صورت خطای ثبت Outbox فروش را Rollback نمی‌کند.

اگر ثبت Outbox ناموفق باشد:
- ClientSdk نتیجه Failed را برمی‌گرداند.
- خطا از طریق Logger پکیج ثبت می‌شود.
- مصرف‌کننده مسئول Recovery و Reconciliation است.
- عملیات فروش موفق قبلی دست‌نخورده باقی می‌ماند.

## ۱۱. نسخه‌بندی و Target Framework

هر پنج پروژه اصلی از دو Target زیر پشتیبانی می‌کنند:

- net8.0
- net10.0

Persistence در تمام Runtime با ADO.NET انجام می‌شود و EF Core حذف شده است. وابستگی‌ها برای هر دو Target تست می‌شوند.

## ۱۲. Logging و مشاهده‌پذیری

Notifications از Microsoft.Extensions.Logging استفاده می‌کند. Provider لاگ (مانند Console، Serilog یا هر Provider موجود) متعلق به Host مصرف‌کننده است؛ اما Category، EventId و متن ساختاریافته رویدادها متعلق به پکیج Notifications هستند.

رویدادهای شروع سرویس، تست اتصال دیتابیس، بررسی Schema، شروع پردازش، خطاهای پردازش، Retry، توقف و Exceptionهای مهارشده باید شفاف ثبت شوند.

جزئیات کامل در LOGGING-AND-ERROR-HANDLING.md آمده است.

## ۱۳. Migration

SQL Migrationها فقط در database/migrations تعریف و نگهداری می‌شوند. Pipeline همان اسکریپت نسخه‌دار تست‌شده را منتشر می‌کند. Deployment پروژه مصرف‌کننده Script را اجرا می‌کند. Hosting هنگام اجرا فقط اتصال دیتابیس و سازگاری Schema را بررسی می‌کند و Migration اجرا نمی‌کند.

نام Schema در نسخه اول ثابت است: notifications.

## ۱۴. امنیت

- Bot Token و Proxy Credentials از Configuration یا Secret Store مصرف‌کننده دریافت می‌شوند.
- Secretها نباید در Log یا Outbox ذخیره شوند.
- Connection String در Log چاپ نمی‌شود.
- Notifications به IdentityServer، Authentication یا Authorization وابسته نیست.
- دسترسی دیتابیس باید به جداول و عملیات موردنیاز Notifications محدود شود.

## ۱۵. محدودیت تحویل پیام

Outbox از گم شدن درخواست در زمان قطعی موقت جلوگیری می‌کند؛ اما ارسال دقیقاً یک‌باره به Telegram را تضمین نمی‌کند. اگر Telegram پیام را دریافت کند ولی برنامه پیش از ثبت وضعیت Sent متوقف شود، احتمال ارسال مجدد وجود دارد. بنابراین تضمین عملی سیستم At-Least-Once است و این محدودیت باید برای مصرف‌کننده روشن باشد.

## ۱۶. معیار پذیرش معماری

- [x] پنج پروژه مطابق مسئولیت‌های تعریف‌شده ساخته شده باشند.
- [x] هیچ وابستگی معکوس یا Circular Dependency وجود نداشته باشد.
- [x] هیچ پروژه‌ای به EF Core وابسته نباشد و ClientSdk فاقد Telegram.Bot باشد.
- [x] Hosting یک Class Library باشد و Executable مستقل نداشته باشد.
- [x] هیچ API Endpoint یا Authentication ایجاد نشده باشد.
- [x] تمام پروژه‌های اصلی net8.0 و net10.0 را Build کنند.
- [x] Exceptionهای BackgroundService به Host انتشار پیدا نکنند.
- [x] رویدادهای شروع، اتصال دیتابیس، Schema و خطاها لاگ شوند.
- [x] Schema در نسخه اول همواره notifications باشد.

## وضعیت فعلی Persistence

ClientSdk تنها به Domain وابستگی پروژه‌ای دارد. Infrastructure برای خواندن و تغییر Outbox از ADO.NET با پارامترهای صریح، Connection مستقل و Transaction کوتاه Claim استفاده می‌کند. قرارداد Schema نسخه 1 ثابت است؛ Migration منبع مستقل SQL است. تست‌ها با SQL Server واقعی و بدون ORM انجام می‌شوند. نمودارهای مسیر اجرا رابطه فراخوانی Runtime را نمایش می‌دهند و نباید با جهت ProjectReference اشتباه شوند.
