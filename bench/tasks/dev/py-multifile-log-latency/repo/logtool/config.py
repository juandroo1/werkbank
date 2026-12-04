"""Defaults of the reports."""

# Requests to these paths say nothing about the API and are left out unless --all is given.
IGNORED_PREFIXES = (
    "/health",
    "/metrics",
    "/favicon.ico",
    "/static/",
    "/robots.txt",
)

# Methods that the report knows; anything else is counted as OTHER.
KNOWN_METHODS = ("GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS")

# Default number of rows in the report.
DEFAULT_TOP = 20
