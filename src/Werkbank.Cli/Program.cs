using Werkbank.Cli;
using Werkbank.Core.Configuration;
using Werkbank.Core.Processes;
using Werkbank.Core.Sessions;

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};

return await WerkbankCli.RunAsync(
    args,
    Console.Out,
    Console.Error,
    WerkbankConfiguration.FromProcess(),
    new ProcessRunner(),
    SessionStore.ForUser(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)),
    cancellation.Token);
