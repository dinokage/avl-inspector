#!/usr/bin/env python3
"""Pretend to be a tracker and send one AVL packet to `avl listen`.

    python3 tools/fake_device.py tcp [host] [port]
    python3 tools/fake_device.py udp [host] [port]

TCP: IMEI handshake, then a Codec 8 packet with 4 records (sent in two halves),
     expecting the server to acknowledge 4 records.
UDP: the same records in a datagram, expecting the 7-byte UDP acknowledgement.
"""
import socket
import sys
import time

IMEI = b"356307042441013"

# Data field: codec 0x08, 4 records, trailing count.
DATA = bytes.fromhex(
    "080400000113fc208dff000f14f650209cca80006f00d60400040004030101150316030001460000015d0000000113fc17610b"
    "000f14ffe0209cc580006e00c00500010004030101150316010001460000015e0000000113fc284945000f150f00209cd2000095"
    "01080400000004030101150016030001460000015d0000000113fc267c5b000f150a50209cccc000930068040000000403010115"
    "0016030001460000015b0004"
)


def crc16_arc(data: bytes) -> int:
    crc = 0
    for byte in data:
        crc ^= byte
        for _ in range(8):
            crc = (crc >> 1) ^ 0xA001 if crc & 1 else crc >> 1
    return crc


def read_exact(sock: socket.socket, n: int) -> bytes:
    buf = b""
    while len(buf) < n:
        chunk = sock.recv(n - len(buf))
        if not chunk:
            raise ConnectionError("server closed the connection")
        buf += chunk
    return buf


def tcp(host: str, port: int) -> None:
    packet = b"\0\0\0\0" + len(DATA).to_bytes(4, "big") + DATA + crc16_arc(DATA).to_bytes(4, "big")
    with socket.create_connection((host, port), timeout=5) as s:
        s.sendall(len(IMEI).to_bytes(2, "big") + IMEI)
        print("handshake ->", read_exact(s, 1).hex(), "(expect 01)")
        s.sendall(packet[:40])
        time.sleep(0.2)
        s.sendall(packet[40:])
        print("packet    ->", read_exact(s, 4).hex(), "(expect 00000004)")


def udp(host: str, port: int) -> None:
    body = bytes.fromhex("CAFE01DD") + len(IMEI).to_bytes(2, "big") + IMEI + DATA
    datagram = len(body).to_bytes(2, "big") + body
    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as s:
        s.settimeout(5)
        s.sendto(datagram, (host, port))
        reply, _ = s.recvfrom(64)
        print("datagram  ->", reply.hex(), "(expect 0005cafe01dd04)")


if __name__ == "__main__":
    mode = sys.argv[1] if len(sys.argv) > 1 else "tcp"
    host = sys.argv[2] if len(sys.argv) > 2 else "127.0.0.1"
    port = int(sys.argv[3]) if len(sys.argv) > 3 else 8160
    if mode not in ("tcp", "udp"):
        sys.exit(__doc__)
    (tcp if mode == "tcp" else udp)(host, port)
