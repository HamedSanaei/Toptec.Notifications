# Telegram Provider و قرارداد کانال‌های اعلان

## ۱. هدف

در نسخه اول، ارسال واقعی فقط برای Telegram پیاده‌سازی می‌شود. قراردادهای عمومی برای کانال‌های دیگر تعریف می‌شوند تا در آینده بتوان Providerهای جدید را بدون وابسته کردن هسته به یک فناوری خاص اضافه کرد.

## ۲. محل Telegram.Bot

پکیج Telegram.Bot فقط در پروژه Toptec.Notifications.Infrastructure نصب و استفاده می‌شود.

هیچ‌کدام از پروژه‌های زیر نباید به Telegram.Bot وابسته باشند:
- Domain
- Application
- ClientSdk
- Hosting

Hosting فقط ثبت DI و تنظیمات Provider را از طریق API عمومی خود فراهم می‌کند. جزئیات Telegram در Infrastructure باقی می‌ماند.

~~~mermaid
flowchart TB
    Dispatcher["Application Dispatcher"]
    Contract["INotificationChannelSender"]
    Sender["TelegramSender"]
    Resolver["TelegramRecipientResolver"]
    Factory["TelegramClientFactory"]
    Http["HttpClient اختصاصی Telegram"]
    Proxy{"نوع Proxy"}
    Direct["اتصال مستقیم"]
    HTTP["HTTP Proxy"]
    SOCKS["SOCKS5 Proxy"]
    Bot["Telegram.Bot"]
    API["Telegram Bot API"]

    Dispatcher --> Contract --> Sender
    Sender --> Resolver
    Sender --> Factory --> Http --> Proxy
    Proxy --> Direct
    Proxy --> HTTP
    Proxy --> SOCKS
    Direct --> Bot
    HTTP --> Bot
    SOCKS --> Bot
    Bot --> API

    classDef app fill:#dbeafe,stroke:#2563eb,color:#1e3a8a,stroke-width:2px
    classDef infra fill:#dcfce7,stroke:#16a34a,color:#14532d,stroke-width:2px
    classDef proxy fill:#fef3c7,stroke:#d97706,color:#78350f,stroke-width:2px
    classDef external fill:#f3e8ff,stroke:#9333ea,color:#581c87,stroke-width:2px

    class Dispatcher,Contract app
    class Sender,Resolver,Factory,Http,Bot infra
    class Proxy,Direct,HTTP,SOCKS proxy
    class API external
~~~

## ۳. مسئولیت کلاس‌ها

| کلاس | مسئولیت |
|---|---|
| TelegramSender | ارسال پیام و تبدیل نتیجه به مدل عمومی |
| TelegramClientFactory | ساخت Client تلگرام |
| TelegramHttpClientFactory | ساخت HttpClient اختصاصی با Proxy |
| TelegramErrorMapper | تبدیل خطاهای Telegram به خطاهای عمومی |
| TelegramRecipientResolver | انتخاب مقصد صریح یا مقصد پیش‌فرض |
| TelegramOptionsValidator | اعتبارسنجی Token، Chat ID و تنظیمات Provider |

## ۴. تنظیمات Telegram

تنظیمات از سمت مصرف‌کننده به Fluent DI داده می‌شوند.

| تنظیم | توضیح |
|---|---|
| BotToken | توکن ربات |
| DefaultChatId | مقصد پیش‌فرض، از جمله شناسه کانال خصوصی |
| RequestTimeout | مهلت درخواست HTTP |
| Proxy.Type | None، Http یا Socks5 |
| Proxy.Host | میزبان Proxy |
| Proxy.Port | پورت Proxy |
| Proxy.Username | نام کاربری اختیاری |
| Proxy.Password | رمز اختیاری |

تنظیمات Proxy فقط در سطح Telegram Provider اعمال می‌شوند. تغییر آن‌ها نباید روی HttpClientهای دیگر Insurance AI اثر بگذارد.

## ۵. انتخاب Recipient

قانون انتخاب مقصد:

1. اگر پیام Recipient صریح داشته باشد، همان مقصد استفاده می‌شود.
2. در غیر این صورت DefaultChatId تنظیم‌شده در Telegram Provider استفاده می‌شود.
3. اگر هیچ مقصدی وجود نداشته باشد، خطای Configuration یا Recipient ایجاد می‌شود و نباید درخواست ناقص به Telegram ارسال شود.

## ۶. مدیریت Token و Secret

- Bot Token فقط از Configuration امن مصرف‌کننده دریافت می‌شود.
- Token نباید در Log، Exception متن‌محور یا Outbox ذخیره شود.
- Proxy Password نیز نباید Log شود.
- Logها فقط باید اطلاعات غیرحساس مانند Channel، MessageId، ErrorCode و مدت درخواست را ثبت کنند.

## ۷. Retry و Rate Limit

Telegram ممکن است به دلیل محدودیت نرخ ارسال یا خطای موقت پاسخ ناموفق بدهد.

Provider باید پاسخ را به خطای عمومی قابل فهم برای Application تبدیل کند. اگر Provider زمان RetryAfter ارائه کرد، سیاست Retry باید آن زمان را رعایت کند.

Retry نباید هم در Telegram.Bot و هم در Application به شکل کنترل‌نشده تکرار شود. مالک اصلی سیاست Retry ارسال، Application است. در TelegramBotClientOptions مقدارهای RetryCount و RetryThreshold صفر تنظیم می‌شوند تا کتابخانه ارسال را تکرار نکند؛ TelegramSender مقدار RetryAfter را در NotificationErrorClassification برمی‌گرداند تا Application زمان Retry را تعیین کند.

خطاهای شبکه و Timeout موقت هستند؛ پاسخ‌های 408 و 5xx موقت، پاسخ‌های 4xx دائمی و پاسخ 429 موقت همراه RetryAfter است. Bot Token نامعتبر (401) و مقصد غیرمجاز (403) نیز خطای دائمی محسوب می‌شوند.

## ۸. محدودیت Exactly-Once

اگر Telegram پیام را پذیرفته باشد اما ثبت نتیجه در Outbox شکست بخورد، ارسال مجدد ممکن است پیام تکراری ایجاد کند. Telegram Provider در نسخه اول تضمین Exactly-Once ارائه نمی‌کند. تضمین عملی Outbox در سطح ارسال خارجی At-Least-Once است.

## ۹. قرارداد کانال‌های آینده

قرارداد عمومی باید به شکلی باشد که هر Channel بتواند:
- نوع Channel خود را معرفی کند.
- Envelope عمومی اعلان را دریافت کند.
- نتیجه ارسال عمومی برگرداند.
- خطای موقت یا دائمی را به شکل قابل طبقه‌بندی گزارش کند.

در نسخه اول فقط TelegramSender پیاده‌سازی می‌شود. برای SMS، Email، Push و سایر Channelها صرفاً قرارداد تعریف می‌شود؛ هیچ سرویس یا اتصال واقعی برای آن‌ها ساخته نمی‌شود.

## ۱۰. معیار پذیرش Telegram

- [x] Telegram.Bot فقط در Infrastructure باشد.
- [x] TelegramSender قرارداد عمومی Application را پیاده‌سازی کند.
- [x] Direct Connection تست شود.
- [x] HTTP Proxy تست شود.
- [x] SOCKS5 Proxy تست شود.
- [x] Default Chat ID درست Resolve شود.
- [x] Recipient صریح بر مقصد پیش‌فرض اولویت داشته باشد.
- [x] Token و Proxy Password در Log ظاهر نشوند.
- [x] Rate Limit و RetryAfter مدیریت شوند.
- [x] خطاهای Provider به مدل عمومی تبدیل شوند.

## وضعیت فعلی و محدودیت تست

اتصال Direct، HTTP Proxy و SOCKS5 با Handler مصنوعی یا Loopback Server تست شده‌اند؛ تست‌ها درخواست Production به Telegram نمی‌فرستند. RequestTimeout باید حداقل یک ثانیه کوتاه‌تر از Lease باشد؛ Proxy اختصاصی است و Redirect خودکار HTTP غیرفعال است. خطای ساخت Sender یا ارسال در مرز پیام مدیریت می‌شود. پیام دارای Recipient صریح بر DefaultChatId اولویت دارد؛ Replicaهای یک منبع باید مقصد پیش‌فرض و Bot یکسان داشته باشند.
