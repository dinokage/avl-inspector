using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using AvlInspector.Protocol;

namespace AvlInspector.Cli;

internal sealed record ServerOptions(bool Json = false, bool Hex = false, TimeSpan? IdleTimeout = null);

/// <summary>Prints what a server received.</summary>
internal sealed class PacketReporter(Log log, TextWriter stdout, ServerOptions options)
{
    private readonly object _gate = new();

    public void Report(DecodedPacket packet, string source, string? imei)
    {
        lock (_gate)
        {
            if (options.Json)
            {
                stdout.WriteLine(Output.ToJson(packet, source, imei));
                stdout.Flush();
            }

            var who = imei ?? packet.Imei ?? source;
            var codec = packet.CodecId is { } id ? $"codec 0x{id:X2}" : "unknown codec";
            if (packet.Error is not null)
            {
                log.Error($"{who}: could not decode packet ({codec}): {packet.Error}");
            }
            else
            {
                var crc = packet.CrcValid switch { true => ", CRC ok", false => ", CRC MISMATCH", null => "" };
                var what = packet.Command is not null ? "command message" : $"{packet.Records.Count} record(s)";
                log.Info($"{who}: {what}, {codec}{crc}");
                if (!options.Json)
                {
                    foreach (var line in Output.Summary(packet))
                        stdout.WriteLine(line);
                    stdout.Flush();
                }
            }

            foreach (var warning in packet.Warnings)
                log.Warn($"{who}: {warning}");

            if (options.Hex)
                log.Info($"{who}: raw {Convert.ToHexString(packet.Bytes)}");
        }
    }
}

/// <summary>
/// TCP server implementing the device session:
/// IMEI handshake (2-byte length + ASCII IMEI, answered with 0x01/0x00), then AVL packets,
/// each acknowledged with the accepted record count as a 4-byte integer. A single 0xFF byte is a keep-alive.
/// </summary>
internal sealed class TcpServer(IPEndPoint endpoint, Log log, PacketReporter reporter, ServerOptions options)
{
    private readonly TaskCompletionSource<IPEndPoint> _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes with the bound endpoint once the server is listening (useful with port 0).</summary>
    public Task<IPEndPoint> Started => _started.Task;

    public async Task RunAsync(CancellationToken ct)
    {
        var listener = new TcpListener(endpoint);
        listener.Start();
        var local = (IPEndPoint)listener.LocalEndpoint;
        log.Info($"Listening on tcp://{local} (Ctrl+C to stop)");
        _started.TrySetResult(local);

        var sessions = new List<Task>();
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var client = await listener.AcceptTcpClientAsync(ct);
                sessions.Add(HandleClientAsync(client, ct));
                sessions.RemoveAll(t => t.IsCompleted);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        finally
        {
            listener.Stop();
            await Task.WhenAll(sessions);
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
    {
        using var _ = client;
        var remote = client.Client.RemoteEndPoint?.ToString() ?? "?";
        string? imei = null;
        log.Info($"{remote}: connected");

        try
        {
            await using var stream = client.GetStream();

            var lengthBytes = new byte[2];
            await ReadExactlyAsync(stream, lengthBytes, ct);
            var imeiLength = BinaryPrimitives.ReadUInt16BigEndian(lengthBytes);
            if (imeiLength is 0 or > 64)
            {
                log.Warn($"{remote}: invalid IMEI length {imeiLength}, rejecting");
                await stream.WriteAsync(AvlResponses.ImeiReply(false), ct);
                return;
            }

            var imeiBytes = new byte[imeiLength];
            await ReadExactlyAsync(stream, imeiBytes, ct);
            imei = Encoding.ASCII.GetString(imeiBytes);
            var accept = imeiBytes.All(b => b is >= (byte)'0' and <= (byte)'9');
            await stream.WriteAsync(AvlResponses.ImeiReply(accept), ct);
            if (!accept)
            {
                log.Warn($"{remote}: rejected non-numeric IMEI '{imei}'");
                return;
            }

            log.Info($"{remote}: IMEI {imei} accepted");

            var first = new byte[1];
            while (true)
            {
                if (!await TryReadByteAsync(stream, first, ct))
                    break;

                if (first[0] == 0xFF)
                {
                    log.Info($"{imei}: keep-alive");
                    continue;
                }

                var header = new byte[8];
                header[0] = first[0];
                await ReadExactlyAsync(stream, header.AsMemory(1), ct);
                var dataLength = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(4));
                if (dataLength > AvlDecoder.MaxDataFieldLength)
                {
                    log.Error($"{imei}: data field length {dataLength} is too large, closing connection");
                    return;
                }

                var packet = new byte[8 + dataLength + 4];
                header.CopyTo(packet, 0);
                await ReadExactlyAsync(stream, packet.AsMemory(8), ct);

                var decoded = AvlDecoder.DecodeTcp(packet);
                reporter.Report(decoded, remote, imei);

                // Replies to server commands (Codec 12/13/14) are not acknowledged.
                if (decoded.Command is not null)
                    continue;

                var accepted = decoded.Success && decoded.CrcValid == true ? decoded.Records.Count : 0;
                await stream.WriteAsync(AvlResponses.TcpAck(accepted), ct);
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            log.Warn($"{imei ?? remote}: idle timeout, closing connection");
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is EndOfStreamException or IOException or SocketException)
        {
            log.Warn($"{imei ?? remote}: connection lost ({ex.Message})");
        }

        log.Info($"{imei ?? remote}: disconnected");
    }

    private CancellationTokenSource IdleToken(CancellationToken ct)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (options.IdleTimeout is { } idle)
            cts.CancelAfter(idle);
        return cts;
    }

    private async Task ReadExactlyAsync(NetworkStream stream, Memory<byte> buffer, CancellationToken ct)
    {
        using var cts = IdleToken(ct);
        await stream.ReadExactlyAsync(buffer, cts.Token);
    }

    private async Task<bool> TryReadByteAsync(NetworkStream stream, byte[] buffer, CancellationToken ct)
    {
        using var cts = IdleToken(ct);
        return await stream.ReadAsync(buffer.AsMemory(0, 1), cts.Token) == 1;
    }
}

/// <summary>UDP server: every datagram is one packet, acknowledged with the 7-byte UDP ACK.</summary>
internal sealed class UdpServer(IPEndPoint endpoint, Log log, PacketReporter reporter)
{
    private readonly TaskCompletionSource<IPEndPoint> _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<IPEndPoint> Started => _started.Task;

    public async Task RunAsync(CancellationToken ct)
    {
        using var udp = new UdpClient(endpoint);
        var local = (IPEndPoint)udp.Client.LocalEndPoint!;
        log.Info($"Listening on udp://{local} (Ctrl+C to stop)");
        _started.TrySetResult(local);

        while (!ct.IsCancellationRequested)
        {
            UdpReceiveResult received;
            try
            {
                received = await udp.ReceiveAsync(ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (SocketException ex)
            {
                // e.g. ICMP port unreachable from a previous reply; keep serving.
                log.Warn($"receive failed: {ex.Message}");
                continue;
            }

            var decoded = AvlDecoder.DecodeUdp(received.Buffer);
            reporter.Report(decoded, received.RemoteEndPoint.ToString(), null);

            if (decoded.UdpPacketId is not { } packetId || decoded.UdpAvlPacketId is not { } avlPacketId)
                continue;

            var accepted = decoded.Success ? decoded.Records.Count : 0;
            await udp.SendAsync(AvlResponses.UdpAck(packetId, avlPacketId, accepted), received.RemoteEndPoint, ct);
        }
    }
}
