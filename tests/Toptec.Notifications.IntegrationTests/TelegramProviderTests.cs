using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Telegram.Bot;
using Toptec.Notifications.Application.Enums;
using Toptec.Notifications.Domain.Abstractions;
using Toptec.Notifications.Domain.Entities;
using Toptec.Notifications.Domain.ValueObjects;
using Toptec.Notifications.Infrastructure.Telegram;
using Xunit;

namespace Toptec.Notifications.IntegrationTests;

/// <summary>
/// Exercises Telegram routing, classification, cancellation and direct or proxy transport behavior.
/// </summary>
/// <remarks>
/// Uses fake API responses and local loopback servers, not a production bot.
/// </remarks>
public sealed class TelegramProviderTests
{
    private const string ValidBotToken =
        "123456789:ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghi";

    /// <summary>
    /// Verifies that options validator rejects invalid token without echoing secret.
    /// </summary>
    [Fact]
    public void Options_validator_rejects_invalid_token_without_echoing_secret()
    {
        const string invalidToken = "not-a-valid-secret-token";
        var options = new TelegramOptions { BotToken = invalidToken };

        var exception = Assert.Throws<ArgumentException>(
            () => TelegramOptionsValidator.Validate(options));

        Assert.DoesNotContain(invalidToken, exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies that options validator rejects proxy without a valid port.
    /// </summary>
    [Fact]
    public void Options_validator_rejects_proxy_without_a_valid_port()
    {
        var options = new TelegramOptions
        {
            BotToken = ValidBotToken,
            Proxy = new TelegramProxyOptions
            {
                Type = ProxyType.Http,
                Host = "127.0.0.1",
                Port = 0
            }
        };

        Assert.Throws<ArgumentOutOfRangeException>(
            () => TelegramOptionsValidator.Validate(options));
    }

    /// <summary>
    /// Verifies that options validator does not echo proxy password for invalid credentials.
    /// </summary>
    [Fact]
    public void Options_validator_does_not_echo_proxy_password_for_invalid_credentials()
    {
        const string proxyPassword = "proxy-secret-must-not-leak";
        var options = new TelegramOptions
        {
            BotToken = ValidBotToken,
            Proxy = new TelegramProxyOptions
            {
                Type = ProxyType.Http,
                Host = "127.0.0.1",
                Port = 8080,
                Password = proxyPassword
            }
        };

        var exception = Assert.Throws<ArgumentException>(
            () => TelegramOptionsValidator.Validate(options));

        Assert.DoesNotContain(proxyPassword, exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies that client factory creates a client with an owned transport.
    /// </summary>
    [Fact]
    public void Client_factory_creates_a_client_with_an_owned_transport()
    {
        using var handle = new TelegramClientFactory().Create(CreateOptions());

        Assert.IsAssignableFrom<ITelegramBotClient>(handle.Client);
    }

    /// <summary>
    /// Verifies that recipient resolver prefers explicit recipient over default chat.
    /// </summary>
    [Fact]
    public void Recipient_resolver_prefers_explicit_recipient_over_default_chat()
    {
        var resolver = new TelegramRecipientResolver(
            new TelegramOptions { BotToken = ValidBotToken, DefaultChatId = "-1001234567890" });

        var resolved = resolver.Resolve(CreateEnvelope("@explicit_channel"));

        Assert.Equal("@explicit_channel", resolved.Username);
    }

    /// <summary>
    /// Verifies that recipient resolver uses default chat when explicit recipient is missing.
    /// </summary>
    [Fact]
    public void Recipient_resolver_uses_default_chat_when_explicit_recipient_is_missing()
    {
        var resolver = new TelegramRecipientResolver(
            new TelegramOptions { BotToken = ValidBotToken, DefaultChatId = "-1001234567890" });

        var resolved = resolver.Resolve(CreateEnvelope());

        Assert.Equal(-1001234567890L, resolved.Identifier);
    }

    /// <summary>
    /// Verifies that recipient resolver rejects missing destination.
    /// </summary>
    [Fact]
    public void Recipient_resolver_rejects_missing_destination()
    {
        var resolver = new TelegramRecipientResolver(
            new TelegramOptions { BotToken = ValidBotToken });

        var exception = Assert.Throws<TelegramRecipientException>(
            () => resolver.Resolve(CreateEnvelope()));

        Assert.Equal("TELEGRAM_RECIPIENT_MISSING", exception.ErrorCode);
    }

    /// <summary>
    /// Verifies that sender sends text to explicit recipient and returns provider message id.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
    [Fact]
    public async Task Sender_sends_text_to_explicit_recipient_and_returns_provider_message_id()
    {
        string? requestBody = null;
        var handler = new StubHttpMessageHandler(async (request, _) =>
        {
            requestBody = await request.Content!.ReadAsStringAsync();
            return TelegramSuccessResponse();
        });

        using var httpClient = new HttpClient(handler);
        var client = CreateBotClient(httpClient);
        var sender = CreateSender(client, defaultChatId: "-1001234567890");

        var result = await sender.SendAsync(
            CreateEnvelope("@explicit_channel", "Notification body."));

        Assert.True(result.Succeeded);
        Assert.Equal("42", result.ProviderMessageId);
        Assert.Null(result.Error);

        using var payload = JsonDocument.Parse(requestBody!);
        Assert.Equal(
            "@explicit_channel",
            payload.RootElement.GetProperty("chat_id").GetString());
        Assert.Equal(
            "Notification body.",
            payload.RootElement.GetProperty("text").GetString());
    }

    /// <summary>
    /// Verifies that sender uses default chat id when envelope has no recipient.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
    [Fact]
    public async Task Sender_uses_default_chat_id_when_envelope_has_no_recipient()
    {
        string? requestBody = null;
        var handler = new StubHttpMessageHandler(async (request, _) =>
        {
            requestBody = await request.Content!.ReadAsStringAsync();
            return TelegramSuccessResponse();
        });

        using var httpClient = new HttpClient(handler);
        var sender = CreateSender(CreateBotClient(httpClient), "-1001234567890");

        var result = await sender.SendAsync(CreateEnvelope());

        Assert.True(result.Succeeded);
        using var payload = JsonDocument.Parse(requestBody!);
        Assert.Equal(
            -1001234567890L,
            payload.RootElement.GetProperty("chat_id").GetInt64());
    }

    /// <summary>
    /// Verifies that sender returns permanent failure without calling api when recipient is missing.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
    [Fact]
    public async Task Sender_returns_permanent_failure_without_calling_api_when_recipient_is_missing()
    {
        var requestCount = 0;
        var handler = new StubHttpMessageHandler((_, _) =>
        {
            Interlocked.Increment(ref requestCount);
            return Task.FromResult(TelegramSuccessResponse());
        });

        using var httpClient = new HttpClient(handler);
        var sender = CreateSender(CreateBotClient(httpClient), defaultChatId: null);

        var result = await sender.SendAsync(CreateEnvelope());

        Assert.False(result.Succeeded);
        Assert.Equal("TELEGRAM_RECIPIENT_MISSING", result.Error?.ErrorCode);
        Assert.Equal(NotificationErrorKind.Permanent, result.Error?.Kind);
        Assert.Equal(0, requestCount);
    }

    /// <summary>
    /// Verifies that sender maps rate limit and preserves retry after.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
    [Fact]
    public async Task Sender_maps_rate_limit_and_preserves_retry_after()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests)
            {
                Content = new StringContent(
                    """{"ok":false,"error_code":429,"description":"Too Many Requests: retry after 17","parameters":{"retry_after":17}}""",
                    Encoding.UTF8,
                    "application/json")
            }));

        using var httpClient = new HttpClient(handler);
        var sender = CreateSender(CreateBotClient(httpClient), defaultChatId: "-1001234567890");

        var result = await sender.SendAsync(CreateEnvelope());

        Assert.False(result.Succeeded);
        Assert.Equal("TELEGRAM_RATE_LIMITED", result.Error?.ErrorCode);
        Assert.Equal(NotificationErrorKind.Transient, result.Error?.Kind);
        Assert.Equal(TimeSpan.FromSeconds(17), result.Error?.RetryAfter);
    }

    /// <summary>
    /// Verifies that sender maps invalid chat to permanent failure.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
    [Fact]
    public async Task Sender_maps_invalid_chat_to_permanent_failure()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = new StringContent(
                    """{"ok":false,"error_code":400,"description":"Bad Request: chat not found"}""",
                    Encoding.UTF8,
                    "application/json")
            }));

        using var httpClient = new HttpClient(handler);
        var sender = CreateSender(CreateBotClient(httpClient), defaultChatId: "-1001234567890");

        var result = await sender.SendAsync(CreateEnvelope());

        Assert.False(result.Succeeded);
        Assert.Equal("TELEGRAM_BAD_REQUEST", result.Error?.ErrorCode);
        Assert.Equal(NotificationErrorKind.Permanent, result.Error?.Kind);
    }

    /// <summary>
    /// Verifies that sender maps transport timeout to transient failure.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
    [Fact]
    public async Task Sender_maps_transport_timeout_to_transient_failure()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromException<HttpResponseMessage>(new TimeoutException("Request timed out.")));

        using var httpClient = new HttpClient(handler);
        var sender = CreateSender(CreateBotClient(httpClient), defaultChatId: "-1001234567890");

        var result = await sender.SendAsync(CreateEnvelope());

        Assert.False(result.Succeeded);
        Assert.Equal("TELEGRAM_TIMEOUT", result.Error?.ErrorCode);
        Assert.Equal(NotificationErrorKind.Transient, result.Error?.Kind);
    }

    /// <summary>
    /// Verifies that sender maps telegram server errors to transient failure.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
    [Fact]
    public async Task Sender_maps_telegram_server_errors_to_transient_failure()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            {
                Content = new StringContent(
                    """{"ok":false,"error_code":503,"description":"Telegram is temporarily unavailable"}""",
                    Encoding.UTF8,
                    "application/json")
            }));

        using var httpClient = new HttpClient(handler);
        var sender = CreateSender(CreateBotClient(httpClient), defaultChatId: "-1001234567890");

        var result = await sender.SendAsync(CreateEnvelope());

        Assert.False(result.Succeeded);
        Assert.Equal("TELEGRAM_SERVER_ERROR", result.Error?.ErrorCode);
        Assert.Equal(NotificationErrorKind.Transient, result.Error?.Kind);
    }

    /// <summary>
    /// Verifies that sender propagates caller cancellation.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
    [Fact]
    public async Task Sender_propagates_caller_cancellation()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var handler = new StubHttpMessageHandler((_, token) =>
            Task.FromCanceled<HttpResponseMessage>(token));

        using var httpClient = new HttpClient(handler);
        var sender = CreateSender(CreateBotClient(httpClient), defaultChatId: "-1001234567890");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => sender.SendAsync(CreateEnvelope(), cancellation.Token));
    }

    /// <summary>
    /// Verifies that http client factory applies the configured request timeout.
    /// </summary>
    [Fact]
    public void Http_client_factory_applies_the_configured_request_timeout()
    {
        var timeout = TimeSpan.FromSeconds(7);
        var options = CreateOptions();
        options.RequestTimeout = timeout;

        using var httpClient = new TelegramHttpClientFactory().CreateHttpClient(options);

        Assert.Equal(timeout, httpClient.Timeout);
    }

    /// <summary>
    /// Verifies that http client does not follow redirects that could forward notification content.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
    [Fact]
    public async Task Http_client_does_not_follow_redirects_that_could_forward_notification_content()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var server = Task.Run(async () =>
            {
                using var connection = await listener.AcceptTcpClientAsync(timeout.Token);
                var stream = connection.GetStream();
                await ReadHttpHeadersAsync(stream, timeout.Token);
                await stream.WriteAsync(Encoding.ASCII.GetBytes(
                    $"HTTP/1.1 307 Temporary Redirect\r\nLocation: http://127.0.0.1:{port}/redirected\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"), timeout.Token);
            });
            using var client = CreateHttpClient();
            using var response = await client.GetAsync($"http://127.0.0.1:{port}/original", timeout.Token);
            Assert.Equal(HttpStatusCode.TemporaryRedirect, response.StatusCode);
            await server;
        }
        finally
        {
            listener.Stop();
        }
    }

    /// <summary>
    /// Verifies that http client factory uses direct connection without proxy.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
    [Fact]
    public async Task Http_client_factory_uses_direct_connection_without_proxy()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var serverTask = Task.Run(async () =>
            {
                using var connection = await listener.AcceptTcpClientAsync();
                var stream = connection.GetStream();
                var request = await ReadHttpHeadersAsync(stream);
                await WriteHttpResponseAsync(stream, "200 OK", "OK");
                return request;
            });

            using var httpClient = CreateHttpClient();
            var response = await httpClient.GetStringAsync($"http://127.0.0.1:{port}/health");
            var request = await serverTask.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Equal("OK", response);
            Assert.StartsWith("GET /health HTTP/1.1", request, StringComparison.Ordinal);
        }
        finally
        {
            listener.Stop();
        }
    }

    /// <summary>
    /// Verifies that http client factory supports authenticated http proxy.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
    [Fact]
    public async Task Http_client_factory_supports_authenticated_http_proxy()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var proxyTask = Task.Run(async () =>
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));

                for (var attempt = 0; attempt < 3; attempt++)
                {
                    using var connection = await listener.AcceptTcpClientAsync(timeout.Token);
                    var stream = connection.GetStream();
                    var request = await ReadHttpHeadersAsync(stream, timeout.Token);

                    if (request.Contains("Proxy-Authorization: Basic ", StringComparison.OrdinalIgnoreCase))
                    {
                        await stream.WriteAsync(
                            Encoding.ASCII.GetBytes(
                                "HTTP/1.1 200 Connection established\r\n"
                                + "Proxy-Agent: TelegramProviderTests\r\n\r\n"),
                            timeout.Token);
                        return request;
                    }

                    await stream.WriteAsync(
                        Encoding.ASCII.GetBytes(
                            "HTTP/1.1 407 Proxy Authentication Required\r\n"
                            + "Proxy-Authenticate: Basic realm=\"TelegramTests\"\r\n"
                            + "Content-Length: 0\r\n"
                            + "Connection: close\r\n\r\n"),
                        timeout.Token);
                }

                throw new InvalidOperationException("The HTTP proxy did not receive authenticated credentials.");
            });

            var options = CreateOptions();
            options.Proxy = new TelegramProxyOptions
            {
                Type = ProxyType.Http,
                Host = "127.0.0.1",
                Port = port,
                Username = "proxy-user",
                Password = "proxy-password"
            };

            using var httpClient = new TelegramHttpClientFactory().CreateHttpClient(options);
            var transportException = await Record.ExceptionAsync(
                () => httpClient.GetAsync("https://telegram-api.invalid/bot/test"));
            var proxyRequest = await proxyTask.WaitAsync(TimeSpan.FromSeconds(5));
            var expectedCredentials = Convert.ToBase64String(
                Encoding.UTF8.GetBytes("proxy-user:proxy-password"));

            Assert.NotNull(transportException);
            Assert.Contains(
                $"Proxy-Authorization: Basic {expectedCredentials}",
                proxyRequest,
                StringComparison.OrdinalIgnoreCase);
            Assert.Contains("CONNECT telegram-api.invalid:443 HTTP/1.1", proxyRequest, StringComparison.Ordinal);
        }
        finally
        {
            listener.Stop();
        }
    }

    /// <summary>
    /// Verifies that http client factory supports authenticated socks5 and remote dns.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
    [Fact]
    public async Task Http_client_factory_supports_authenticated_socks5_and_remote_dns()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var proxyTask = Task.Run(async () =>
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                using var connection = await listener.AcceptTcpClientAsync(timeout.Token);
                var stream = connection.GetStream();

                var greetingHeader = new byte[2];
                await stream.ReadExactlyAsync(greetingHeader, timeout.Token);
                Assert.Equal(5, greetingHeader[0]);

                var methods = new byte[greetingHeader[1]];
                await stream.ReadExactlyAsync(methods, timeout.Token);
                Assert.Contains((byte)2, methods);
                await stream.WriteAsync(new byte[] { 5, 2 }, timeout.Token);

                var authHeader = new byte[2];
                await stream.ReadExactlyAsync(authHeader, timeout.Token);
                Assert.Equal(1, authHeader[0]);

                var username = new byte[authHeader[1]];
                await stream.ReadExactlyAsync(username, timeout.Token);
                var passwordLength = new byte[1];
                await stream.ReadExactlyAsync(passwordLength, timeout.Token);
                var password = new byte[passwordLength[0]];
                await stream.ReadExactlyAsync(password, timeout.Token);

                Assert.Equal("proxy-user", Encoding.UTF8.GetString(username));
                Assert.Equal("proxy-password", Encoding.UTF8.GetString(password));
                await stream.WriteAsync(new byte[] { 1, 0 }, timeout.Token);

                var connectHeader = new byte[4];
                await stream.ReadExactlyAsync(connectHeader, timeout.Token);
                Assert.Equal(5, connectHeader[0]);
                Assert.Equal(1, connectHeader[1]);
                Assert.Equal(3, connectHeader[3]);

                var hostLength = new byte[1];
                await stream.ReadExactlyAsync(hostLength, timeout.Token);
                var hostBytes = new byte[hostLength[0]];
                await stream.ReadExactlyAsync(hostBytes, timeout.Token);
                var destinationPort = new byte[2];
                await stream.ReadExactlyAsync(destinationPort, timeout.Token);

                var destinationHost = Encoding.ASCII.GetString(hostBytes);
                var destinationPortValue = (destinationPort[0] << 8) | destinationPort[1];

                await stream.WriteAsync(
                    new byte[] { 5, 0, 0, 1, 127, 0, 0, 1, 0x1f, 0x90 },
                    timeout.Token);

                var request = await ReadHttpHeadersAsync(stream, timeout.Token);
                await WriteHttpResponseAsync(stream, "200 OK", "SOCKS");
                return (destinationHost, destinationPortValue, request);
            });

            var options = CreateOptions();
            options.Proxy = new TelegramProxyOptions
            {
                Type = ProxyType.Socks5,
                Host = "127.0.0.1",
                Port = port,
                Username = "proxy-user",
                Password = "proxy-password"
            };

            using var httpClient = new TelegramHttpClientFactory().CreateHttpClient(options);
            var response = await httpClient.GetStringAsync("http://telegram-api.invalid/test");
            var proxyResult = await proxyTask.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Equal("SOCKS", response);
            Assert.Equal("telegram-api.invalid", proxyResult.destinationHost);
            Assert.Equal(80, proxyResult.destinationPortValue);
            Assert.StartsWith("GET /test HTTP/1.1", proxyResult.request, StringComparison.Ordinal);
        }
        finally
        {
            listener.Stop();
        }
    }

    /// <summary>
    /// Builds a sender with a supplied fake bot client and optional default chat.
    /// </summary>
    /// <param name="client">Configured bot client used for delivery.</param>
    /// <param name="defaultChatId">Optional default Telegram destination for the test sender.</param>
    /// <returns>A sender configured with test dependencies.</returns>
    private static TelegramSender CreateSender(
        ITelegramBotClient client,
        string? defaultChatId)
    {
        var options = new TelegramOptions
        {
            BotToken = ValidBotToken,
            DefaultChatId = defaultChatId
        };

        return new TelegramSender(
            client,
            new TelegramRecipientResolver(options),
            new TelegramErrorMapper(),
            NullLogger<TelegramSender>.Instance);
    }

    /// <summary>
    /// Creates a bot client using the supplied test HTTP transport and disabled retry.
    /// </summary>
    /// <param name="httpClient">HTTP transport associated with the client.</param>
    /// <returns>The configured test bot client.</returns>
    private static ITelegramBotClient CreateBotClient(HttpClient httpClient)
    {
        var options = new TelegramBotClientOptions(ValidBotToken)
        {
            RetryCount = 0,
            RetryThreshold = 0
        };

        return new TelegramBotClient(options, httpClient);
    }

    /// <summary>
    /// Builds the dedicated HTTP client with the default test options.
    /// </summary>
    /// <returns>A disposable HTTP client.</returns>
    private static HttpClient CreateHttpClient()
    {
        return new TelegramHttpClientFactory().CreateHttpClient(CreateOptions());
    }

    /// <summary>
    /// Creates Telegram options using a synthetic token and five-second timeout.
    /// </summary>
    /// <returns>The test configuration.</returns>
    private static TelegramOptions CreateOptions()
    {
        return new TelegramOptions
        {
            BotToken = ValidBotToken,
            RequestTimeout = TimeSpan.FromSeconds(5)
        };
    }

    /// <summary>
    /// Creates a valid Telegram envelope with optional explicit recipient and test text.
    /// </summary>
    /// <param name="recipient">Optional explicit recipient; null permits provider default routing.</param>
    /// <param name="text">Plain-text content of the notification.</param>
    /// <returns>The notification envelope for provider tests.</returns>
    private static NotificationEnvelope CreateEnvelope(
        string? recipient = null,
        string text = "Provider test message.")
    {
        return NotificationEnvelope.Create(
            new NotificationMessage
            {
                Channel = Toptec.Notifications.Domain.Enums.NotificationChannel.Telegram,
                Content = new TextContent(text),
                IdempotencyKey = Guid.NewGuid().ToString("N"),
                Recipient = recipient
            },
            new SourceSystem("TelegramProviderTests"),
            DateTimeOffset.UtcNow);
    }

    /// <summary>
    /// Creates a synthetic HTTP 200 response with a Telegram success payload.
    /// </summary>
    /// <returns>An HTTP response owned by the test consumer.</returns>
    private static HttpResponseMessage TelegramSuccessResponse()
    {
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                """{"ok":true,"result":{"message_id":42,"date":1700000000,"chat":{"id":-1001234567890,"type":"channel"},"text":"Provider test message."}}""",
                Encoding.UTF8,
                "application/json")
        };
    }

    /// <summary>
    /// Reads HTTP headers from a loopback connection until the terminating empty line.
    /// </summary>
    /// <remarks>
    /// Enforces a 16384-character test safety limit.
    /// </remarks>
    /// <param name="stream">Open stream used for protocol I/O.</param>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>A task yielding the complete header text.</returns>
    /// <exception cref="EndOfStreamException">The peer closes before the headers complete.</exception>
    /// <exception cref="InvalidDataException">The test header limit is exceeded.</exception>
    private static async Task<string> ReadHttpHeadersAsync(
        Stream stream,
        CancellationToken cancellationToken = default)
    {
        var builder = new StringBuilder();
        var buffer = new byte[1];

        while (!builder.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
        {
            var read = await stream.ReadAsync(buffer.AsMemory(), cancellationToken);

            if (read == 0)
            {
                throw new EndOfStreamException("The HTTP peer closed the connection before sending headers.");
            }

            builder.Append((char)buffer[0]);

            if (builder.Length > 16_384)
            {
                throw new InvalidDataException("The HTTP request headers exceeded the test limit.");
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// Writes a minimal HTTP/1.1 response with a UTF-8 body and connection-close header.
    /// </summary>
    /// <param name="stream">Open stream used for protocol I/O.</param>
    /// <param name="status">HTTP status line suffix, such as 200 OK.</param>
    /// <param name="body">Text body of the synthetic HTTP response.</param>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>A task that completes when the operation finishes.</returns>
    private static async Task WriteHttpResponseAsync(
        Stream stream,
        string status,
        string body,
        CancellationToken cancellationToken = default)
    {
        var bodyBytes = Encoding.UTF8.GetBytes(body);
        var header = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {status}\r\n"
            + $"Content-Length: {bodyBytes.Length}\r\n"
            + "Content-Type: text/plain\r\n"
            + "Connection: close\r\n\r\n");

        await stream.WriteAsync(header.AsMemory(), cancellationToken);
        await stream.WriteAsync(bodyBytes.AsMemory(), cancellationToken);
    }

    /// <summary>
    /// Routes outgoing HTTP requests to a test-supplied delegate without real API access.
    /// </summary>
    /// <param name="send">Delegate returning a synthetic HTTP response.</param>
    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        : HttpMessageHandler
    {
        /// <summary>
        /// Invokes the configured test response delegate.
        /// </summary>
        /// <param name="request">Outgoing HTTP request intercepted by the test handler.</param>
        /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
        /// <returns>A task yielding the synthetic HTTP response.</returns>
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            return send(request, cancellationToken);
        }
    }
}
