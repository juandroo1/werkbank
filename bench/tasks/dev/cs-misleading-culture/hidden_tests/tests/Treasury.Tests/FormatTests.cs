using Xunit;

namespace Treasury.Tests;

public class FormatTests
{
    private static decimal Amount(string header, string date, string amount) =>
        Assert.Single(BankStatement.Parse($"{header}\n{date};Test;{amount}\n")).Amount;

    [Theory]
    [InlineData("380,00", "380.00")]
    [InlineData("1.250,00", "1250.00")]
    [InlineData("1.234.567,89", "1234567.89")]
    [InlineData("-45,50", "-45.50")]
    [InlineData("-1.000,05", "-1000.05")]
    [InlineData("0,05", "0.05")]
    [InlineData("12,5", "12.5")]
    [InlineData("75", "75")]
    public void Old_format(string text, string expected)
    {
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), Amount("Datum;Text;Betrag", "02.03.2024", text));
    }

    [Theory]
    [InlineData("380.00", "380.00")]
    [InlineData("1'250.00", "1250.00")]
    [InlineData("1’250.00", "1250.00")]
    [InlineData("1'234'567.89", "1234567.89")]
    [InlineData("-1’000.50", "-1000.50")]
    [InlineData("0.05", "0.05")]
    [InlineData("75", "75")]
    public void New_format(string text, string expected)
    {
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), Amount("date;text;amount", "2025-03-02", text));
    }

    [Fact]
    public void The_2024_statement()
    {
        var bookings = BankStatement.Parse(
            "Datum;Text;Betrag\r\n15.01.2024;Mitgliederbeitrag Anna Meier;380,00\r\n15.01.2024;Mitgliederbeitrag Beat Kunz;150,00\r\n" +
            "\r\n03.02.2024;Platzmiete Halle;-1.250,00\r\n29.02.2024;Mitgliederbeitrag Carla Rossi;190,50\r\n12.03.2024;Spende Bäckerei Moser;2.000,00\r\n");
        Assert.Equal(5, bookings.Count);
        Assert.Equal(new DateOnly(2024, 2, 29), bookings[3].Date);
        Assert.Equal("Spende Bäckerei Moser", bookings[4].Text);
        Assert.Equal(720.50m, FeeSummary.TotalFees(bookings));
        Assert.Equal(1470.50m, FeeSummary.Balance(bookings));
        Assert.Equal(new SortedDictionary<int, decimal> { [1] = 530.00m, [2] = -1059.50m, [3] = 2000.00m }, FeeSummary.ByMonth(bookings));
    }

    [Fact]
    public void Average_keeps_bankers_rounding()
    {
        var day = new DateOnly(2024, 1, 15);
        Assert.Equal(10.00m, FeeSummary.AverageFee([new Booking(day, "Mitgliederbeitrag A", 10.00m), new Booking(day, "Mitgliederbeitrag B", 10.01m)]));
        Assert.Equal(10.02m, FeeSummary.AverageFee([new Booking(day, "Mitgliederbeitrag A", 10.01m), new Booking(day, "Mitgliederbeitrag B", 10.02m)]));
        var parsed = BankStatement.Parse("Datum;Text;Betrag\n15.01.2024;Mitgliederbeitrag A;100,00\n16.01.2024;Mitgliederbeitrag B;100,01\n");
        Assert.Equal(100.00m, FeeSummary.AverageFee(parsed));
        Assert.Equal(0m, FeeSummary.AverageFee([]));
    }

    [Fact]
    public void Byte_order_mark_and_quoted_texts()
    {
        var bookings = BankStatement.Parse(
            "﻿date;text;amount\n2025-04-01;\"Spende \"\"Freunde des TC\"\"; Bern\";500.00\n2025-04-02;\"Platzmiete\";-80.00\n");
        Assert.Equal(2, bookings.Count);
        Assert.Equal("Spende \"Freunde des TC\"; Bern", bookings[0].Text);
        Assert.Equal(500.00m, bookings[0].Amount);
        Assert.Equal("Platzmiete", bookings[1].Text);
        var old = BankStatement.Parse("﻿Datum;Text;Betrag\r\n01.04.2024;\"Kurs; Halle\";-1.000\r\n");
        Assert.Equal(-1000m, Assert.Single(old).Amount);
    }

    [Theory]
    [InlineData("Datum;Text;Betrag\n2024-01-15;Test;380,00\n")]
    [InlineData("Datum;Text;Betrag\n15.01.2024;Test;380.00\n")]
    [InlineData("Datum;Text;Betrag\n15.01.2024;Test;1'250,00\n")]
    [InlineData("date;text;amount\n15.01.2025;Test;380.00\n")]
    [InlineData("date;text;amount\n2025-01-15;Test;380,00\n")]
    [InlineData("date;text;amount\n2025-01-15;Test;1.250.00\n")]
    [InlineData("datum;text;betrag\n2025-01-15;Test;380.00\n")]
    [InlineData("date;amount\n2025-01-15;380.00\n")]
    [InlineData("date;text;amount\n2025-01-15;Kurs; Halle;380.00\n")]
    [InlineData("date;text;amount\n2025-01-15;\"Kurs;380.00\n")]
    public void Lines_that_do_not_fit_their_format(string content)
    {
        Assert.Throws<FormatException>(() => BankStatement.Parse(content));
    }
}
