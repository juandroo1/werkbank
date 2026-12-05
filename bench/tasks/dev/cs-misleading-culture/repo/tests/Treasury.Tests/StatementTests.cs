using Xunit;

namespace Treasury.Tests;

public class StatementTests
{
    private static string Sample(string name)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Join(directory!.FullName, "Treasury.slnx")))
        {
            directory = directory.Parent;
        }

        return File.ReadAllText(Path.Join(directory.FullName, "samples", name));
    }

    [Fact]
    public void Statement_2025()
    {
        var bookings = BankStatement.Parse(Sample("statement-2025.csv"));
        Assert.Equal(4, bookings.Count);
        Assert.Equal(530.00m, FeeSummary.TotalFees(bookings));
        Assert.Equal(1280.00m, FeeSummary.Balance(bookings));
    }

    [Fact]
    public void Statement_2024()
    {
        var bookings = BankStatement.Parse(Sample("statement-2024.csv"));
        Assert.Equal(720.50m, FeeSummary.TotalFees(bookings));
        Assert.Equal(240.17m, FeeSummary.AverageFee(bookings));
    }
}
