using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace OpenDock.Host.Discovery;

public sealed class DiscoveryResponder(IConfiguration configuration, ILogger<DiscoveryResponder> logger) : BackgroundService
{
    private const string Query = "OPENDOCK_DISCOVER_V1";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var discoveryPort = configuration.GetValue("Discovery:Port", 5124);
        var serverPort = configuration.GetValue("Server:Port", 5123);
        var configuredName = configuration["Server:Name"];
        var serverName = string.IsNullOrWhiteSpace(configuredName) ? Environment.MachineName : configuredName.Trim();

        try
        {
            using var udp = new UdpClient(new IPEndPoint(IPAddress.Any, discoveryPort)) { EnableBroadcast = true };
            logger.LogInformation("Discovery responder listening on UDP {Port}", discoveryPort);

            while (!stoppingToken.IsCancellationRequested)
            {
                UdpReceiveResult result;
                try
                {
                    result = await udp.ReceiveAsync(stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                var text = Encoding.UTF8.GetString(result.Buffer).Trim();
                if (text != Query)
                {
                    continue;
                }

                var reply = JsonSerializer.SerializeToUtf8Bytes(new
                {
                    type = "opendock_host",
                    name = serverName,
                    port = serverPort,
                    protocol = 1
                });

                try
                {
                    await udp.SendAsync(reply, reply.Length, result.RemoteEndPoint);
                }
                catch (Exception ex)
                {
                    logger.LogDebug(ex, "Failed to reply to discovery query from {Endpoint}", result.RemoteEndPoint);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Discovery responder failed on UDP {Port}", discoveryPort);
        }
    }
}
