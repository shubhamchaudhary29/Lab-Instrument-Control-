# Lab Instrument Control

A Windows desktop app (C#, .NET 8, WPF) that controls a 96-well plate reader over TCP or serial and exports the readings as CSV, JSON and XML. A small AWS Lambda function (Python) checks uploaded runs, and a Python script saves runs in an Oracle database. The plate reader is simulated, so you can try it without lab hardware.

![The app after reading a plate from the simulator](docs/app.png)

## Run it

You need Windows and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). In two terminals:

```
dotnet run --project src/LabInstrument.Simulator -- --drop-rate 0.03 --corrupt-rate 0.03
dotnet run --project src/LabInstrument.App
```

Press Connect, then read the plate. The two options make the simulator lose and damage some replies, so you can watch the app recover. Leave them out for a clean run.

## Tests

```
dotnet test
make -C firmware/test
cd lambda && pip install -r requirements-dev.txt && python -m pytest
```

## What is in here

| Folder | What it is |
|---|---|
| `src/LabInstrument.Core` | Protocol, serial and TCP connections, driver, file export |
| `src/LabInstrument.App` | The WPF app |
| `src/LabInstrument.Simulator` | A fake plate reader that listens on TCP |
| `firmware` | Arduino Uno sketch that speaks the same protocol |
| `lambda` | AWS Lambda function that checks runs and writes clean CSV |
| `database` | Oracle tables and the script that fills them |
| `docs` | [Report](docs/REPORT.md), [protocol](docs/PROTOCOL.md), [file format](docs/RUN_FORMAT.md) |

The firmware has not run on a real board, and the Lambda function has not been deployed to AWS. The [report](docs/REPORT.md) lists what was tested.
