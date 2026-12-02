# Contributing

Thanks for helping! Bug reports with a real packet are the most valuable contribution.

## Reporting a decoding problem

Open an issue with:

- the packet in hex and whether it came over TCP or UDP,
- the device model and firmware version,
- what you expected vs. what AVL Inspector showed.

Packets contain the device IMEI and its location. Replace the IMEI digits and, if needed, the
coordinates before posting (the CRC will no longer match; that is fine, mention it).

## Development

Requirements: .NET SDK 10 or newer.

```bash
dotnet build
dotnet test
dotnet run --project src/AvlInspector.App
```

- Keep `AvlInspector.Protocol` free of dependencies and of UI concerns.
- New codec support or decoding fixes need a test in `tests/AvlInspector.Tests` with a packet vector.
- Warnings are treated as errors; run `dotnet build` before pushing.
- Follow `.editorconfig` (file-scoped namespaces, 4 spaces).

## Clean-room rule

This project is an independent implementation of a publicly documented protocol. **Do not copy code
from Teltonika's own tools or SDKs** (or other projects whose license is incompatible with MIT).
Work from the protocol documentation and from captured packets.

## Pull requests

- One topic per pull request, with a short description of the why.
- CI must pass (build + tests on macOS, Linux and Windows).
- By contributing you agree that your contribution is licensed under the MIT License.
