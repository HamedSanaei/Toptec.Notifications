# قراردادهای هسته اعلان (Core Contracts)

این سند جزئیات قراردادهای Domain و Application را که در Task 1 پیاده‌سازی شده‌اند، مشخص می‌کند. مرجع معماری و تصمیمات محصول همچنان اسناد TECHNICAL-DESIGN.md و DECISIONS.md هستند.

## ۱. مرز مسئولیت‌ها

- Domain مدل پیام، مقادیر دامنه، اعتبارسنجی و نتیجه ثبت درخواست را تعریف می‌کند.
- Application قراردادهای Dispatch، ارسال Channel و طبقه‌بندی خطا را تعریف می‌کند.
- Domain به هیچ پروژه یا فناوری زیرساختی وابسته نیست.
- Application فقط Domain را Reference می‌کند.
- Domain و Application به Provider، SQL، ORM، Telegram.Bot یا Hosting وابسته نیستند؛ پیاده‌سازی‌های واقعی در لایه‌های جداگانه تکمیل شده‌اند.

## ۲. مدل درخواست و Envelope

### NotificationMessage

مدل ورودی عمومی برای درخواست اعلان است و مطابق نمونه مستند Fluent Integration ساخته می‌شود:

- Channel: کانال مقصد و اجباری؛ مقدار پیش‌فرض Enum معتبر نیست.
- Content: محتوای مستقل از Channel و اجباری؛ در نسخه اول هسته، TextContent ارائه شده است.
- IdempotencyKey: کلید جلوگیری از ثبت تکراری و اجباری.
- Recipient: مقصد صریح و اختیاری.
- CorrelationId: شناسه رهگیری اختیاری.

SourceSystem و PayloadVersion از ورودی کسب‌وکار دریافت نمی‌شوند؛ این مقادیر هنگام ساخت Envelope توسط مرز انتشار تعیین می‌شوند.

### NotificationEnvelope

Envelope نمایش تغییرناپذیر پیام برای پردازش و Dispatch است و موارد زیر را نگه می‌دارد:

- شناسه یکتای Notification از نوع Guid.
- SourceSystem و Channel.
- Content اجباری و Recipient اختیاری.
- PayloadVersion و IdempotencyKey اجباری.
- CorrelationId اختیاری.
- CreatedAt از نوع DateTimeOffset که هنگام ساخت به UTC تبدیل می‌شود.

نسخه فعلی قرارداد Payload برابر 1 است. نسخه Payload مستقل از نسخه NuGet و نسخه Schema دیتابیس است.

## ۳. Channel و Content

NotificationChannel شامل Telegram، Sms، Email و Push است. وجود یک مقدار در Enum به معنی وجود Provider واقعی آن نیست؛ مطابق ADR-060 و ADR-061، فقط Telegram در نسخه اول Provider واقعی خواهد داشت و سایر Channelها فعلاً قرارداد هستند.

Recipient یک مقدار عمومی و مستقل از فناوری است. Domain فرمت Chat ID یا Username تلگرام را اعتبارسنجی نمی‌کند؛ تفسیر مقصد بر عهده Provider مربوطه است.

NotificationContent قابل توسعه است. TextContent متن غیرخالی را نگه می‌دارد و هیچ وابستگی به Telegram.Bot یا محدودیت‌های Provider ندارد.

## ۴. قواعد اعتبارسنجی Domain

- SourceSystem و IdempotencyKey اجباری‌اند و نباید خالی یا صرفاً whitespace باشند.
- Recipient و CorrelationId اختیاری‌اند؛ در صورت ارائه نباید خالی یا صرفاً whitespace باشند.
- فاصله ابتدا و انتهای مقادیر متنی حذف می‌شود؛ حروف IdempotencyKey تغییر Case نمی‌کنند.
- Channel باید یکی از مقادیر تعریف‌شده باشد؛ مقدار پیش‌فرض صفر معتبر نیست.
- Content باید موجود باشد و TextContent متن غیرخالی داشته باشد.
- شناسه Envelope نباید Guid.Empty باشد.
- زمان ایجاد Envelope باید تعیین شده باشد.
- PayloadVersion باید عددی بزرگ‌تر از صفر باشد و مقدار پیش‌فرض نامعتبر ندارد.
- Domain محدودیت طول وابسته به SQL تعریف نمی‌کند؛ ClientSdk پیش از I/O محدودیت SourceSystem=128، IdempotencyKey=256، Recipient=512 و CorrelationId=128 را اعمال می‌کند.

## ۵. نتیجه Publish

NotificationPublishResult فقط نتیجه ثبت درخواست در Outbox را توصیف می‌کند:

| Status | معنی |
|---|---|
| Queued | درخواست جدید در Outbox ثبت شده است |
| AlreadyExists | همان SourceSystem، Channel و IdempotencyKey با محتوای یکسان قبلاً ثبت شده است |
| Failed | ثبت Outbox ناموفق بوده است؛ ErrorCode در صورت وجود فقط کد امن و ماشینی است |
| IdempotencyConflict | کلید یکسان با PayloadHash متفاوت استفاده شده است |

Queued به معنی ارسال موفق Provider نیست. ErrorCode اختیاری باید فقط شامل حروف و ارقام ASCII و جداکننده‌های نقطه، خط تیره یا زیرخط باشد؛ متن Exception، پیام آزاد و Secret نباید به‌عنوان ErrorCode برگردانده شوند.

## ۶. قراردادهای Application

### INotificationDispatcher

مسئولیت قراردادی Dispatch یک NotificationEnvelope به Sender متناظر با Channel را مشخص می‌کند.

### INotificationChannelSender

هر Provider باید Channel خود را اعلام کند و یک Envelope را به NotificationDeliveryResult تبدیل کند. این قرارداد برای Telegram و Providerهای آینده یکسان است.

### INotificationErrorClassifier

Exceptionهای Provider را به NotificationErrorClassification مستقل از فناوری تبدیل می‌کند. مدل خطا شامل ErrorCode، نوع Transient یا Permanent و RetryAfter اختیاری است. RetryAfter در صورت ارائه باید مثبت باشد. ErrorCode باید کد پایدار و ماشینی باشد، نه متن Exception یا اطلاعات حساس.

### NotificationDeliveryResult

نتیجه ارسال Provider را مشخص می‌کند:
- Success می‌تواند ProviderMessageId داشته باشد.
- Failure باید NotificationErrorClassification داشته باشد.
- متن Exception و اطلاعات حساس بخشی از این قرارداد نیستند.

Dispatcher و RetryPolicy در Application و Sender و Error Classifier تلگرام در Infrastructure پیاده‌سازی شده‌اند.

## ۷. مرزهای وابستگی

| پروژه | وابستگی پروژه‌ای مجاز |
|---|---|
| Domain | ندارد |
| Application | فقط Domain |
| Infrastructure | Application و Domain |
| ClientSdk | فقط Domain |
| Hosting | Application، Infrastructure و ClientSdk |

Architecture Tests این جهت وابستگی‌ها، نبود چرخه و نبود وابستگی‌های ممنوع در Core را بررسی می‌کنند.

## قرارداد عملیاتی فعلی

INotificationOutboxStore Claim اتمیک و سه تغییر وضعیت دارای Token و Lease را تعریف می‌کند. پیاده‌سازی ADO.NET این قرارداد در Infrastructure قرار دارد. خروجی Claim می‌تواند خالی یا کوچک‌تر از Batch درخواستی باشد؛ پیام‌های Payload نامعتبر داخل Transaction به DeadLetter منتقل می‌شوند. نتیجه false از تغییر وضعیت یعنی مالکیت معتبر تأیید نشده است. Publisher و Delivery نتیجه‌های جداگانه دارند؛ هیچ‌کدام تضمین Exactly-Once خارجی نیستند.
