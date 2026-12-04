using System.Text.RegularExpressions;

namespace Lines.Processing;

/// <summary>
/// The name under which a stop appears in the network (docs/FORMAT.md, "Stop names"): spaces collapsed, the
/// platform suffix removed and the abbreviation "Bhf" written out.
/// </summary>
public static partial class Normalizer
{
    public static string Normalize(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var text = Spaces().Replace(name.Trim(), " ");
        text = PlatformSuffix().Replace(text, "");
        return Abbreviation().Replace(text, "Bahnhof");
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\s*\(.*\)$")]
    private static partial Regex PlatformSuffix();

    [GeneratedRegex(@"\bBhf\b")]
    private static partial Regex Abbreviation();
}
