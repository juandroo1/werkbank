Replaces an exact piece of text in a file of the workspace and returns the change as a unified diff.

- path: the file to change; relative to the workspace root, absolute inside the workspace or /workspace/....
- old_text: the text to replace, exactly as in the file, including whitespace and indentation, without the line numbers that read_file shows. It must occur exactly once unless replace_all is true; include enough surrounding lines to make it unique.
- new_text: the replacement; empty to delete old_text.
- replace_all: optional; true replaces every occurrence of old_text.
- The file must have been read with read_file in this session (or written by write_file or edit_file) and must not have changed since. After run_command changed it, read it again.
- Line endings (LF or CRLF) and the encoding of the file are kept. Files in .git/ and .werkbank/ cannot be changed.
