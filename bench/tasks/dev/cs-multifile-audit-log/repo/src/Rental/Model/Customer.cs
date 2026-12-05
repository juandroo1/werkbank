namespace Rental.Model;

public enum Tier
{
    Standard,
    Plus,
}

public sealed record Customer(string Id, string Name, string Email, Tier Tier)
{
    public bool Blocked { get; set; }
}
