namespace Library;

public sealed class Author
{
    public string Name { get; init; }

    public int? BornIn { get; init; }
}

public sealed class Book
{
    public string Isbn { get; init; }

    public string Title { get; init; }

    public string Subtitle { get; init; }

    public Author Author { get; init; }
}

public sealed class Member
{
    public Member(string id, string name)
    {
        Id = id;
        Name = name;
    }

    public string Id { get; }

    public string Name { get; }

    public string Email { get; set; }
}
