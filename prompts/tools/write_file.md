Writes a whole file in the workspace: creates a new file or replaces an existing one completely. Missing directories are created.

- path: the file to write; relative to the workspace root, absolute inside the workspace or /workspace/....
- content: the complete new content of the file.
[if edit_file] - An existing file can only be replaced after it was read with read_file in this session and has not changed since. For small changes to an existing file, prefer edit_file.
[if !edit_file] - An existing file can only be replaced after it was read with read_file in this session and has not changed since.
- When an existing file is replaced, its line endings (LF or CRLF) and byte order mark are kept. Files in .git/ and .werkbank/ cannot be written.
