# AVL Inspector

[![CI](https://github.com/dinokage/avl-inspector/actions/workflows/ci.yml/badge.svg)](https://github.com/dinokage/avl-inspector/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

Decode, inspect and receive **Teltonika AVL data** (the binary protocol spoken by Teltonika FM/FMB/FMC/GH
GPS trackers) on macOS, Linux and Windows.

- **AVL Inspector** — a desktop app: paste a packet, see every byte annotated in a tree, click a field to
  highlight its bytes, browse records in a table, and see the track on an OpenStreetMap map.
- **`avl`** — a command-line tool to decode packets (tree or JSON) and to run a TCP/UDP test server
  that performs the device handshake and acknowledgements.
- **`AvlInspector.Protocol`** — a dependency-free .NET library that does the decoding.

> **Not affiliated with Teltonika.** This is an independent implementation written from the publicly
> documented protocol. "Teltonika" is a trademark of UAB Teltonika and is used here only to describe
> compatibility.

## Supported protocol features

| | |
|---|---|
| Transports | TCP (preamble, length, CRC-16) and UDP (packet ID, AVL packet ID, IMEI) |
| AVL codecs | Codec 8, Codec 8 Extended (incl. variable-length I/O), Codec 16 (generation type), Codec 7 / GH |
| Command codecs | Codec 12, 13, 14 (commands and responses) |
| Server session | IMEI handshake, record-count ACK, keep-alive byte, UDP ACK |
| Diagnostics | CRC check, count/length mismatches, truncated packets (partial tree is kept), trailing bytes |

See [docs/protocol.md](docs/protocol.md) for a byte-level summary.

## Install

**Prebuilt:** download the latest [release](https://github.com/dinokage/avl-inspector/releases):

- `AVL-Inspector-<version>-osx-arm64.zip` / `osx-x64.zip` — the desktop app for macOS (self-contained).
- `avl-<version>-<platform>` — the CLI as a single executable for macOS, Linux and Windows.

The macOS app is ad-hoc signed but not notarized. The first time, right-click → **Open**, or run
`xattr -dr com.apple.quarantine "AVL Inspector.app"`.

**From source** — needs the [.NET SDK](https://dotnet.microsoft.com/download) 10 or newer
(`brew install dotnet` on macOS):

```bash
git clone https://github.com/dinokage/avl-inspector.git
cd avl-inspector
dotnet run --project src/AvlInspector.App          # desktop app
dotnet run --project src/AvlInspector.Cli -- --help # CLI
```

## Desktop app

Paste a packet in hex (spaces, dashes, `0x` prefixes and line breaks are fine) and press **Decode**
(⌘↩ / Ctrl+Enter). TCP vs UDP is auto-detected. **Samples** loads example packets for each codec.

- **Fields** — the annotated tree: name, decoded value, byte range, raw hex. Problems are highlighted
  and explained in tooltips. Selecting a field highlights its bytes above.
- **Records table** — one row per AVL record with every I/O element as a column.
- **Map** — the records' positions as a track; selecting a record highlights it.

You can also pass a packet on the command line to open it decoded, e.g.
`open "AVL Inspector.app" --args 000000000000000F0C01...` or `dotnet run --project src/AvlInspector.App -- <hex>`.

Build a double-clickable app bundle with `tools/make-app-bundle.sh` (output in `dist/`).

## Command line

```console
$ avl decode 000000000000000F0C010500000007676574696E666F0100004312
TCP packet                                                 @0+27
├─ Preamble           0x00000000                           @0+4      00000000
├─ Data field length  15 bytes                             @4+4      0000000F
├─ Data field         Command: getinfo                     @8+15
│  ├─ Codec ID        0x0C (Codec 12)                      @8+1      0C
│  ├─ Quantity        1                                    @9+1      01
│  ├─ Type            0x05 (command)                       @10+1     05
│  ├─ Payload size    7 bytes                              @11+4     00000007
│  ├─ Command         "getinfo"                            @15+7     676574696E666F
│  └─ Quantity (end)  1                                    @22+1     01
└─ CRC-16             0x4312                               @23+4     00004312  (Valid)
```

```bash
avl decode --json <hex>            # machine-readable output
pbpaste | avl decode               # read from stdin
avl listen tcp --port 8160         # test server; prints each record
avl listen udp --port 8160 --json  # JSON lines on stdout, logs on stderr
```

Point a device (or `python3 tools/fake_device.py tcp`) at your machine's IP and port. The server
accepts any numeric IMEI, acknowledges valid packets, and replies `0` accepted records to packets with
a bad CRC so the device resends them. It is a **development tool**, not a production ingestion server.

## Library

```csharp
using AvlInspector.Protocol;

var packet = AvlDecoder.Decode(HexInput.Parse(hex), Transport.Tcp);
if (!packet.Success) Console.WriteLine(packet.Error);

foreach (var record in packet.Records)
    Console.WriteLine($"{record.Timestamp:u} {record.Gps.Latitude},{record.Gps.Longitude} io={record.IoValues.Count}");

byte[] ack = AvlResponses.TcpAck(packet.Records.Count);
```

`packet.Root` is the annotated `FieldNode` tree (name, offset, length, display value, status) that the
app and CLI render.

## Development

```bash
dotnet build
dotnet test
```

Layout: `src/AvlInspector.Protocol` (decoder), `src/AvlInspector.Cli` (`avl`), `src/AvlInspector.App`
(Avalonia + Mapsui GUI), `tests/` (xUnit: protocol vectors, malformed input, loopback TCP/UDP sessions).

Contributions are welcome — see [CONTRIBUTING.md](CONTRIBUTING.md).

## License

[MIT](LICENSE). Map tiles © [OpenStreetMap](https://www.openstreetmap.org/copyright) contributors.
