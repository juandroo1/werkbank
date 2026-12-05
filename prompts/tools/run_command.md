Runs a shell command (sh -c) in the sandbox container of this session and returns its exit code and output (stdout and stderr together).

- The workspace is mounted at /workspace, which is the working directory. Changes there are visible to the file tools.
- There is no network unless the user allowed it for this session, so downloads and package installs fail. Outside /workspace everything is temporary: /tmp and the home directory are small and files there cannot be executed.
- timeout_s: optional, 1 to 600 seconds, default 120. After the timeout all processes of the command are stopped, background processes included.
- Output over 30000 characters is cut in the middle; the beginning and the end are kept. Prefer commands with short output, for example one test project instead of all, or piped through tail.
- Every call starts a new shell: cd and variables do not carry over. Background processes with redirected output keep running until a command times out or the session ends.
[if edit_file] - For files use read_file, list_files, search, edit_file and write_file instead of cat, ls, grep or sed.
[if !edit_file] - For files use read_file, list_files, search and write_file instead of cat, ls, grep or sed.
