using System.Net;
using System.Net.Sockets;
using AvlInspector.Cli;

namespace AvlInspector.Tests;

/// <summary>Drives the real listeners over loopback like a device would.</summary>
public class ServerTests
{
    private static (Log Log, PacketReporter Reporter, StringWriter Out) Quiet(ServerOptions options)
    {
        var stdout = new StringWriter();
        var log = new Log(new StringWriter());
        return (log, new PacketReporter(log, stdout, options), stdout);
    }

    [Fact]
    public async Task Tcp_session_handshake_split_packet_keepalive_and_bad_crc()
    {
        var ct = TestContext.Current.CancellationToken;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var options = new ServerOptions(IdleTimeout: TimeSpan.FromSeconds(10));
        var (log, reporter, stdout) = Quiet(options);
        var server = new TcpServer(new IPEndPoint(IPAddress.Loopback, 0), log, reporter, options);
        var run = server.RunAsync(cts.Token);
        var endpoint = await server.Started;

        using (var client = new TcpClient())
        {
            await client.ConnectAsync(endpoint, ct);
            var stream = client.GetStream();

            // IMEI handshake
            await stream.WriteAsync(Vectors.Bytes("000F333536333037303432343431303133"), ct);
            Assert.Equal([0x01], await ReadAsync(stream, 1, ct));

            // Packet split across two writes must be reassembled.
            var packet = Vectors.Bytes(Vectors.Codec8FourRecords);
            await stream.WriteAsync(packet.AsMemory(0, 50), ct);
            await stream.FlushAsync(ct);
            await Task.Delay(50, ct);
            await stream.WriteAsync(packet.AsMemory(50), ct);
            Assert.Equal([0, 0, 0, 4], await ReadAsync(stream, 4, ct));

            // Keep-alive byte is ignored, then a corrupted packet gets 0 accepted records.
            await stream.WriteAsync(new byte[] { 0xFF }, ct);
            var corrupted = Vectors.Bytes(Vectors.Codec8Single);
            corrupted[30] ^= 0x01;
            await stream.WriteAsync(corrupted, ct);
            Assert.Equal([0, 0, 0, 0], await ReadAsync(stream, 4, ct));
        }

        await cts.CancelAsync();
        await run;
        Assert.Contains("25.3032016", stdout.ToString());
    }

    [Fact]
    public async Task Tcp_rejects_non_numeric_imei()
    {
        var ct = TestContext.Current.CancellationToken;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var (log, reporter, _) = Quiet(new ServerOptions());
        var server = new TcpServer(new IPEndPoint(IPAddress.Loopback, 0), log, reporter, new ServerOptions());
        var run = server.RunAsync(cts.Token);

        using (var client = new TcpClient())
        {
            await client.ConnectAsync(await server.Started, ct);
            var stream = client.GetStream();
            await stream.WriteAsync(Vectors.Bytes("0003414243"), ct); // "ABC"
            Assert.Equal([0x00], await ReadAsync(stream, 1, ct));
        }

        await cts.CancelAsync();
        await run;
    }

    [Fact]
    public async Task Udp_datagram_is_acknowledged()
    {
        var ct = TestContext.Current.CancellationToken;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var (log, reporter, _) = Quiet(new ServerOptions());
        var server = new UdpServer(new IPEndPoint(IPAddress.Loopback, 0), log, reporter);
        var run = server.RunAsync(cts.Token);
        var endpoint = await server.Started;

        using var client = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        await client.SendAsync(Vectors.Udp(Vectors.Codec8FourRecords, packetId: 0x1234, avlPacketId: 0x07), endpoint, ct);
        var reply = await client.ReceiveAsync(ct).AsTask().WaitAsync(TimeSpan.FromSeconds(5), ct);

        Assert.Equal([0x00, 0x05, 0x12, 0x34, 0x01, 0x07, 0x04], reply.Buffer);

        await cts.CancelAsync();
        await run;
    }

    private static async Task<byte[]> ReadAsync(NetworkStream stream, int count, CancellationToken ct)
    {
        var buffer = new byte[count];
        await stream.ReadExactlyAsync(buffer, ct).AsTask().WaitAsync(TimeSpan.FromSeconds(5), ct);
        return buffer;
    }
}
