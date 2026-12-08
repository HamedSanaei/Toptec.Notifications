# Consumer sample

A minimal ASP.NET Core app that uses the published ClientSdk and Hosting packages, not project references.

## Run locally

From the repository root:

~~~bash
dotnet build Toptec.Notifications.sln -c Release
dotnet pack Toptec.Notifications.sln -c Release --no-build -o artifacts/packages
dotnet restore samples/Consumer/Consumer.csproj --packages artifacts/consumer-cache-fresh
dotnet build samples/Consumer/Consumer.csproj -c Release --no-restore
dotnet run --project samples/Consumer/Consumer.csproj -f net8.0 -c Release --no-build --no-restore
~~~

Use a clean output directory and a fresh package cache when repacking locally. The sample's NuGet.Config maps Toptec.Notifications packages to the local package output.

Apply the [SQL migration](../../database/migrations/V001__InitialOutbox.sql) externally before publishing. Configure the following environment variables or equivalent secure settings:

- ConnectionStrings__Notifications
- Notifications__Enabled=true (the worker is disabled by default)
- Notifications__Telegram__BotToken
- Notifications__Telegram__DefaultChatId

Send POST /demo to queue a sample notification. GET / reports that the sample is running. Queued confirms persistence, not delivery. This is a local demo with an unauthenticated endpoint; do not expose it in production.

See the [main README](../../README.md) for a minimal DI and publishing example.
