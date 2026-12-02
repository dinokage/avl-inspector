# Changelog

All notable changes are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses
[Semantic Versioning](https://semver.org/).

## [Unreleased]

## [0.1.0]

### Added

- `AvlInspector.Protocol`: decoder for Codec 7, 8, 8 Extended, 12, 13, 14 and 16 over TCP and UDP,
  producing typed records and an annotated byte-level field tree; CRC-16 validation; ACK builders.
- `avl` CLI: `decode` (tree or JSON) and `listen tcp|udp` test servers.
- AVL Inspector desktop app (Avalonia): field tree with byte highlighting, records table, OpenStreetMap track.
- macOS app bundle script and GitHub Actions CI/release workflows.
