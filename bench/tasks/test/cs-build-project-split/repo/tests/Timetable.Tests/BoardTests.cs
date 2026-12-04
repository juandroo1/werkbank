using Timetable.Core;
using Xunit;

namespace Timetable.Tests;

public class BoardTests
{
    private const string Feed = """
        # Bern Bahnhof, platform side
        S1;Thun;12:10;3
        IC;Zürich HB;12:02;7
        9;Wabern;12:04
        S2;Langnau;11:55;4
        """;

    [Fact]
    public void Reads_the_feed()
    {
        var departures = FeedReader.Read(new StringReader(Feed));
        Assert.Equal(4, departures.Count);
        Assert.Equal(new Departure("S1", "Thun", new TimeOnly(12, 10), new Platform("3")), departures[0]);
        Assert.Null(departures[2].Platform);
    }

    [Fact]
    public void Board_shows_the_next_departures()
    {
        var board = new Board(new Stop("8507000", "Bern"), FeedReader.Read(new StringReader(Feed)));
        Assert.Equal("Bern (12:00)\nIC Zürich HB 12:02 (Gleis 7)\n9 Wabern 12:04\nS1 Thun 12:10 (Gleis 3)\n", board.Render(new TimeOnly(12, 0)));
    }

    [Fact]
    public void Invalid_times()
    {
        Assert.Throws<FormatException>(() => FeedReader.Read(new StringReader("S1;Thun;25:00")));
    }
}
