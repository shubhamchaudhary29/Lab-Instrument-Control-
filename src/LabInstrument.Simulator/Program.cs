using System.Net.Sockets;
using LabInstrument.Simulator;

try
{
    await using var server = new SimulatorServer(SimulatorOptions.Parse(args));
    server.Start();
    Console.WriteLine($"Plate reader simulator listening on 127.0.0.1:{server.Port}. Press Ctrl+C to stop.");
    await Task.Delay(Timeout.Infinite);
    return 0;
}
catch (Exception ex) when (ex is FormatException or OverflowException or SocketException)
{
    Console.Error.WriteLine(ex.Message);
    Console.Error.WriteLine("Options: --port 5025 --seed 1 --drop-rate 0.05 --corrupt-rate 0.05");
    return 1;
}
