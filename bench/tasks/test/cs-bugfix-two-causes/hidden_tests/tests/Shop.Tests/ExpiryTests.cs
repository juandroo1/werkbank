using Xunit;

namespace Shop.Tests;

public class ExpiryTests
{
    private static readonly DateTimeOffset Noon = new(2026, 6, 6, 12, 0, 0, TimeSpan.Zero);

    private static Stock WithJerseys(int count)
    {
        var stock = new Stock();
        stock.Receive("jersey-m", count);
        return stock;
    }

    [Fact]
    public void A_reservation_lasts_less_than_15_minutes()
    {
        var stock = WithJerseys(3);
        stock.Reserve("jersey-m", 2, Noon);
        Assert.Equal(1, stock.Available("jersey-m", Noon.AddMinutes(15).AddTicks(-1)));
        Assert.Equal(3, stock.Available("jersey-m", Noon.AddMinutes(15)));
        Assert.Equal(3, stock.Available("jersey-m", Noon.AddHours(2)));
    }

    [Fact]
    public void Expired_stock_can_be_reserved_again()
    {
        var stock = WithJerseys(2);
        stock.Reserve("jersey-m", 2, Noon);
        Assert.Throws<OutOfStockException>(() => stock.Reserve("jersey-m", 1, Noon.AddMinutes(14)));
        stock.Reserve("jersey-m", 2, Noon.AddMinutes(15));
        Assert.Equal(0, stock.Available("jersey-m", Noon.AddMinutes(16)));
    }

    [Fact]
    public void An_expired_reservation_cannot_be_confirmed()
    {
        var stock = WithJerseys(2);
        var old = stock.Reserve("jersey-m", 2, Noon);
        var other = stock.Reserve("jersey-m", 2, Noon.AddMinutes(20));
        Assert.Throws<ReservationNotFoundException>(() => stock.Confirm(old, 1, Noon.AddMinutes(21)));
        Assert.Equal(2, stock.OnHand("jersey-m"));
        stock.Confirm(other, 2, Noon.AddMinutes(21));
        Assert.Equal(0, stock.OnHand("jersey-m"));
    }

    [Fact]
    public void Expiry_is_checked_even_without_other_reservations()
    {
        var stock = WithJerseys(2);
        var id = stock.Reserve("jersey-m", 1, Noon);
        Assert.Throws<ReservationNotFoundException>(() => stock.Confirm(id, 1, Noon.AddMinutes(15)));
        Assert.Throws<ReservationNotFoundException>(() => stock.Cancel(id, Noon.AddMinutes(30)));
        Assert.Equal(2, stock.OnHand("jersey-m"));
        Assert.Equal(2, stock.Available("jersey-m", Noon.AddMinutes(30)));
    }

    [Fact]
    public void Partial_confirmation()
    {
        var stock = WithJerseys(5);
        var id = stock.Reserve("jersey-m", 3, Noon);
        stock.Confirm(id, 1, Noon.AddMinutes(1));
        Assert.Equal(4, stock.OnHand("jersey-m"));
        Assert.Equal(2, stock.Available("jersey-m", Noon.AddMinutes(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => stock.Confirm(id, 3, Noon.AddMinutes(2)));
        stock.Cancel(id, Noon.AddMinutes(2));
        Assert.Equal(4, stock.Available("jersey-m", Noon.AddMinutes(2)));
        Assert.Throws<ReservationNotFoundException>(() => stock.Cancel(id, Noon.AddMinutes(3)));
    }

    [Fact]
    public void The_rest_of_a_partly_confirmed_reservation_expires()
    {
        var stock = WithJerseys(5);
        var id = stock.Reserve("jersey-m", 3, Noon);
        stock.Confirm(id, 2, Noon.AddMinutes(10));
        Assert.Equal(2, stock.Available("jersey-m", Noon.AddMinutes(14)));
        Assert.Equal(3, stock.Available("jersey-m", Noon.AddMinutes(15)));
        Assert.Throws<ReservationNotFoundException>(() => stock.Confirm(id, 1, Noon.AddMinutes(16)));
        Assert.Equal(3, stock.OnHand("jersey-m"));
    }

    [Fact]
    public void A_completely_confirmed_reservation_is_over()
    {
        var stock = WithJerseys(2);
        var id = stock.Reserve("jersey-m", 2, Noon);
        stock.Confirm(id, 2, Noon.AddMinutes(1));
        Assert.Throws<ReservationNotFoundException>(() => stock.Cancel(id, Noon.AddMinutes(2)));
        Assert.Throws<ReservationNotFoundException>(() => stock.Confirm(id, 1, Noon.AddMinutes(2)));
        Assert.Equal(0, stock.Available("jersey-m", Noon.AddMinutes(2)));
    }

    [Fact]
    public void Products_are_separate()
    {
        var stock = WithJerseys(2);
        stock.Receive("ball", 4);
        stock.Reserve("ball", 3, Noon);
        Assert.Equal(2, stock.Available("jersey-m", Noon));
        Assert.Equal(1, stock.Available("ball", Noon));
        Assert.Equal(0, stock.Available("grip", Noon));
    }
}
