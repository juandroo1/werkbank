using Xunit;

namespace Library.Tests;

public class LibraryTests
{
    private static Library NewLibrary()
    {
        var library = new Library();
        library.Add(new Book
        {
            Isbn = "978-3-257-23820-2",
            Title = "Der Richter und sein Henker",
            Subtitle = "Kriminalroman",
            Author = new Author { Name = "Friedrich Dürrenmatt", BornIn = 1921 },
        });
        library.Add(new Book
        {
            Isbn = "978-3-518-36803-8",
            Title = "Homo faber",
            Subtitle = "",
            Author = new Author { Name = "Max Frisch" },
        });
        return library;
    }

    [Fact]
    public void Finds_books_by_isbn()
    {
        var library = NewLibrary();
        Assert.Equal("Homo faber", library.FindByIsbn("978-3-518-36803-8")?.Title);
    }

    [Fact]
    public void Display_title_with_subtitle()
    {
        var library = NewLibrary();
        var book = library.FindByIsbn("978-3-257-23820-2");
        Assert.NotNull(book);
        Assert.Equal("Der Richter und sein Henker: Kriminalroman", library.DisplayTitle(book));
    }

    [Fact]
    public void Lend_and_return()
    {
        var library = NewLibrary();
        var member = new Member("M-7", "Vreni") { Email = " Vreni@Example.ch " };
        library.Lend("978-3-518-36803-8", member, new DateOnly(2026, 12, 20));
        Assert.Same(member, library.BorrowerOf("978-3-518-36803-8"));
        Assert.Equal("vreni@example.ch", library.ContactOf("978-3-518-36803-8"));
        Assert.Throws<InvalidOperationException>(() => library.Lend("978-3-518-36803-8", member, new DateOnly(2026, 12, 21)));
        library.Return("978-3-518-36803-8");
        library.Lend("978-3-518-36803-8", member, new DateOnly(2026, 12, 21));
    }

    [Fact]
    public void Overdue_books_raise_the_event()
    {
        var library = NewLibrary();
        var member = new Member("M-1", "Ueli");
        library.Lend("978-3-257-23820-2", member, new DateOnly(2026, 12, 1));
        var days = new List<int>();
        library.Overdue += (_, args) => days.Add(args.Days);
        Assert.Equal(1, library.CheckOverdue(new DateOnly(2026, 12, 4)));
        Assert.Equal([3], days);
    }
}
