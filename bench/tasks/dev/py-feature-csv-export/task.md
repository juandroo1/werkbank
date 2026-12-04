# Export contacts as CSV

The address book needs an export that spreadsheet programs can open. Add a module `export.py` with

    export_csv(contacts: list[Contact]) -> str

`Contact` is the class in `contacts.py`.

Requirements:

- The first line is the header `name,email,phone,note`; then one line per contact, in that column order.
- Contacts are sorted by name, ignoring upper and lower case.
- Missing values (`None`) are empty fields.
- Fields follow RFC 4180: a field that contains a comma, a double quote, a line break, or leading or trailing spaces
  is enclosed in double quotes, and double quotes inside it are doubled. Other fields are not quoted.
- Every line, including the last one, ends with `\r\n`. A line break inside a note is kept as it is.
- An empty list gives just the header line.
