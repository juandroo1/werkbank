using Lines.Processing;
using Xunit;

namespace Lines.Tests;

public class StopNameTests
{
    [Theory]
    [InlineData("Bern (Kirchenfeld)", "Bern (Kirchenfeld)")]
    [InlineData("Bern (Kirchenfeld) (Kante B)", "Bern (Kirchenfeld)")]
    [InlineData("Bern  (Kirchenfeld),  Schulhaus (Steig 3)", "Bern (Kirchenfeld), Schulhaus")]
    [InlineData("Thun (Dürrenast), Bhf (Gleis 12)", "Thun (Dürrenast), Bahnhof")]
    [InlineData("Spiez (BE)", "Spiez (BE)")]
    [InlineData("Bern, Bahnhof (Gleis 4)", "Bern, Bahnhof")]
    [InlineData("Bern (Kante A) Nord", "Bern (Kante A) Nord")]
    [InlineData("Thun, Bahnhof (Perron 2)", "Thun, Bahnhof (Perron 2)")]
    [InlineData("Köniz (Liebefeld) (Steig C)", "Köniz (Liebefeld)")]
    public void Only_the_platform_suffix_is_dropped(string name, string normalized)
    {
        Assert.Equal(normalized, Normalizer.Normalize(name));
    }

    [Fact]
    public void The_export_keeps_its_quarters()
    {
        var network = NetworkLoader.LoadDirectory(NetworkTests.DataDirectory());
        Assert.Equal(406, network.Stops.Count);
        Assert.DoesNotContain("Bern", network.Stops);
        Assert.Equal(46, network.Stops.Count(stop => stop.Contains('(')));
        Assert.Equal(["105", "116", "117", "123", "129", "143", "21", "25", "42", "43", "59", "S3", "S9"], network.LinesAt("Bern (Kirchenfeld)"));
        Assert.Equal(["10", "125", "152", "27", "28", "30", "35", "S51"], network.LinesAt("Bern (Weissenbühl)"));
        Assert.DoesNotContain(network.Stops, stop => stop.Contains("Kante") || stop.Contains("Gleis") || stop.Contains("Steig"));
    }

    [Fact]
    public void The_report_of_the_export()
    {
        var network = NetworkLoader.LoadDirectory(NetworkTests.DataDirectory());
        Assert.Equal("Lines: 120\nStops: 406\n  Bus: 99 lines\n  Tram: 7 lines\n  Train: 14 lines\nBusiest stops:\n  Münsingen, Bahnhof (42 lines)\n  Bern, Bahnhof (41 lines)\n  Biel, Bahnhof (39 lines)\n  Spiez, Bahnhof (35 lines)\n  Burgdorf, Bahnhof (34 lines)\n  Lyss, Bahnhof (33 lines)\n  Thun, Bahnhof (28 lines)\n  Köniz, Bahnhof (27 lines)\n  Münsingen, Sonne (20 lines)\n  Steffisburg (Glockenthal) (20 lines)\n", NetworkReport.Render(network));
    }
}
