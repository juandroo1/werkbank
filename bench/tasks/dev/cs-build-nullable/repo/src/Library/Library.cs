namespace Library;

public sealed class OverdueEventArgs : EventArgs
{
    public OverdueEventArgs(Book book, Member member, int days)
    {
        Book = book;
        Member = member;
        Days = days;
    }

    public Book Book { get; }

    public Member Member { get; }

    public int Days { get; }
}

public sealed class Library
{
    private readonly List<Book> _books = [];
    private readonly Dictionary<string, (Member Member, DateOnly Due)> _loans = [];
    private string _lastError;

    public event EventHandler<OverdueEventArgs> Overdue;

    public string LastError => _lastError;

    public void Add(Book book)
    {
        ArgumentNullException.ThrowIfNull(book);
        _books.Add(book);
    }

    public Book FindByIsbn(string isbn)
    {
        foreach (var book in _books)
        {
            if (book.Isbn == isbn)
            {
                return book;
            }
        }

        return null;
    }

    public string DisplayTitle(Book book)
    {
        return book.Subtitle.Length > 0 ? $"{book.Title}: {book.Subtitle}" : book.Title;
    }

    public void Lend(string isbn, Member member, DateOnly due)
    {
        var book = FindByIsbn(isbn);
        if (book == null)
        {
            _lastError = $"unknown ISBN {isbn}";
            throw new KeyNotFoundException(_lastError);
        }

        if (_loans.ContainsKey(book.Isbn))
        {
            _lastError = $"{book.Title} is already lent";
            throw new InvalidOperationException(_lastError);
        }

        _loans[book.Isbn] = (member, due);
    }

    public void Return(string isbn)
    {
        _loans.Remove(isbn);
    }

    public Member BorrowerOf(string isbn)
    {
        return _loans.TryGetValue(isbn, out var loan) ? loan.Member : null;
    }

    public int CheckOverdue(DateOnly today)
    {
        var count = 0;
        foreach (var (isbn, loan) in _loans)
        {
            if (loan.Due < today)
            {
                count++;
                Overdue(this, new OverdueEventArgs(FindByIsbn(isbn), loan.Member, today.DayNumber - loan.Due.DayNumber));
            }
        }

        return count;
    }

    public string ContactOf(string isbn)
    {
        var member = BorrowerOf(isbn);
        return member.Email.Trim().ToLowerInvariant();
    }
}
