using Werkbank.Core.Configuration;
using Werkbank.Core.Llm.Anthropic;
using Werkbank.Core.Llm.ClaudeCode;
using Werkbank.Core.Processes;

namespace Werkbank.Core.Llm;

/// <summary>Creates the model client of the configured backend (spec AK-5.5).</summary>
public static class ModelClientFactory
{
    public static IModelClient Create(WerkbankSettings settings, IProcessRunner runner)
    {
        ArgumentNullException.ThrowIfNull(settings);

        return settings.Backend switch
        {
            LlmBackend.Api when settings.HasApiKey => new AnthropicModelClient(settings.ApiKey!),
            LlmBackend.Api => throw new InvalidOperationException("Backend api braucht einen API-Key (ANTHROPIC_API_KEY)."),
            LlmBackend.ClaudeCode => new ClaudeCodeModelClient(runner, settings.ClaudeExecutable),
            _ => throw new InvalidOperationException("Das Backend replay spielt eine Replay-Datei ab und wird nur in Tests direkt erzeugt."),
        };
    }
}
