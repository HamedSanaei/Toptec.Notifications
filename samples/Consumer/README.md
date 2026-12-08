# نمونه مصرف‌کننده Notifications

این برنامه فقط دو Package رسمی نسخه 0.1.0 را مستقیماً نصب می‌کند؛ ProjectReference ندارد و به سه Package داخلی به‌شکل انتقالی دسترسی دارد.

## اجرا

از ریشه ریپازیتوری ابتدا Build و Pack را اجرا کنید:

```bash
dotnet build Toptec.Notifications.sln -c Release
dotnet pack Toptec.Notifications.sln -c Release --no-build -o artifacts/packages
dotnet restore samples/Consumer/Consumer.csproj --packages artifacts/consumer-cache-fresh
dotnet build samples/Consumer/Consumer.csproj -c Release --no-restore
dotnet run --project samples/Consumer/Consumer.csproj -f net8.0 -c Release --no-build --no-restore
```

پردازش پیش‌فرض خاموش است. برای اتصال واقعی، ConnectionStrings__Notifications، Notifications__Enabled=true و در صورت استفاده از Telegram، Notifications__Telegram__BotToken و Notifications__Telegram__DefaultChatId را با Secret Store یا Environment Variable تأمین کنید. پیش از فعال کردن پردازش، SQL نسخه‌دار را جداگانه اعمال کنید؛ Host خودکار Migration نمی‌کند.

GET / برای بررسی پاسخ Host و POST /demo برای ثبت نمونه پیام استفاده می‌شود. نتیجه Queued فقط ثبت Outbox است. این API صرفاً نمونه محلی است و برای انتشار عمومی یا استفاده در محیط Production طراحی نشده است.

برای تکرار آزمون پس از Pack مجدد نسخه یکسان، از یک مسیر Cache تازه استفاده کنید تا NuGet پکیج قدیمی را از Cache برنگرداند. NuGet.Config اختصاصی نمونه، Toptec.Notifications.* را فقط به خروجی Pack محلی نگاشت می‌کند.
قبل از فعال کردن Worker، [V001](../../database/migrations/V001__InitialOutbox.sql) را طبق [راهنمای دیتابیس](../../database/README.md) اعمال کنید. هیچ EF Core در وابستگی‌های نمونه وجود ندارد. مسیر Cache مثال باید در هر بار Pack مجدد نسخه یکسان، جدید و استفاده‌نشده باشد.
