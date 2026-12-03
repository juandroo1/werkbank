Lists files in the workspace whose path matches a glob pattern, sorted by path.

- pattern: glob relative to path, e.g. "**/*.cs", "src/*.ts" or "*.md". "*" matches within one directory, "**" across directories.
- path: optional directory to list; default is the workspace root.
- Paths in the result are relative to the workspace root.
- Files ignored by .gitignore and the .git directory are left out. Links are listed but not followed.
- At most 500 results.
