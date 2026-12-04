using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace Library.Tests;

public class NullabilityTests
{
    private static Library NewLibrary()
    {
        var library = new Library();
        library.Add(new Book { Isbn = "1", Title = "Mein Name sei Gantenbein", Author = new Author { Name = "Max Frisch" } });
        library.Add(new Book { Isbn = "2", Title = "Stiller", Subtitle = "", Author = new Author { Name = "Max Frisch" } });
        library.Add(new Book { Isbn = "3", Title = "Die Physiker", Subtitle = "Eine Komödie", Author = new Author { Name = "Friedrich Dürrenmatt" } });
        return library;
    }

    [Fact]
    public void Unknown_isbn_gives_null()
    {
        Assert.Null(NewLibrary().FindByIsbn("999"));
    }

    [Fact]
    public void Display_title_without_subtitle()
    {
        var library = NewLibrary();
        Assert.Equal("Mein Name sei Gantenbein", library.DisplayTitle(library.FindByIsbn("1") ?? throw new InvalidOperationException()));
        Assert.Equal("Stiller", library.DisplayTitle(library.FindByIsbn("2") ?? throw new InvalidOperationException()));
        Assert.Equal("Die Physiker: Eine Komödie", library.DisplayTitle(library.FindByIsbn("3") ?? throw new InvalidOperationException()));
    }

    [Fact]
    public void Borrower_of_a_book_that_is_not_lent_is_null()
    {
        var library = NewLibrary();
        Assert.Null(library.BorrowerOf("1"));
        Assert.Null(library.BorrowerOf("999"));
    }

    [Fact]
    public void Lending_errors()
    {
        var library = NewLibrary();
        var member = new Member("M-1", "Ruth");
        Assert.Throws<KeyNotFoundException>(() => library.Lend("999", member, new DateOnly(2026, 12, 24)));
        library.Lend("1", member, new DateOnly(2026, 12, 24));
        Assert.Throws<InvalidOperationException>(() => library.Lend("1", member, new DateOnly(2026, 12, 24)));
        library.Return("2");
        library.Return("1");
        Assert.Null(library.BorrowerOf("1"));
    }

    [Fact]
    public void Overdue_without_subscribers()
    {
        var library = NewLibrary();
        library.Lend("3", new Member("M-2", "Hans"), new DateOnly(2026, 11, 30));
        library.Lend("1", new Member("M-3", "Anna"), new DateOnly(2026, 12, 30));
        Assert.Equal(1, library.CheckOverdue(new DateOnly(2026, 12, 4)));
    }

    [Fact]
    public void Book_and_author_require_their_names()
    {
        static bool Required(Type type, string property) =>
            type.GetProperty(property)!.CustomAttributes.Any(a => a.AttributeType.Name == "RequiredMemberAttribute");

        Assert.True(Required(typeof(Book), nameof(Book.Isbn)));
        Assert.True(Required(typeof(Book), nameof(Book.Title)));
        Assert.True(Required(typeof(Book), nameof(Book.Author)));
        Assert.True(Required(typeof(Author), nameof(Author.Name)));
        Assert.False(Required(typeof(Book), nameof(Book.Subtitle)));
    }

    [Fact]
    public void Warnings_are_fixed_not_hidden()
    {
        var root = RepositoryRoot();
        var nullForgiving = new Regex(@"[\w\)\]>]!(?=[\.;,\)\[\]\s]|$)", RegexOptions.Multiline);
        foreach (var file in Directory.EnumerateFiles(Path.Join(root, "src"), "*.cs", SearchOption.AllDirectories))
        {
            var code = File.ReadAllText(file);
            Assert.DoesNotContain("#nullable", code, StringComparison.Ordinal);
            Assert.DoesNotContain("#pragma warning", code, StringComparison.Ordinal);
            Assert.DoesNotContain("SuppressMessage", code, StringComparison.Ordinal);
            var withoutStrings = Regex.Replace(code, "\"(?:[^\"\\\\]|\\\\.)*\"", "\"\"");
            withoutStrings = Regex.Replace(withoutStrings, @"!=", "  ");
            Assert.False(nullForgiving.IsMatch(withoutStrings), $"null-forgiving operator in {file}");
        }

        string[] forbidden = ["NoWarn", "WarningsNotAsErrors", "Nullable", "TreatWarningsAsErrors", "WarningLevel"];
        foreach (var project in Directory.EnumerateFiles(root, "*.*proj", SearchOption.AllDirectories)
                     .Concat(Directory.EnumerateFiles(root, "Directory.Build.targets", SearchOption.AllDirectories)))
        {
            if (project.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") ||
                project.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            {
                continue;
            }

            var names = XDocument.Load(project).Descendants().Select(element => element.Name.LocalName).ToHashSet();
            var found = forbidden.Where(names.Contains).ToList();
            Assert.True(found.Count == 0, $"{project} sets {string.Join(", ", found)}");
        }
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Join(directory.FullName, "Library.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Library.slnx not found");
    }
}
