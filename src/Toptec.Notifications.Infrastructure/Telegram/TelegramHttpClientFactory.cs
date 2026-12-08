using System.Net;
using System.Net.Sockets;

namespace Toptec.Notifications.Infrastructure.Telegram;

/// <summary>
/// Creates a dedicated HTTP transport for Telegram without changing host-wide clients.
/// </summary>
public sealed class TelegramHttpClientFactory
{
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

internal static class Socks5Connector
{
    private const byte SocksVersion = 5;
    private const byte NoAuthentication = 0;
    private const byte UsernamePasswordAuthentication = 2;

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

    private static async Task<int> ReadDomainLengthAsync(
        Stream stream,
        CancellationToken cancellationToken)
    {
        var length = new byte[1];
        await stream.ReadExactlyAsync(length.AsMemory(), cancellationToken);
        return length[0];
    }
}
