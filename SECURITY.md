# Security policy

`avl listen` opens a network port and parses untrusted binary input. It is meant as a development
and testing tool; do not expose it to the internet as a production endpoint.

If you find a vulnerability (for example a packet that crashes the decoder, hangs the server or causes
excessive memory use), please report it privately via
[GitHub security advisories](https://github.com/dinokage/avl-inspector/security/advisories/new)
rather than a public issue. Include a packet that reproduces it if you can.

Fixes are released for the latest version only.
