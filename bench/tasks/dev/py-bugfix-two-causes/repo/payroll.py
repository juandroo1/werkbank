"""Monthly payslips for the employees of the club office.

The club pays 13 salaries a year. Per payslip:

- gross: full-time annual salary × pensum / 100 / 13
- AHV/IV/EO: 5.3 % of the gross salary
- ALV: 1.1 % of the gross salary, but at most of 148'200 / 13 = 11'400 per payslip
- net: gross minus AHV/IV/EO minus ALV

Every amount is rounded to 5 Rappen, halves up (2.025 → 2.05).
"""

from dataclasses import dataclass
from decimal import ROUND_HALF_EVEN, Decimal

AHV_RATE = Decimal("0.053")
ALV_RATE = Decimal("0.011")
ALV_CAP_YEAR = Decimal("148200")
SALARIES_PER_YEAR = 13


@dataclass(frozen=True)
class Payslip:
    gross: Decimal
    ahv: Decimal
    alv: Decimal
    net: Decimal


def round_05(amount: Decimal) -> Decimal:
    """Rounds to 5 Rappen."""
    return ((amount * 20).quantize(Decimal(1), rounding=ROUND_HALF_EVEN) / 20).quantize(Decimal("0.01"))


def payslip(full_time_annual: Decimal, pensum: int) -> Payslip:
    """Payslip for one month; pensum in percent, 10 to 100."""
    if not 10 <= pensum <= 100:
        raise ValueError(f"pensum must be 10-100, not {pensum}")
    share = Decimal(pensum) / 100
    exact = full_time_annual * share / SALARIES_PER_YEAR
    gross = round_05(exact)
    # Deductions from the exact salary, so that rounding errors of the gross salary do not add up.
    ahv = round_05(exact * AHV_RATE)
    insured = min(full_time_annual / SALARIES_PER_YEAR, ALV_CAP_YEAR / SALARIES_PER_YEAR) * share
    alv = round_05(insured * ALV_RATE)
    return Payslip(gross, ahv, alv, gross - ahv - alv)
