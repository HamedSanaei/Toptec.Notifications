using System.Net;
using System.Net.Sockets;

namespace Toptec.Notifications.Infrastructure.Telegram;

/// <summary>
/// Creates a dedicated Telegram HTTP client supporting direct, HTTP proxy and SOCKS5 connections.
/// </summary>
/// <remarks>
/// Disables automatic redirects and host-wide proxy inheritance for direct connections. Uses normal TLS validation, configured connection/request timeouts and pooled connections with a five-minute lifetime.
/// </remarks>
public sealed class TelegramHttpClientFactory
{
    /// <summary>
    /// Validates settings and builds an HTTP client with the selected proxy transport.
    /// </summary>
    /// <remarks>
    /// The caller owns the client. SOCKS5 resolves domain destinations remotely; credentials are copied for the connection callback. No connection is opened at creation.
    /// </remarks>
    /// <param name="options">Configuration options for this component.</param>
    /// <returns>An HttpClient owning its SocketsHttpHandler.</returns>
    /// <exception cref="ArgumentException">Configuration is invalid.</exception>
    /// <example>
    /// <code>
    /// using var client = new TelegramHttpClientFactory().CreateHttpClient(options);
    /// </code>
    /// </example>
    public HttpClient CreateHttpClient(TelegramOptions options)
    {
        TelegramOptionsValidator.Validate(options);

        var requestTimeout = options.RequestTimeout;
        var proxyOptions = new TelegramProxyOptions
        {
            Type = options.Proxy.Type,
            Host = options.Proxy.Host,
            Port = options.Proxy.Port,
            Username = options.Proxy.Username,
            Password = options.Proxy.Password
        };

        var handler = new SocketsHttpHandler
        {
            ConnectTimeout = requestTimeout,
            AllowAutoRedirect = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5)
        };

        switch (proxyOptions.Type)
        {
            case ProxyType.None:
                handler.UseProxy = false;
                break;

            case ProxyType.Http:
                handler.Proxy = CreateHttpProxy(proxyOptions);
                handler.UseProxy = true;
                break;

            case ProxyType.Socks5:
                handler.UseProxy = false;
                handler.ConnectCallback = (context, cancellationToken) =>
                    Socks5Connector.ConnectAsync(
                        context.DnsEndPoint,
                        proxyOptions,
                        cancellationToken);
                break;

            default:
                handler.Dispose();
                throw new ArgumentOutOfRangeException(
                    nameof(options),
                    "The Telegram proxy type is not supported.");
        }

        return new HttpClient(handler, disposeHandler: true)
        {
            Timeout = requestTimeout
        };
    }

    /// <summary>
    /// Builds an HTTP proxy URI with optional credentials kept separate from the URI.
    /// </summary>
    /// <param name="options">Validated HTTP proxy endpoint and optional credentials.</param>
    /// <returns>A WebProxy configured for the supplied endpoint.</returns>
    private static IWebProxy CreateHttpProxy(TelegramProxyOptions options)
    {
        var address = new UriBuilder(
            Uri.UriSchemeHttp,
            options.Host!,
            options.Port).Uri;

        return new WebProxy(address)
        {
            Credentials = options.Username is null
                ? null
                : new NetworkCredential(options.Username, options.Password)
        };
    }
}

/// <summary>
/// Implements SOCKS5 TCP negotiation for the dedicated Telegram HTTP handler.
/// </summary>
/// <remarks>
/// Supports no-authentication and username/password authentication, IPv4, IPv6 and remote DNS. SOCKS5 authentication itself is not encrypted; use a trusted proxy network.
/// </remarks>
internal static class Socks5Connector
{
    private const byte SocksVersion = 5;
    private const byte NoAuthentication = 0;
    private const byte UsernamePasswordAuthentication = 2;

    /// <summary>
    /// Connects to the proxy and establishes a tunnel to the requested destination.
    /// </summary>
    /// <remarks>
    /// Disposes the socket on negotiation failure; the returned network stream owns the connection lifetime.
    /// </remarks>
    /// <param name="destination">DNS endpoint to connect to through the SOCKS5 proxy.</param>
    /// <param name="proxy">Dedicated proxy endpoint, protocol and optional credentials.</param>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>A task-like value yielding the connected stream for the HTTP handler.</returns>
    /// <exception cref="IOException">The proxy negotiation fails.</exception>
    /// <exception cref="SocketException">The TCP connection fails.</exception>
    /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
    public static async ValueTask<Stream> ConnectAsync(
        DnsEndPoint destination,
        TelegramProxyOptions proxy,
        CancellationToken cancellationToken)
    {
        var tcpClient = new TcpClient();

        try
        {
            await tcpClient.ConnectAsync(
                proxy.Host!,
                proxy.Port,
                cancellationToken);

            var stream = tcpClient.GetStream();
            await NegotiateAuthenticationAsync(stream, proxy, cancellationToken);
            await ConnectToDestinationAsync(stream, destination, cancellationToken);

            return stream;
        }
        catch
        {
            tcpClient.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Negotiates SOCKS5 version and an offered authentication method, then authenticates if requested.
    /// </summary>
    /// <remarks>
    /// Credentials must fit the protocol's one-byte UTF-8 length fields. Do not log the authentication payload.
    /// </remarks>
    /// <param name="stream">Open stream used for protocol I/O.</param>
    /// <param name="proxy">Dedicated proxy endpoint, protocol and optional credentials.</param>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>A task that completes when the operation finishes.</returns>
    /// <exception cref="IOException">The proxy selects an unsupported method or rejects authentication.</exception>
    private static async Task NegotiateAuthenticationAsync(
        Stream stream,
        TelegramProxyOptions proxy,
        CancellationToken cancellationToken)
    {
        var hasCredentials = proxy.Username is not null;
        var greeting = hasCredentials
            ? new byte[] { SocksVersion, 2, NoAuthentication, UsernamePasswordAuthentication }
            : new byte[] { SocksVersion, 1, NoAuthentication };

        await stream.WriteAsync(greeting.AsMemory(), cancellationToken);

        var response = new byte[2];
        await stream.ReadExactlyAsync(response.AsMemory(), cancellationToken);

        if (response[0] != SocksVersion)
        {
            throw new IOException("The SOCKS5 proxy returned an invalid protocol version.");
        }

        if (response[1] == NoAuthentication)
        {
            return;
        }

        if (response[1] != UsernamePasswordAuthentication || !hasCredentials)
        {
            throw new IOException("The SOCKS5 proxy selected an unsupported authentication method.");
        }

        var username = System.Text.Encoding.UTF8.GetBytes(proxy.Username!);
        var password = System.Text.Encoding.UTF8.GetBytes(proxy.Password!);
        var authenticationRequest = new byte[3 + username.Length + password.Length];

        authenticationRequest[0] = 1;
        authenticationRequest[1] = (byte)username.Length;
        username.CopyTo(authenticationRequest, 2);
        authenticationRequest[2 + username.Length] = (byte)password.Length;
        password.CopyTo(authenticationRequest, 3 + username.Length);

        await stream.WriteAsync(authenticationRequest.AsMemory(), cancellationToken);
        await stream.ReadExactlyAsync(response.AsMemory(), cancellationToken);

        if (response[0] != 1 || response[1] != 0)
        {
            throw new IOException("The SOCKS5 proxy rejected the supplied credentials.");
        }
    }

    /// <summary>
    /// Sends a SOCKS5 CONNECT request and consumes the complete bound-address reply.
    /// </summary>
    /// <remarks>
    /// Supports IPv4, IPv6 and IDN-converted hostnames. Validates reply version, status and reserved byte.
    /// </remarks>
    /// <param name="stream">Open stream used for protocol I/O.</param>
    /// <param name="destination">DNS endpoint to connect to through the SOCKS5 proxy.</param>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>A task that completes when the operation finishes.</returns>
    /// <exception cref="IOException">The proxy returns an invalid response or refuses the destination.</exception>
    private static async Task ConnectToDestinationAsync(
        Stream stream,
        DnsEndPoint destination,
        CancellationToken cancellationToken)
    {
        var request = new List<byte> { SocksVersion, 1, 0 };

        if (IPAddress.TryParse(destination.Host, out var address))
        {
            if (address.AddressFamily == AddressFamily.InterNetwork)
            {
                request.Add(1);
            }
            else if (address.AddressFamily == AddressFamily.InterNetworkV6)
            {
                request.Add(4);
            }
            else
            {
                throw new IOException("The destination address family is not supported by SOCKS5.");
            }

            request.AddRange(address.GetAddressBytes());
        }
        else
        {
            var host = new System.Globalization.IdnMapping().GetAscii(destination.Host);
            var hostBytes = System.Text.Encoding.ASCII.GetBytes(host);

            if (hostBytes.Length is < 1 or > byte.MaxValue)
            {
                throw new IOException("The destination host name is not supported by SOCKS5.");
            }

            request.Add(3);
            request.Add((byte)hostBytes.Length);
            request.AddRange(hostBytes);
        }

        request.Add((byte)(destination.Port >> 8));
        request.Add((byte)(destination.Port & 0xff));

        await stream.WriteAsync(request.ToArray().AsMemory(), cancellationToken);

        var responseHeader = new byte[4];
        await stream.ReadExactlyAsync(responseHeader.AsMemory(), cancellationToken);

        if (responseHeader[0] != SocksVersion || responseHeader[1] != 0 || responseHeader[2] != 0)
        {
            throw new IOException("The SOCKS5 proxy could not connect to the Telegram API endpoint.");
        }

        var addressLength = responseHeader[3] switch
        {
            1 => 4,
            4 => 16,
            3 => await ReadDomainLengthAsync(stream, cancellationToken),
            _ => throw new IOException("The SOCKS5 proxy returned an invalid bound address type.")
        };

        var boundAddressAndPort = new byte[addressLength + 2];
        await stream.ReadExactlyAsync(boundAddressAndPort.AsMemory(), cancellationToken);
    }

    /// <summary>
    /// Reads the one-byte length of a SOCKS5 domain-address response.
    /// </summary>
    /// <param name="stream">Open stream used for protocol I/O.</param>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>A task yielding the unsigned domain length.</returns>
    private static async Task<int> ReadDomainLengthAsync(
        Stream stream,
        CancellationToken cancellationToken)
    {
        var length = new byte[1];
        await stream.ReadExactlyAsync(length.AsMemory(), cancellationToken);
        return length[0];
    }
}
