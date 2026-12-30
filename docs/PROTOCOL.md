# Plate reader protocol, version 1

The simulator, the Arduino firmware and the C# driver all follow this file.

## Transport
Serial (115200 baud, 8N1) or TCP (simulator default: 127.0.0.1:5025). One client at a time. The client sends one command and waits for its reply.

## Frame
`<payload>*<CRC>\r\n`

- ASCII only, at most 120 bytes including the line ending. Fields are separated by commas. The payload never contains `*`.
- CRC is CRC-16/CCITT-FALSE (poly 0x1021, init 0xFFFF, no reflection, no final XOR) over the payload bytes, written as 4 uppercase hex digits. The CRC of `123456789` is `29B1`.
- Every payload starts with a sequence number, 1 to 999. The reply repeats it. The client drops replies with any other number, except error 10, which always has sequence 0.

## Commands
| Command payload | Reply payload | Notes |
|---|---|---|
| `1,IDN?` | `1,OK,IDN,PR-96,1.0,SN0001` | model, firmware version, serial number |
| `2,STATUS?` | `2,OK,STATUS,IDLE,24.5` | IDLE, BUSY or ERROR, then temperature in C |
| `3,WAVELENGTH,450` | `3,OK,WAVELENGTH,450` | whole nm, 340 to 750 |
| `4,READ,A1` | `4,OK,READ,A1,0.532` | wells A1 to H12, absorbance with 3 decimals, 0.000 to 4.000 |
| `5,RESET` | `5,OK,RESET` | clears the wavelength and any error |

## Errors
`<seq>,ERR,<code>,<name>`

| Code | Name | When |
|---|---|---|
| 10 | BAD_CRC | checksum wrong or frame unreadable. Sequence is 0 |
| 11 | UNKNOWN_COMMAND | |
| 12 | BAD_PARAMETER | wrong value or wrong number of fields |
| 13 | NOT_READY | READ before WAVELENGTH |
| 20 | HARDWARE | sensor or lamp fault |

## Timeouts and retries
The client waits 2 seconds. On timeout, a bad reply CRC, or error 10 it sends the same frame again, up to 2 more times, then reports failure. All commands are safe to repeat. Errors 11, 12, 13 and 20 are not retried.

## Details
- A sequence number outside 1 to 999, a leading zero, or an unreadable frame gives error 10 with sequence 0.
- Well names must match exactly: `A01` and `a1` give error 12.
- When several errors apply, the order is parameter, then not ready, then hardware.
- A hardware error stays until `RESET`.
- The simulator keeps its wavelength when a client reconnects. An Arduino Uno restarts when the port opens, so it does not.
