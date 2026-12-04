Searches file contents in the workspace with a regular expression and returns the matching lines as "<file>:<line>: <text>", with the file relative to the workspace root.

- regex: .NET regular expression, case-sensitive; start it with (?i) to ignore case. Lookarounds and backreferences are not supported.
- path: optional file or directory to search; default is the workspace root.
- glob: optional filter for file paths relative to path, e.g. "**/*.py".
- Files ignored by .gitignore, the .git directory, binary files and files over 10 MB are skipped. Links are not followed.
- At most 200 matches; lines longer than 500 characters are cut.
