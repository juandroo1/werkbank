using Werkbank.Core.Configuration;
using Werkbank.Core.Llm.ClaudeCode;
using Werkbank.Core.Processes;
using Werkbank.Sandbox;

namespace Werkbank.Cli;

/// <summary>
/// <c>werkbank doctor</c>: is the configuration valid, is Docker reachable with Linux containers, do the sandbox images
/// exist, and is the configured backend ready? Exit code 0 when everything required is in order, otherwise 1.
/// The API key is never printed, only whether it is set.
/// </summary>
public sealed class DoctorCommand(ConfigurationResult configuration, IProcessRunner runner)
{
    private const int LabelWidth = 14;
    private const int StatusWidth = 8;

    public async Task<int> RunAsync(TextWriter output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(output);

        var ok = await CheckConfigurationAsync(output);
        ok &= await CheckDockerAsync(output, cancellationToken);
        if (configuration.Settings is { } settings)
        {
            ok &= await CheckBackendAsync(settings, output, cancellationToken);
        }

        return ok ? ExitCodes.Ok : ExitCodes.Error;
    }

    private async Task<bool> CheckConfigurationAsync(TextWriter output)
    {
        var files = configuration.LoadedFiles.Count == 0 ? "keine .env-Datei" : $".env: {string.Join(", ", configuration.LoadedFiles)}";
        if (configuration.Settings is not { } settings)
        {
            await output.WriteLineAsync(Line("Konfiguration", "fehler", files));
            foreach (var error in configuration.Errors)
            {
                await output.WriteLineAsync(Line("", "", error));
            }

            return false;
        }

        var backend = WerkbankConfiguration.Name(settings.Backend);
        var effort = WerkbankConfiguration.Name(settings.Effort);
        await output.WriteLineAsync(Line("Konfiguration", "ok", $"Backend {backend}, Modell {settings.Model}, Effort {effort} ({files})"));
        return true;
    }

    private async Task<bool> CheckDockerAsync(TextWriter output, CancellationToken cancellationToken)
    {
        var docker = new DockerCli(runner);
        try
        {
            var info = await docker.GetServerInfoAsync(cancellationToken);
            if (!string.Equals(info.OsType, "linux", StringComparison.OrdinalIgnoreCase))
            {
                await output.WriteLineAsync(Line("Docker", "fehler", $"{info.ServerVersion} mit {info.OsType}-Containern; Werkbank braucht Linux-Container"));
                return false;
            }

            await output.WriteLineAsync(Line("Docker", "ok", $"{info.ServerVersion} ({info.OsType}/{info.Architecture}, {info.OperatingSystem})"));
        }
        catch (Exception exception) when (exception is HostExecutableNotFoundException or InvalidOperationException or TimeoutException)
        {
            await output.WriteLineAsync(Line("Docker", "fehler", exception.Message));
            await output.WriteLineAsync(Line("Images", "–", "übersprungen (Docker nicht verfügbar)"));
            return false;
        }

        var ok = true;
        foreach (var image in SandboxImages.All)
        {
            if (await docker.ImageExistsAsync(image, cancellationToken))
            {
                await output.WriteLineAsync(Line("Image", "ok", image));
            }
            else
            {
                await output.WriteLineAsync(Line("Image", "fehlt", $"{image} – im geklonten Werkbank-Repo bauen mit: {SandboxImages.BuildCommand}"));
                ok = false;
            }
        }

        return ok;
    }

    private async Task<bool> CheckBackendAsync(WerkbankSettings settings, TextWriter output, CancellationToken cancellationToken)
    {
        var apiKey = settings.HasApiKey ? "gesetzt" : "nicht gesetzt";
        switch (settings.Backend)
        {
            case LlmBackend.Api:
                if (!settings.HasApiKey)
                {
                    await output.WriteLineAsync(Line("Backend", "fehler", "api: ANTHROPIC_API_KEY ist nicht gesetzt"));
                    return false;
                }

                await output.WriteLineAsync(Line("Backend", "ok", "api: API-Key gesetzt"));
                return true;

            case LlmBackend.ClaudeCode:
                await output.WriteLineAsync(Line("API-Key", "–", $"{apiKey} (nur für Backend api nötig)"));
                try
                {
                    var version = await new ClaudeCodeCli(runner, settings.ClaudeExecutable).GetVersionAsync(cancellationToken);
                    await output.WriteLineAsync(Line("Backend", "ok", $"claude-code: {version}"));
                    return true;
                }
                catch (Exception exception) when (exception is HostExecutableNotFoundException or InvalidOperationException or TimeoutException)
                {
                    await output.WriteLineAsync(Line("Backend", "fehler", $"claude-code: {exception.Message}"));
                    return false;
                }

            default:
                await output.WriteLineAsync(Line("API-Key", "–", $"{apiKey} (nur für Backend api nötig)"));
                await output.WriteLineAsync(Line("Backend", "ok", "replay: nur für Tests, ohne Modellaufrufe"));
                return true;
        }
    }

    private static string Line(string label, string status, string text) =>
        $"{label.PadRight(LabelWidth)}{status.PadRight(StatusWidth)}{text}".TrimEnd();
}
