# Protocol notes

A compact summary of the wire format as implemented here. All integers are **big-endian**.
The authoritative reference is Teltonika's public documentation:
[Codec](https://wiki.teltonika-gps.com/view/Codec) and
[Teltonika Data Sending Protocols](https://wiki.teltonika-gps.com/view/Teltonika_Data_Sending_Protocols).

## TCP session

1. Device sends its IMEI: `length (2)` + ASCII digits, e.g. `000F 333536...`.
2. Server replies `01` to accept (`00` rejects).
3. Device sends AVL packets:

   | Field | Size |
   |---|---|
   | Preamble `00000000` | 4 |
   | Data field length | 4 |
   | Data field (codec ID … record count) | n |
   | CRC-16/ARC of the data field (poly `0xA001`, init 0), zero-padded | 4 |

4. Server replies with the number of records accepted as a **4-byte** integer. If it does not match what
   was sent, the device sends the data again.

A single `FF` byte from the device is a keep-alive.

## UDP datagram

| Field | Size |
|---|---|
| Length of the rest of the datagram | 2 |
| Packet ID | 2 |
| Not-usable byte (`01`) | 1 |
| AVL packet ID | 1 |
| IMEI length + IMEI | 2 + n |
| Data field (codec ID … record count) | n |

Server reply: `0005` + packet ID (2) + `01` + AVL packet ID (1) + number of accepted records (1).

## Data field

`codec ID (1)`, `number of records (1)`, the records, then the number of records again.

### Codec 8 / 8 Extended / 16 record

| Field | Codec 8 | 8 Extended (`0x8E`) | 16 (`0x10`) |
|---|---|---|---|
| Timestamp (ms since 1970-01-01 UTC) | 8 | 8 | 8 |
| Priority (0 low, 1 high, 2 panic) | 1 | 1 | 1 |
| Longitude, latitude (signed, × 10⁷) | 4 + 4 | 4 + 4 | 4 + 4 |
| Altitude (m), angle (°), satellites, speed (km/h) | 2, 2, 1, 2 | same | same |
| Event I/O ID | 1 | 2 | 2 |
| Generation type | – | – | 1 |
| Total I/O count | 1 | 2 | 1 |
| For each value size 1, 2, 4, 8: count, then (ID, value) pairs | count 1, ID 1 | count 2, ID 2 | count 1, ID 2 |
| Variable-length I/O: count, then (ID, length, value) | – | 2, then 2 + 2 + n | – |

A position of 0,0 means the device had no fix.

### Codec 7 (GH) record

- 4 bytes: top 2 bits priority, lower 30 bits = seconds since **2007-01-01 00:00 UTC**.
- Global mask (1): bit 0 GPS element, bit 1 I/O int8, bit 2 I/O int16, bit 3 I/O int32.
- GPS element: mask (1), then present fields in order — latitude + longitude (two float32),
  altitude (2), angle (1, × 360/256), speed (1), satellites (1), LAC + cell ID (2 + 2),
  signal quality (1), operator code (4).
- Each I/O group: count (1), then (ID (1), value (1/2/4)).

### Codec 12 / 13 / 14 (GPRS commands)

`quantity (1)`, `type (1: 05 command, 06 response, 11 not acknowledged)`, `size (4)`,
then for Codec 13 a 4-byte timestamp, for Codec 14 an 8-byte IMEI, then the command text and
`quantity (1)` again.
