using Lines.Processing;
using Xunit;

namespace Lines.Tests;

public class NetworkTests
{
    internal static string DataDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Join(directory.FullName, "Lines.slnx")))
        {
            directory = directory.Parent;
        }

        return Path.Join(directory?.FullName ?? throw new InvalidOperationException("Lines.slnx not found"), "data", "lines");
    }

    [Fact]
    public void The_export_loads()
    {
        var network = NetworkLoader.LoadDirectory(DataDirectory());
        Assert.Equal(120, network.Lines.Count);
        Assert.Equal(["102", "104", "105", "106", "117", "12", "123", "128", "14", "143", "145", "15", "26", "29", "35", "40", "47", "48", "50", "54", "7", "9", "S31", "S44", "S51", "S52", "S8", "S9"], network.LinesAt("Thun, Bahnhof"));
    }

    [Theory]
    [InlineData("Thun, Bahnhof", "Thun, Bahnhof")]
    [InlineData("  Thun,   Bhf ", "Thun, Bahnhof")]
    [InlineData("Thun, Bhf (Gleis 2)", "Thun, Bahnhof")]
    [InlineData("Worb, Bhfstrasse", "Worb, Bhfstrasse")]
    public void Normalized_names(string name, string normalized)
    {
        Assert.Equal(normalized, Normalizer.Normalize(name));
    }

    [Fact]
    public void Duplicate_line_ids_are_rejected()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var file = "operator \"o\"\nmode bus\nline 1 \"x\"\n stop A\n stop B\nend\n";
            System.IO.File.WriteAllText(Path.Join(directory.FullName, "a.line"), file);
            System.IO.File.WriteAllText(Path.Join(directory.FullName, "b.line"), file);
            Assert.Throws<InvalidDataException>(() => NetworkLoader.LoadDirectory(directory.FullName));
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
