using System.Reflection;
using Timetable.Core;
using Xunit;

namespace Timetable.Tests;

public class SplitTests
{
    [Fact]
    public void The_model_lives_in_timetable_core()
    {
        foreach (var type in new[] { typeof(Departure), typeof(Stop), typeof(Platform) })
        {
            Assert.Equal("Timetable.Core", type.Assembly.GetName().Name);
            Assert.Equal("Timetable.Core", type.Namespace);
        }

        var parser = typeof(Departure).Assembly.GetType("Timetable.Core.TimeOfDayParser");
        Assert.NotNull(parser);
    }

    [Fact]
    public void The_services_live_in_timetable()
    {
        Assert.Equal("Timetable", typeof(FeedReader).Assembly.GetName().Name);
        Assert.Equal("Timetable", typeof(Board).Namespace);
        Assert.Null(typeof(FeedReader).Assembly.GetType("Timetable.Core.Departure"));
        Assert.Null(typeof(FeedReader).Assembly.GetType("Timetable.Departure"));
        Assert.Null(typeof(FeedReader).Assembly.GetType("Timetable.Core.TimeOfDayParser"));
    }

    [Fact]
    public void The_core_does_not_depend_on_the_services()
    {
        var references = typeof(Departure).Assembly.GetReferencedAssemblies().Select(name => name.Name);
        Assert.DoesNotContain("Timetable", references);
    }

    [Fact]
    public void Feed_with_platforms_and_comments()
    {
        var departures = FeedReader.Read(new StringReader("# night\nN2;Ostermundigen; 00:15 ; B\n\nN11;Köniz;00:40;\n"));
        Assert.Equal(
            [
                new Departure("N2", "Ostermundigen", new TimeOnly(0, 15), new Platform("B")),
                new Departure("N11", "Köniz", new TimeOnly(0, 40)),
            ],
            departures);
    }

    [Fact]
    public void Feed_errors()
    {
        var error = Assert.Throws<FormatException>(() => FeedReader.Read(new StringReader("S1;Thun\n")));
        Assert.Equal("line 1: expected 3 or 4 fields", error.Message);
        Assert.Throws<FormatException>(() => FeedReader.Read(new StringReader("S1;Thun;7:5")));
    }

    [Fact]
    public void Board_with_a_limit()
    {
        var board = new Board(new Stop("8507000", "Bern"), FeedReader.Read(new StringReader("A;X;10:00\nB;Y;10:01\nC;Z;10:02\n")));
        Assert.Equal(["A", "B"], board.Next(new TimeOnly(9, 0), 2).Select(d => d.Line));
        Assert.Equal("Bern (10:01)\nB Y 10:01\nC Z 10:02\n", board.Render(new TimeOnly(10, 1)));
    }
}
