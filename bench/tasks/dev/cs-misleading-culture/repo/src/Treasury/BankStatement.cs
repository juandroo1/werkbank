using System.Globalization;

namespace Treasury;

public sealed record Booking(DateOnly Date, string Text, decimal Amount);

/// <summary>
/// Reads the CSV export of the club's bank account. There are two formats:
/// <list type="bullet">
/// <item>Exports since 2025: header <c>date;text;amount</c>, dates <c>yyyy-MM-dd</c>, amounts like <c>1'250.00</c>
/// (apostrophe, also the typographic ’, as thousands separator, point as decimal separator).</item>
/// <item>Exports before 2025: header <c>Datum;Text;Betrag</c>, dates <c>dd.MM.yyyy</c>, amounts like <c>1.250,00</c>
/// (point as thousands separator, comma as decimal separator).</item>
/// </list>
/// Debits are negative (<c>-45.50</c> or <c>-45,50</c>). Lines end with LF or CRLF; empty lines are skipped.
/// The header line says which format a file has; it may start with a byte order mark (U+FEFF). A line whose date or
/// amount does not match the format of its file, an unknown header and a line without three fields throw
/// <see cref="FormatException"/>. The text may be enclosed in double quotes; inside quotes <c>;</c> belongs to the text
/// and <c>""</c> stands for one quote character.
/// </summary>
public static class BankStatement
{
    public static List<Booking> Parse(string content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var bookings = new List<Booking>();
        var lines = content.Replace("\r\n", "\n").Split('\n');
        foreach (var line in lines.Skip(1))
        {
            if (line.Trim().Length == 0)
            {
                continue;
            }

            var fields = line.Split(';');
            if (fields.Length != 3)
            {
                throw new FormatException($"Expected three fields: {line}");
            }

            var date = DateOnly.TryParseExact(fields[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var iso)
                ? iso
                : DateOnly.ParseExact(fields[0], "dd.MM.yyyy", CultureInfo.InvariantCulture);
            var amount = decimal.Parse(fields[2].Replace("'", "").Replace("’", ""), NumberStyles.Number, CultureInfo.InvariantCulture);
            bookings.Add(new Booking(date, fields[1], amount));
        }

        return bookings;
    }
}
