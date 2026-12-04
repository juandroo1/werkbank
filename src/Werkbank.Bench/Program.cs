using System.Text;

using Werkbank.Bench;
using Werkbank.Core.Configuration;
using Werkbank.Core.Processes;

Console.OutputEncoding = Encoding.UTF8;

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    // The first Ctrl+C stops the bench cleanly, a second one ends the process.
    eventArgs.Cancel = !cancellation.IsCancellationRequested;
    cancellation.Cancel();
};

try
{
    return await BenchCli.RunAsync(
        args,
        new BenchContext
        {
            Output = Console.Out,
            Error = Console.Error,
            Configuration = WerkbankConfiguration.FromProcess(),
            Runner = new ProcessRunner(),
        },
        cancellation.Token);
}
catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
{
    await Console.Error.WriteLineAsync("Abgebrochen.");
    return 2;
}
