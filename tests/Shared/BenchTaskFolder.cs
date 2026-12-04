namespace Werkbank.Tests.Shared;

/// <summary>
/// Writes a small bench task to disk: Python, a bug in <c>add</c>, a visible test for <c>mul</c> that passes from the
/// start, a hidden test for <c>add</c> and a reference patch that fixes the bug. Tests change single files to break it.
/// </summary>
public static class BenchTaskFolder
{
    public const string Id = "py-fixture-add";

    public const string Calc = "def add(a, b):\n    return a - b\n\n\ndef mul(a, b):\n    return a * b\n";

    public const string VisibleTest = "from calc import mul\n\n\ndef test_mul():\n    assert mul(2, 3) == 6\n";

    public const string HiddenTest = "from calc import add\n\n\ndef test_add():\n    assert add(2, 3) == 5\n";

    public const string Patch =
        "diff --git a/calc.py b/calc.py\n" +
        "--- a/calc.py\n" +
        "+++ b/calc.py\n" +
        "@@ -1,5 +1,5 @@\n" +
        " def add(a, b):\n" +
        "-    return a - b\n" +
        "+    return a + b\n" +
        " \n" +
        " \n" +
        " def mul(a, b):\n";

    public const string Meta = """
        {
          "id": "py-fixture-add",
          "language": "python",
          "category": "bugfix",
          "test_command": "pytest -q -p no:cacheprovider --junitxml={results}/junit.xml",
          "protected": ["test_*.py"],
          "max_turns": 10,
          "max_cost_usd": 0.5,
          "test_timeout_seconds": 120
        }
        """;

    /// <summary>Creates <c>&lt;root&gt;/dev/py-fixture-add/</c> and returns the task directory.</summary>
    public static string Create(string root)
    {
        var directory = Path.Join(root, "dev", Id);
        Write(directory, "meta.json", Meta);
        Write(directory, "task.md", "`add(a, b)` in calc.py returns the wrong sum. Fix it.\n");
        Write(directory, "repo/calc.py", Calc);
        Write(directory, "repo/test_calc.py", VisibleTest);
        Write(directory, "hidden_tests/test_hidden.py", HiddenTest);
        Write(directory, "reference/solution.patch", Patch);
        return directory;
    }

    public static void Write(string directory, string relativePath, string content)
    {
        var path = Path.Join(directory, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }
}
