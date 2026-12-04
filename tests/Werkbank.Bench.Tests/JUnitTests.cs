using Werkbank.Bench.Validation;

namespace Werkbank.Bench.Tests;

/// <summary>Samples as the toolchains in the sandbox images write them (checked offline on 2026-12-04).</summary>
public class JUnitTests
{
    [Fact]
    public void Pytest_results_are_named_by_classname()
    {
        const string xml = """
            <?xml version="1.0" encoding="utf-8"?><testsuites name="pytest tests"><testsuite name="pytest" errors="1" failures="1" skipped="1" tests="4">
            <testcase classname="test_calc" name="test_mul" time="0.001" />
            <testcase classname="test_calc" name="test_add" time="0.001"><failure message="assert -1 == 5">trace</failure></testcase>
            <testcase classname="tests.test_io" name="test_read[a]" time="0.001"><error message="fixture">trace</error></testcase>
            <testcase classname="tests.test_io" name="test_slow" time="0"><skipped message="slow" /></testcase>
            </testsuite></testsuites>
            """;

        var tests = JUnit.Parse(xml);

        Assert.Equal(TestStatus.Passed, tests["test_calc::test_mul"]);
        Assert.Equal(TestStatus.Failed, tests["test_calc::test_add"]);
        Assert.Equal(TestStatus.Failed, tests["tests.test_io::test_read[a]"]);
        Assert.Equal(TestStatus.Skipped, tests["tests.test_io::test_slow"]);
        Assert.Equal(4, tests.Count);
    }

    [Fact]
    public void Node_results_are_named_by_file_and_describe_block()
    {
        const string xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <testsuites>
            	<testcase name="adds" time="0.000780" classname="test" file="/workspace/add.test.ts"/>
            	<testsuite name="minutesUntil" time="0.001" disabled="0" errors="0" tests="2" failures="1" skipped="0" hostname="x">
            		<testcase name="works before midnight" time="0.0001" classname="test" file="/workspace/src/time.test.ts"/>
            		<testcase name="works across midnight" time="0.0001" classname="test" file="/workspace/src/time.test.ts">
            			<failure type="testCodeFailure" message="Expected values to be strictly equal">trace</failure>
            		</testcase>
            	</testsuite>
            	<!-- tests 3 -->
            </testsuites>
            """;

        var tests = JUnit.Parse(xml);

        Assert.Equal(TestStatus.Passed, tests["add.test.ts::adds"]);
        Assert.Equal(TestStatus.Passed, tests["src/time.test.ts::minutesUntil::works before midnight"]);
        Assert.Equal(TestStatus.Failed, tests["src/time.test.ts::minutesUntil::works across midnight"]);
        Assert.Equal(3, tests.Count);
    }

    [Fact]
    public void Xunit_results_are_named_by_class_and_method()
    {
        const string xml = """
            <testsuites name="Test results" tests="2" failures="1" errors="0"><testsuite name="/workspace/bin/Debug/net10.0/Shop.Tests.dll" tests="2">
            <testcase name="Shop.Tests.PageTests.Counts_pages" time="0.033000" classname="Shop.Tests.PageTests" />
            <testcase name="Shop.Tests.PageTests.Rejects_zero" time="0.010000" classname="Shop.Tests.PageTests"><failure type="Xunit.Sdk.ThrowsException" message="Assert.Throws() Failure">trace</failure></testcase>
            </testsuite></testsuites>
            """;

        var tests = JUnit.Parse(xml);

        Assert.Equal(TestStatus.Passed, tests["Shop.Tests.PageTests::Shop.Tests.PageTests.Counts_pages"]);
        Assert.Equal(TestStatus.Failed, tests["Shop.Tests.PageTests::Shop.Tests.PageTests.Rejects_zero"]);
    }

    [Fact]
    public void A_name_that_appears_twice_counts_as_failed_if_one_failed()
    {
        const string xml = """
            <testsuites><testsuite name="a">
            <testcase classname="c" name="t"><failure /></testcase>
            <testcase classname="c" name="t" />
            </testsuite></testsuites>
            """;

        Assert.Equal(TestStatus.Failed, JUnit.Parse(xml)["c::t"]);
    }

    [Fact]
    public void An_empty_report_has_no_tests()
    {
        Assert.Empty(JUnit.Parse("<testsuites />"));
    }

    [Fact]
    public void Invalid_xml_is_a_format_error()
    {
        var exception = Assert.Throws<FormatException>(() => JUnit.Parse("<testsuites><testcase"));

        Assert.StartsWith("Die JUnit-Datei ist kein gültiges XML", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_document_type_definition_is_refused()
    {
        const string xml = "<!DOCTYPE x [<!ENTITY e SYSTEM \"file:///etc/passwd\">]><testsuites><testcase classname=\"&e;\" name=\"t\" /></testsuites>";

        Assert.Throws<FormatException>(() => JUnit.Parse(xml));
    }
}
