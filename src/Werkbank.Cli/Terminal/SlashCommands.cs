namespace Werkbank.Cli.Terminal;

/// <summary>A slash command of the interactive session.</summary>
/// <param name="Argument">Hint for the argument, null without one.</param>
public sealed record SlashCommand(string Name, string? Argument, string Description);

/// <summary>The slash commands (spec AK-1.3): one list for <c>/help</c> and the suggestions while typing (AK-1.6).</summary>
public static class SlashCommands
{
    public static IReadOnlyList<SlashCommand> All { get; } =
    [
        new("/mode", "[plan|default|auto-edit|auto]", "Berechtigungsmodus anzeigen oder wechseln"),
        new("/cost", null, "Tokens und Kosten dieser Session"),
        new("/compact", null, "Verlauf jetzt durch eine Zusammenfassung ersetzen"),
        new("/clear", null, "Neue Session im selben Container beginnen"),
        new("/todo", null, "Todo-Liste des Modells anzeigen"),
        new("/help", null, "Diese Hilfe"),
        new("/exit", null, "Session beenden und Änderungen zusammenfassen"),
    ];

    /// <summary>The commands that start with the line, by name; none once the line has a space or is no command.</summary>
    public static IReadOnlyList<SlashCommand> Matching(IReadOnlyList<SlashCommand> commands, string line)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(line);

        return line.StartsWith('/') && !line.Contains(' ', StringComparison.Ordinal)
            ? [.. commands.Where(command => command.Name.StartsWith(line, StringComparison.Ordinal)).OrderBy(command => command.Name, StringComparer.Ordinal)]
            : [];
    }
}
