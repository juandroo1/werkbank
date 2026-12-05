# Unified diffs for change notes

`ChangeNote` mails the web team what changed on a page of the club website. It needs `Differ.Unified` in
`src/TextDiff/Differ.cs`, which is not implemented yet. Implement it; keep the signature.

```csharp
public static string Unified(string oldText, string newText, string oldName = "a", string newName = "b", int context = 3)
```

- **Lines:** a text is split at `\n`. A `\n` at the very end ends the last line and does not start another one, so
  `"a\nb\n"` and `"a\nb"` both have the lines `a` and `b`; `""` has no lines. Other characters, also `\r`, belong to the
  line.
- **No differences:** if both texts are equal, the result is `""`.
- **Header:** otherwise the result starts with `--- {oldName}\n+++ {newName}\n`, followed by the hunks.
- **Minimal:** the diff removes and adds as few lines as possible: the number of `-` and `+` lines together is
  (old lines + new lines − 2 × the length of a longest common subsequence of the lines). If several minimal diffs exist,
  any of them is fine.
- **Lines in a hunk:** unchanged lines start with a space, removed lines with `-`, added lines with `+`, each followed by
  `\n`. Where lines are replaced, all `-` lines of that place come before its `+` lines.
- **Context:** every hunk shows up to `context` unchanged lines before its first and after its last change. If two
  changes are separated by at most 2 × `context` unchanged lines, they are in the same hunk; otherwise in separate
  hunks. `context` is 0 or more; a negative value throws `ArgumentOutOfRangeException`.
- **Hunk header:** `@@ -{start},{count} +{start},{count} @@` for the old and the new side. Start is the number (from 1)
  of the first line of the hunk on that side; a count of 1 is written without the comma and count (`@@ -3 +3,2 @@`);
  for a count of 0, start is the number of the line before the hunk (0 at the beginning of the text).
- **Missing final newline:** if the last line of a text has no `\n` at the end and appears in a hunk (as an unchanged
  line or on its side as `-` or `+`), the line `\ No newline at end of file\n` follows directly after it. If only this
  newline differs, the last line is shown as removed and added.

The tests in `tests/` must pass.
