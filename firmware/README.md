# Arduino firmware

An Arduino Uno with one light sensor that answers the same serial protocol as the simulator ([docs/PROTOCOL.md](../docs/PROTOCOL.md)).

**It has never run on a real board.** The protocol code is tested on a PC. The wiring, pins and serial code are not tested on hardware.

It is also not a plate reader. There is one sensor and nothing moves, so `READ,A1` and `READ,H12` measure the same spot. The wavelength is checked and stored, but it does not change the light: the LED you fit decides that.

## Files

- `plate_reader/protocol.h` and `protocol.cpp`: frames, CRC, commands, errors and the absorbance sum. No Arduino code and no heap.
- `plate_reader/plate_reader.ino`: pins, ADC and serial port only.
- `test/`: tests that run on a PC.

## Wiring

| Uno pin | Connect to |
|---|---|
| 6 | 330 ohm resistor, then the LED's long leg. LED's short leg to GND |
| 5V | photodiode cathode (for example a BPW34) |
| A0 | photodiode anode, a 100k resistor to GND, and a 100 nF capacitor to GND |
| 2 | push button to GND (takes a new blank) |

More light gives a higher voltage on A0. Point the LED at the sensor, leave a gap for the sample, and keep room light out. Change the 100k resistor until the empty gap gives an `analogRead` of about 600 to 900. 100k is a starting value, not a measured one.

An LDR between 5V and A0, with about 10k to GND, also works for a demo. Its response to light is not linear, so its absorbance numbers will be wrong.

## How it measures

Absorbance is `A = log10(I0 / I)`. `I0` is the blank, the light with nothing in the way, and `I` is the light through the sample. Each reading is the sum of 64 ADC samples. The result is clamped to 0.000 to 4.000.

The protocol has no blank command, so the blank is taken at power-up and when the button is pressed. Opening the serial port normally resets an Uno, so **keep the gap empty while connecting**. The board also needs about 2 seconds after that reset before it can answer.

`READ` returns `HARDWARE` if the blank is too dark, the ADC is at its top end, or the light reads exactly zero. Zero could be a very dark sample or a loose wire, and an error is safer than a made-up 4.000. The error stays until `RESET`.

A 10-bit ADC sees about 1000 light levels, so readings above roughly 2 will be rough, whatever the 3 decimals suggest.

The temperature in `STATUS?` comes from the sensor inside the Uno's chip. It is uncalibrated, can be about 10 C off, and is not the sample temperature. `BUSY` is never reported, because the board finishes one command before it reads the next.

## Test and build

```
make -C firmware/test
arduino-cli compile --fqbn arduino:avr:uno firmware/plate_reader
```

| What | Status |
|---|---|
| CRC, all commands, all errors, all 96 well names, long lines and random bytes | tested on a PC with address and undefined-behaviour sanitizers |
| Sketch compiles for the Uno | checked by the GitHub Actions workflow |
| Wiring, light readings, temperature, button, real serial timing | not tested |
