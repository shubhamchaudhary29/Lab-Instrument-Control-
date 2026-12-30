# Project report: Lab Instrument Control

30 December 2026

## Goal

Labs use instruments from many makers. Someone has to write the software that talks to each one, copes with a bad connection, and passes the results to other systems. This project does that for one instrument, a 96-well plate reader, which measures how much light each sample absorbs.

## How it fits together

```
WPF app -> driver -> TCP or serial -> simulator or Arduino
   |
   +-> CSV, JSON, XML
           |
           +-> JSON uploaded to S3 -> Lambda -> clean CSV and summary
           |
           +-> JSON -> load_run.py -> Oracle database
```

Uploading the JSON file to S3 is a manual step. The app does not talk to AWS.

## Main decisions

**A checksum on every message.** Serial lines can corrupt data, and a wrong digit in a reading looks like a real result. Each message ends with a CRC-16, and a message that fails the check is never used.

**Sequence numbers.** If a reply arrives late, the driver could mistake it for the answer to the next command. Every command has a number, the reply repeats it, and replies with another number are dropped.

**Retries only where they help.** A lost or damaged message is sent again, up to three attempts. A wrong well name is not, because it would fail again. Every command is safe to repeat.

**One background reader.** One loop reads bytes and queues complete lines. Cancelling a command never loses half a message, and serial and TCP share the same code.

**`decimal` for readings.** 0.532 stays exactly 0.532 in every file.

**Cancelled runs are not exported.** A part-filled plate could be mistaken for a complete one.

**Bad uploads are rejected with a reason.** The Lambda function writes an error file and does not retry, because a bad file will still be bad. AWS errors are retried.

**The database checks the data too.** The Oracle tables have their own rules for wells, absorbance and wavelength. A file is saved in one transaction, so one bad reading means nothing from that file is saved.

## Results

These run on GitHub Actions.

| Part | Result |
|---|---|
| C# app, driver and simulator | Builds on Windows with no warnings, 47 tests pass |
| Full plate with 5% lost and 5% damaged replies | All 96 wells read correctly over TCP |
| App | Starts, reads a plate from the simulator and saves the screenshot in the README |
| Arduino protocol code | 183 checks pass on a PC with memory checks on |
| Arduino sketch | Compiles for the Uno: 22% of program space, 26% of memory |
| Lambda function | 44 tests pass against a fake S3 |
| Oracle storage | 5 tests pass against a real Oracle Database 23 in Docker |

## Not tested

- No real lab instrument was used. The simulator's readings are made up.
- The serial connection has no automated test and has not been tried with a board.
- The Arduino firmware has not run on hardware. It has one light sensor, so every well name reads the same spot.
- The Lambda function has not been deployed. Its AWS permissions and S3 trigger are untried.
- A JSON file exported by the app has not been passed to the Lambda function or the Oracle script. All of them follow the same written format and are tested separately.

## Next steps

1. Run the firmware on an Arduino Uno and connect the app over USB.
2. Deploy the Lambda function and upload a run exported by the app.
3. Add a second instrument type to see how much of the driver can be reused.
