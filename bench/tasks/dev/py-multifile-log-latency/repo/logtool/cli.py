"""Command line: `python -m logtool access.log [more.log ...] [options]`."""

import argparse
import sys
from typing import Sequence

from logtool import filters
from logtool.aggregate import per_endpoint
from logtool.config import DEFAULT_TOP
from logtool.parser import parse_lines
from logtool.report import SORT_KEYS, render, sort_stats
from logtool.timeutil import parse_since


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(prog="logtool", description="Requests and errors per endpoint.")
    parser.add_argument("files", nargs="+", help="access log files")
    parser.add_argument("--sort", choices=SORT_KEYS, default="requests")
    parser.add_argument("--top", type=int, default=DEFAULT_TOP, help="number of rows (0: all)")
    parser.add_argument("--since", help="only requests from this time on, ISO 8601 with offset")
    parser.add_argument("--status", help="only this status class (5xx) or code (404)")
    parser.add_argument("--method", help="only this HTTP method")
    parser.add_argument("--all", action="store_true", help="include health checks, metrics and static files")
    return parser


def main(argv: Sequence[str] | None = None, out=None) -> int:
    out = out or sys.stdout
    args = build_parser().parse_args(argv)
    lines: list[str] = []
    for name in args.files:
        with open(name, encoding="utf-8", errors="replace") as file:
            lines.extend(file)
    result = parse_lines(lines)
    requests = iter(result.requests)
    if not args.all:
        requests = filters.without_noise(requests)
    if args.since:
        requests = filters.since(requests, parse_since(args.since))
    if args.status:
        requests = filters.with_status(requests, args.status)
    if args.method:
        requests = filters.with_method(requests, args.method)
    stats = sort_stats(per_endpoint(requests), args.sort)
    if args.top > 0:
        stats = stats[: args.top]
    out.write(render(stats, result.skipped))
    return 0
