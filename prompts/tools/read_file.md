Reads a text file from the workspace and returns it with line numbers ("<number>\t<line>").

- path: relative to the workspace root; absolute paths inside the workspace and /workspace/... also work.
- start_line, end_line: optional, 1-based and inclusive. Without them the file is read from the start.
- At most 2000 lines and 100000 characters per call; lines longer than 2000 characters are cut. The result says when something was left out and how to read more.
- Binary files are not shown.

[if edit_file] Read a file before you change it: edit_file and write_file only change files you have read in this session.
[if !edit_file] Read a file before you change it: write_file only replaces files you have read in this session.
