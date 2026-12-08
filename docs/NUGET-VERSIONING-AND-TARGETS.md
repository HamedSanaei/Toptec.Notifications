# ساختار NuGet، نسخه‌بندی و Multi-Target

## ۱. هدف

این سند نحوه انتشار پنج پروژه Toptec.Notifications در Private NuGet Registry را مشخص می‌کند. همه پنج پروژه Package مستقل دارند، اما فقط دو Package برای مصرف‌کننده نقطه ورود رسمی محسوب می‌شوند.

## ۲. پنج Package منتشرشونده

| پروژه | Package ID | نوع استفاده |
|---|---|---|
| Domain | Toptec.Notifications.Domain | داخلی و انتقالی |
| Application | Toptec.Notifications.Application | داخلی و انتقالی |
| Infrastructure | Toptec.Notifications.Infrastructure | داخلی و انتقالی |
| ClientSdk | Toptec.Notifications.ClientSdk | ورودی رسمی مصرف‌کننده |
| Hosting | Toptec.Notifications.Hosting | ورودی رسمی مصرف‌کننده |

تمام Packageها در Private NuGet Registry منتشر می‌شوند. واژه «رسمی» در این سند به معنی API ورودی مورد پشتیبانی برای مصرف‌کننده است؛ نه Public بودن Feed در اینترنت.

## ۳. مصرف مستقیم و انتقالی

Insurance AI فقط ClientSdk و Hosting را مستقیماً نصب می‌کند. سه Package دیگر از طریق وابستگی‌های NuGet دریافت می‌شوند.

~~~mermaid
flowchart TB
    subgraph Consumer["Insurance AI"]
        App["InsuranceAI.Application"]
        Host["InsuranceAI.API"]
    end

    SDK["ClientSdk<br/>Direct Reference"]
    Hosting["Hosting<br/>Direct Reference"]
    Domain["Domain<br/>Transitive"]
    NotificationsApp["Application<br/>Transitive"]
    Infra["Infrastructure<br/>Transitive"]

    App --> SDK
    Host --> Hosting
    SDK --> Domain
    Hosting --> SDK
    Hosting --> NotificationsApp
    Hosting --> Infra
    NotificationsApp --> Domain
    Infra --> NotificationsApp

    classDef direct fill:#dcfce7,stroke:#16a34a,color:#14532d,stroke-width:2px
    classDef transitive fill:#fef3c7,stroke:#d97706,color:#78350f,stroke-width:2px
    classDef consumer fill:#dbeafe,stroke:#2563eb,color:#1e3a8a,stroke-width:2px

    class App,Host consumer
    class SDK,Hosting direct
    class Domain,NotificationsApp,Infra transitive
~~~

## ۴. نسخه Release

نسخه تمام پنج Package در Release اول:

~~~text
0.1.0
~~~

نسخه Packageها باید هماهنگ باشد. انتشار ClientSdk با نسخه‌ای که به Domain ناسازگار وابسته است مجاز نیست. Pipeline باید سازگاری زنجیره وابستگی را بررسی کند.

## ۵. سه سطح Versioning

| سطح | نسخه اولیه | مفهوم |
|---|---:|---|
| Product / NuGet | 0.1.0 | نسخه Release کتابخانه‌ها |
| Database Schema | 1 | نسخه ساختار دیتابیس |
| Notification Payload | 1 | نسخه قرارداد محتوای پیام |

این سه نسخه مستقل‌اند. تغییر داخلی Telegram Provider لزوماً نیازمند تغییر Schema یا Payload نیست.

## ۶. Multi-Target Framework

تمام پنج پروژه اصلی باید هر دو Target را در خروجی خود داشته باشند:

~~~xml
<PropertyGroup>
  <TargetFrameworks>net8.0;net10.0</TargetFrameworks>
  <Nullable>enable</Nullable>
  <ImplicitUsings>enable</ImplicitUsings>
  <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
</PropertyGroup>
~~~

| پروژه | net8.0 | net10.0 |
|---|:---:|:---:|
| Domain | بله | بله |
| Application | بله | بله |
| Infrastructure | بله | بله |
| Hosting | بله | بله |
| ClientSdk | بله | بله |

تست‌ها نیز باید در CI روی هر دو Target اجرا شوند.

## ۷. مدیریت نسخه وابستگی‌ها

نسخه Packageهای NuGet با Central Package Management در Directory.Packages.props نگهداری می‌شود.

Infrastructure به EF Core وابسته است؛ بنابراین نسخه EF Core باید با Target سازگار باشد:

| Target | EF Core SQL Server | EF Core Design |
|---|---|---|
| net8.0 | 8.0.34 | 8.0.34 |
| net10.0 | 10.0.15 | 10.0.15 |

EF Core 10 فقط برای net10.0 و EF Core 8 فقط برای net8.0 Restore می‌شود. Package مربوط به EF Core Design در Infrastructure با PrivateAssets=all تعریف شده و Dependency زمان اجرا برای مصرف‌کننده ایجاد نمی‌کند. ابزار dotnet-ef با نسخه 8.0.34 در فایل .config/dotnet-tools.json تثبیت شده است تا Migration و SQL Script از Target net8.0 تولید شوند؛ همان Migration در هر دو Target Build و تست می‌شود.

ClientSdk از EF Core استفاده نمی‌کند و برای SQL از ADO.NET و Microsoft.Data.SqlClient استفاده می‌کند. Telegram.Bot فقط در Infrastructure قرار دارد.

## ۸. مرز وابستگی‌های هر پروژه

| فناوری | Domain | Application | Infrastructure | Hosting | ClientSdk |
|---|:---:|:---:|:---:|:---:|:---:|
| EF Core | خیر | خیر | بله | انتقالی | خیر |
| Telegram.Bot | خیر | خیر | بله | انتقالی | خیر |
| Microsoft.Data.SqlClient | خیر | خیر | در صورت نیاز | انتقالی | بله |
| Microsoft.Extensions.Logging.Abstractions | خیر | در صورت نیاز | بله | بله | بله |
| Microsoft.Extensions.Hosting | خیر | خیر | خیر | بله | خیر |
| ASP.NET Core | خیر | خیر | خیر | خیر | خیر |
| IdentityServer | خیر | خیر | خیر | خیر | خیر |
| Insurance AI | خیر | خیر | خیر | خیر | خیر |

Hosting از Abstractionهای Hosting در .NET برای BackgroundService استفاده می‌کند؛ این موضوع به معنی وابستگی به ASP.NET Core یا ایجاد Endpoint نیست.

## ۹. نکات بسته‌بندی NuGet

- هر پنج پروژه باید Package ID مشخص و Metadata کامل داشته باشند.
- ProjectReferenceهای داخلی باید در Package Metadata به Dependencyهای NuGet تبدیل شوند.
- DLLهای داخلی نباید با روش دستی و بدون Dependency Metadata در یک Package کپی شوند.
- نسخه Dependencyهای داخلی باید با Release محصول هماهنگ باشد.
- Insurance AI فقط دو Package رسمی را مستقیم Reference می‌کند.
- نصب Packageها باید از Private Feed انجام شود.
- Credentialهای Feed نباید در Repository Commit شوند.
- NuGet.Config باید منبع Feed را تعریف کند و Credential از روش امن CI یا Credential Provider تأمین شود.

## ۱۰. Pipeline انتشار

~~~mermaid
flowchart TD
    Commit["Commit / Tag"]
    Restore["Restore"]
    Build8["Build net8.0"]
    Build10["Build net10.0"]
    Tests["Unit + Integration + Architecture Tests"]
    Pack["Pack هر پنج پروژه"]
    Validate["اعتبارسنجی وابستگی و نسخه‌ها"]
    Publish["Publish به Private NuGet Registry"]
    SQL["تولید Migration SQL Artifact"]
    Release["Release 0.1.0"]

    Commit --> Restore
    Restore --> Build8
    Restore --> Build10
    Build8 --> Tests
    Build10 --> Tests
    Tests --> Pack --> Validate
    Validate --> Publish
    Validate --> SQL
    Publish --> Release
    SQL --> Release

    classDef source fill:#dbeafe,stroke:#2563eb,color:#1e3a8a,stroke-width:2px
    classDef test fill:#fef3c7,stroke:#d97706,color:#78350f,stroke-width:2px
    classDef publish fill:#dcfce7,stroke:#16a34a,color:#14532d,stroke-width:2px
    classDef artifact fill:#f3e8ff,stroke:#9333ea,color:#581c87,stroke-width:2px

    class Commit,Restore,Build8,Build10 source
    class Tests,Validate test
    class Pack,Publish,Release publish
    class SQL artifact
~~~

## ۱۱. کنترل کیفیت Release

قبل از انتشار باید موارد زیر بررسی شوند:

- Build موفق هر پنج پروژه روی net8.0 و net10.0.
- اجرای تست‌ها روی هر دو Target.
- تولید پنج Nupkg.
- بررسی Dependency Metadata هر Package.
- نصب ClientSdk و Hosting در یک پروژه نمونه مستقل.
- تأیید اینکه مصرف‌کننده فقط دو Package مستقیم لازم دارد.
- عدم حضور EF Core و Telegram.Bot در Dependencyهای ClientSdk.
- عدم وجود وابستگی به ASP.NET Core، IdentityServer یا Insurance AI.
- تولید Migration Script نسخه‌دار.
- یکسان بودن Product Version پنج Package.

## ۱۲. نتیجه

پنج Package در Feed خصوصی منتشر می‌شوند؛ اما توسعه‌دهنده مصرف‌کننده فقط با دو Package ClientSdk و Hosting کار می‌کند. سه Package دیگر جزئیات معماری داخلی هستند و از طریق Dependency Graph دریافت می‌شوند.
