using System.Text.Json;
using System.Text.RegularExpressions;

using Werkbank.Tools.Files;
using Werkbank.Tools.Paths;

namespace Werkbank.Permissions;

public enum RuleEffect
{
    Allow,
    Deny,
}

/// <summary>One rule, e.g. <c>allow command:dotnet test*</c> or <c>deny path:**/.env</c> (plan.md, section 7).</summary>
public sealed class PermissionRule
{
    private readonly Regex? command;
    private readonly Glob? path;

    private PermissionRule(RuleEffect effect, string entry, Regex? command, Glob? path)
    {
        Effect = effect;
        Entry = entry;
        this.command = command;
        this.path = path;
    }

    public RuleEffect Effect { get; }

    /// <summary>The entry as written in the file, e.g. <c>command:dotnet test*</c>.</summary>
    public string Entry { get; }

    public bool IsCommand => command is not null;

    /// <summary>The rule, or null if the entry has neither <c>command:</c> nor <c>path:</c> or no pattern.</summary>
    public static PermissionRule? Parse(RuleEffect effect, string entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (entry.StartsWith("command:", StringComparison.Ordinal) && CommandLine.Normalize(entry["command:".Length..]) is { Length: > 0 } pattern)
        {
            return new PermissionRule(effect, entry, CommandPattern(pattern), null);
        }

        if (entry.StartsWith("path:", StringComparison.Ordinal) && entry["path:".Length..].Trim() is { Length: > 0 } glob)
        {
            return new PermissionRule(effect, entry, null, Glob.Parse(glob.TrimStart('/')));
        }

        return null;
    }

    /// <param name="normalized">A normalized command or sub-command.</param>
    public bool MatchesCommand(string normalized) => command?.IsMatch(normalized) == true;

    /// <param name="relativePath">Canonical path relative to the workspace, with <c>/</c>.</param>
    public bool MatchesPath(string relativePath) => path?.IsMatch(relativePath) == true;

    public override string ToString() => $"{(Effect == RuleEffect.Allow ? "allow" : "deny")} {Entry}";

    /// <summary><c>*</c> stands for any characters (also <c>/</c> and spaces), <c>?</c> for one; case counts.</summary>
    private static Regex CommandPattern(string pattern)
    {
        var body = Regex.Escape(pattern).Replace(@"\*", ".*", StringComparison.Ordinal).Replace(@"\?", ".", StringComparison.Ordinal);
        return new Regex($"^{body}$", RegexOptions.NonBacktracking | RegexOptions.CultureInvariant | RegexOptions.Singleline);
    }
}

/// <summary>The rules of a session, read once at its start (spec AK-4.2). Deny always wins.</summary>
public sealed class RuleSet
{
    public RuleSet(IEnumerable<PermissionRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var list = rules.ToList();
        Allow = [.. list.Where(rule => rule.Effect == RuleEffect.Allow)];
        Deny = [.. list.Where(rule => rule.Effect == RuleEffect.Deny)];
    }

    public static RuleSet Empty { get; } = new([]);

    public IReadOnlyList<PermissionRule> Allow { get; }

    public IReadOnlyList<PermissionRule> Deny { get; }

    /// <summary>The deny rule that matches the whole command or any sub-command, split with and without quotes.</summary>
    public PermissionRule? DenyForCommand(string command)
    {
        ArgumentNullException.ThrowIfNull(command);

        var candidates = new List<string> { CommandLine.Normalize(command) };
        candidates.AddRange(CommandLine.Split(command, respectQuotes: true, out _));
        candidates.AddRange(CommandLine.Split(command, respectQuotes: false, out _));
        return Deny.FirstOrDefault(rule => rule.IsCommand && candidates.Any(rule.MatchesCommand));
    }

    /// <summary>
    /// The allow rules that together cover every sub-command, or null: without substitutions and with closed quotes
    /// only, otherwise no allow rule applies (plan.md, section 7).
    /// </summary>
    public IReadOnlyList<PermissionRule>? AllowForCommand(string command)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (CommandLine.HasSubstitution(command))
        {
            return null;
        }

        var parts = CommandLine.Split(command, respectQuotes: true, out var balanced);
        if (!balanced || parts.Count == 0)
        {
            return null;
        }

        var used = new List<PermissionRule>();
        foreach (var part in parts)
        {
            if (Allow.FirstOrDefault(rule => rule.IsCommand && rule.MatchesCommand(part)) is not { } rule)
            {
                return null;
            }

            if (!used.Contains(rule))
            {
                used.Add(rule);
            }
        }

        return used;
    }

    public PermissionRule? DenyForPath(string relativePath) => Deny.FirstOrDefault(rule => !rule.IsCommand && rule.MatchesPath(relativePath));

    public PermissionRule? AllowForPath(string relativePath) => Allow.FirstOrDefault(rule => !rule.IsCommand && rule.MatchesPath(relativePath));

    /// <summary>Files <c>list_files</c> and <c>search</c> leave out: those a deny rule forbids.</summary>
    public bool IsHidden(string relativePath) => DenyForPath(relativePath) is not null;
}

/// <summary>A rule file cannot be read; the session does not start, so no deny rule is silently lost.</summary>
public sealed class PermissionConfigException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>The rules of a session and what happened while reading them.</summary>
/// <param name="Files">The rule files that exist, as display names without local paths.</param>
/// <param name="Warnings">For the person; also in the audit log.</param>
public sealed record LoadedRules(RuleSet Rules, IReadOnlyList<string> Files, IReadOnlyList<string> Warnings);

/// <summary>
/// Reads the user file <c>~/.werkbank/settings.json</c> (allow and deny) and the workspace file
/// <c>.werkbank/settings.json</c> (deny only; allow is ignored with a warning), plan.md, section 7.
/// </summary>
public static class RuleFiles
{
    public const string UserDisplayName = "~/.werkbank/settings.json";
    public const string WorkspaceRelativePath = ".werkbank/settings.json";

    private const long MaxSize = 1_000_000;

    /// <summary>The user file in the home directory of the host user.</summary>
    public static string DefaultUserFile =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".werkbank", "settings.json");

    /// <param name="userFile">Path of the user file; null for none.</param>
    /// <param name="workspace">The guard of the workspace; the workspace file is read through it.</param>
    /// <exception cref="PermissionConfigException">A file exists but cannot be read or is not valid.</exception>
    public static LoadedRules Load(string? userFile, PathGuard workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        var rules = new List<PermissionRule>();
        var files = new List<string>();
        var warnings = new List<string>();

        if (userFile is not null && File.Exists(userFile))
        {
            if (new FileInfo(userFile).Length > MaxSize)
            {
                throw new PermissionConfigException($"{UserDisplayName} ist grösser als 1 MB.");
            }

            files.Add(UserDisplayName);
            Parse(UserDisplayName, File.ReadAllText(userFile), allowAllowed: true, rules, warnings);
        }

        if (Path.Exists(Path.Join(workspace.Root, WorkspaceRelativePath)))
        {
            files.Add(WorkspaceRelativePath);
            Parse(WorkspaceRelativePath, ReadWorkspaceFile(workspace), allowAllowed: false, rules, warnings);
        }

        return new LoadedRules(new RuleSet(rules), files, warnings);
    }

    private static string ReadWorkspaceFile(PathGuard workspace)
    {
        try
        {
            using var file = workspace.OpenRead(WorkspaceRelativePath);
            if (file.Stream.Length > MaxSize)
            {
                throw new PermissionConfigException($"{WorkspaceRelativePath} ist grösser als 1 MB.");
            }

            using var reader = new StreamReader(file.Stream);
            return reader.ReadToEnd();
        }
        catch (Exception exception) when (exception is PathGuardException or IOException or UnauthorizedAccessException)
        {
            throw new PermissionConfigException($"{WorkspaceRelativePath} kann nicht gelesen werden: {exception.Message}", exception);
        }
    }

    private static void Parse(string name, string json, bool allowAllowed, List<PermissionRule> rules, List<string> warnings)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        }
        catch (JsonException exception)
        {
            throw new PermissionConfigException($"{name} ist kein gültiges JSON: {exception.Message}", exception);
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new PermissionConfigException($"{name} muss ein JSON-Objekt mit «allow» und «deny» sein.");
            }

            foreach (var property in document.RootElement.EnumerateObject())
            {
                RuleEffect effect;
                switch (property.Name)
                {
                    case "allow":
                        effect = RuleEffect.Allow;
                        break;
                    case "deny":
                        effect = RuleEffect.Deny;
                        break;
                    default:
                        warnings.Add($"{name}: unbekannter Eintrag «{property.Name}» wird ignoriert.");
                        continue;
                }

                if (property.Value.ValueKind != JsonValueKind.Array)
                {
                    throw new PermissionConfigException($"{name}: «{property.Name}» muss eine Liste sein.");
                }

                foreach (var item in property.Value.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.String || PermissionRule.Parse(effect, item.GetString()!) is not { } rule)
                    {
                        warnings.Add($"{name}: «{item.GetRawText()}» in «{property.Name}» ist keine Regel (command:… oder path:…) und wird ignoriert.");
                        continue;
                    }

                    if (effect == RuleEffect.Allow && !allowAllowed)
                    {
                        warnings.Add($"{name}: «allow {rule.Entry}» wird ignoriert; im Workspace ist nur «deny» erlaubt.");
                        continue;
                    }

                    rules.Add(rule);
                }
            }
        }
    }
}
