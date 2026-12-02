using System.Globalization;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using AvlInspector.Cli;
using AvlInspector.Protocol;

return await Cli.RunAsync(args, Console.In, Console.Out, Console.Error);

namespace AvlInspector.Cli
{
    internal static class Cli
    {
        private const string Usage = """
            avl - decode and receive Teltonika AVL data

            Usage:
              avl decode [--tcp | --udp] [--json] <hex>...     Decode a packet (hex; '-' or no argument reads stdin)
              avl listen tcp|udp [options]                   Run a test server that receives and acknowledges data

            Listen options:
              --port <n>            Port to listen on (default 8160)
              --bind <address>      Address to bind (default 0.0.0.0 = all interfaces)
              --json                Print each packet as one JSON line on stdout
              --hex                 Also log the raw packet hex
              --idle-timeout <s>    TCP: close idle connections after s seconds (default 600, 0 = never)
              --log-file <path>     Append log lines to a file

              avl --version | --help
            """;

        public static async Task<int> RunAsync(string[] args, TextReader stdin, TextWriter stdout, TextWriter stderr)
        {
            if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
            {
                stdout.WriteLine(Usage);
                return args.Length == 0 ? 2 : 0;
            }

            if (args[0] is "--version" or "-v")
            {
                var version = typeof(Cli).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
                stdout.WriteLine($"avl {version?.Split('+')[0]}");
                return 0;
            }

            try
            {
                return args[0] switch
                {
                    "decode" => Decode(args[1..], stdin, stdout, stderr),
                    "listen" => await ListenAsync(args[1..], stdout, stderr),
                    _ => throw new UsageException($"Unknown command '{args[0]}'."),
                };
            }
            catch (UsageException ex)
            {
                stderr.WriteLine($"avl: {ex.Message}");
                stderr.WriteLine("Run 'avl --help' for usage.");
                return 2;
            }
        }

        private static int Decode(string[] args, TextReader stdin, TextWriter stdout, TextWriter stderr)
        {
            Transport? transport = null;
            var json = false;
            var hexParts = new List<string>();

            foreach (var arg in args)
            {
                switch (arg)
                {
                    case "--tcp": transport = Transport.Tcp; break;
                    case "--udp": transport = Transport.Udp; break;
                    case "--json": json = true; break;
                    case "-": hexParts.Add(stdin.ReadToEnd()); break;
                    default:
                        if (arg.StartsWith("--", StringComparison.Ordinal))
                            throw new UsageException($"Unknown option '{arg}'.");
                        hexParts.Add(arg);
                        break;
                }
            }

            if (hexParts.Count == 0)
                hexParts.Add(stdin.ReadToEnd());

            byte[] bytes;
            try
            {
                bytes = HexInput.Parse(string.Join("", hexParts));
            }
            catch (FormatException ex)
            {
                stderr.WriteLine($"avl: invalid hex: {ex.Message}");
                return 1;
            }

            if (bytes.Length == 0)
                throw new UsageException("No packet given.");

            var packet = AvlDecoder.Decode(bytes, transport ?? AvlDecoder.GuessTransport(bytes));

            if (json)
                stdout.WriteLine(Output.ToJson(packet));
            else
                Output.WriteTree(stdout, packet);

            foreach (var warning in packet.Warnings)
                stderr.WriteLine($"warning: {warning}");

            return packet.Success ? 0 : 1;
        }

        private static async Task<int> ListenAsync(string[] args, TextWriter stdout, TextWriter stderr)
        {
            if (args.Length == 0 || args[0] is not ("tcp" or "udp"))
                throw new UsageException("Expected 'listen tcp' or 'listen udp'.");

            var protocol = args[0];
            var port = 8160;
            var bind = IPAddress.Any;
            var json = false;
            var hex = false;
            var idle = TimeSpan.FromSeconds(600);
            string? logFile = null;

            for (var i = 1; i < args.Length; i++)
            {
                string Next() => i + 1 < args.Length ? args[++i] : throw new UsageException($"{args[i]} needs a value.");

                switch (args[i])
                {
                    case "--port":
                        if (!int.TryParse(Next(), NumberStyles.None, CultureInfo.InvariantCulture, out port) || port > 65535)
                            throw new UsageException("--port must be 0-65535.");
                        break;
                    case "--bind":
                        if (!IPAddress.TryParse(Next(), out bind!))
                            throw new UsageException("--bind must be an IP address.");
                        break;
                    case "--idle-timeout":
                        if (!int.TryParse(Next(), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
                            throw new UsageException("--idle-timeout must be a number of seconds.");
                        idle = seconds == 0 ? Timeout.InfiniteTimeSpan : TimeSpan.FromSeconds(seconds);
                        break;
                    case "--json": json = true; break;
                    case "--hex": hex = true; break;
                    case "--log-file": logFile = Next(); break;
                    default: throw new UsageException($"Unknown option '{args[i]}'.");
                }
            }

            var options = new ServerOptions(json, hex, idle == Timeout.InfiniteTimeSpan ? null : idle);
            var log = new Log(stderr, logFile);
            var reporter = new PacketReporter(log, stdout, options);
            var endpoint = new IPEndPoint(bind, port);

            // Stop gracefully on Ctrl+C (SIGINT) and on SIGTERM (launchd, systemd, docker stop).
            using var cts = new CancellationTokenSource();
            void Stop(PosixSignalContext context)
            {
                context.Cancel = true;
                cts.Cancel();
            }

            using var sigint = PosixSignalRegistration.Create(PosixSignal.SIGINT, Stop);
            using var sigterm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Stop);

            try
            {
                if (protocol == "tcp")
                    await new TcpServer(endpoint, log, reporter, options).RunAsync(cts.Token);
                else
                    await new UdpServer(endpoint, log, reporter).RunAsync(cts.Token);
            }
            catch (System.Net.Sockets.SocketException ex)
            {
                log.Error($"Cannot listen on {endpoint}: {ex.Message}");
                return 1;
            }

            log.Info("Stopped.");
            return 0;
        }
    }

    internal sealed class UsageException(string message) : Exception(message);
}
