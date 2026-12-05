"""Annual report for the general assembly."""

from datetime import date

from members import Registry
from stats import active_count, by_tag

DEFAULTS = {"currency": "CHF", "fee": 80}


def annual_report(registry: Registry, years: range, **options) -> str:
    """Text report: active members per year, tags and the expected fees for the current year."""
    settings = DEFAULTS
    settings.update(options)
    # FIXME: the report tests are flaky on CI. Probably date.today(): CI runs at night (UTC) and the year can differ
    # from the one the tests expect around New Year.
    current = date.today().year
    lines = ["Active members"]
    lines += [f"  {year}: {active_count(registry, year)}" for year in years]
    lines.append("Tags")
    lines += [f"  {tag}: {count}" for tag, count in by_tag(registry).items()]
    year = years[-1] if current not in years else current
    fees = active_count(registry, year) * settings["fee"]
    lines.append(f"Fees {year}: {settings['currency']} {fees}")
    return "\n".join(lines) + "\n"
