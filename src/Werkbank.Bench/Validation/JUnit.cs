using System.Xml;
using System.Xml.Linq;

namespace Werkbank.Bench.Validation;

public enum TestStatus
{
    Passed,
    Failed,
    Skipped,
}

/// <summary>
/// Reads JUnit XML as pytest (<c>--junitxml</c>), Node (<c>--test-reporter=junit</c>) and xunit.v3
/// (<c>--report-xunit-junit</c>) write it. A test is called <c>classname::name</c>; Node puts the same classname on
/// every test and names the file instead, so there it is <c>file::name</c> with the file relative to the workspace.
/// </summary>
public static class JUnit
{
    private const string Workspace = "/workspace/";

    /// <exception cref="FormatException">The XML is not valid.</exception>
    public static IReadOnlyDictionary<string, TestStatus> Parse(string xml)
    {
        XDocument document;
        try
        {
            // The files come from the sandbox: no document type definitions, no entities.
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using var reader = XmlReader.Create(new StringReader(xml), settings);
            document = XDocument.Load(reader, LoadOptions.None);
        }
        catch (XmlException exception)
        {
            throw new FormatException("Die JUnit-Datei ist kein gültiges XML: " + exception.Message, exception);
        }

        var tests = new Dictionary<string, TestStatus>(StringComparer.Ordinal);
        foreach (var testcase in document.Descendants("testcase"))
        {
            var name = (string?)testcase.Attribute("name") ?? "";
            var file = (string?)testcase.Attribute("file");
            var scope = file is not null
                ? (file.StartsWith(Workspace, StringComparison.Ordinal) ? file[Workspace.Length..] : file)
                : (string?)testcase.Attribute("classname") ?? "";
            if (file is not null)
            {
                // Node puts tests of a describe block into a testsuite of that name.
                var suites = testcase.Ancestors("testsuite").Reverse().Select(suite => (string?)suite.Attribute("name") ?? "").ToList();
                if (suites.Count > 0)
                {
                    scope += "::" + string.Join(" > ", suites);
                }
            }

            var id = $"{scope}::{name}";
            var status = testcase.Elements().Any(element => element.Name.LocalName is "failure" or "error")
                ? TestStatus.Failed
                : testcase.Elements().Any(element => element.Name.LocalName == "skipped") ? TestStatus.Skipped : TestStatus.Passed;

            // A name that appears twice counts as failed if any of them failed.
            tests[id] = tests.TryGetValue(id, out var earlier) && earlier == TestStatus.Failed ? TestStatus.Failed : status;
        }

        return tests;
    }
}
