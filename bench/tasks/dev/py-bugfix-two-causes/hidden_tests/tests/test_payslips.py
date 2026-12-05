from decimal import Decimal

import pytest

from payroll import Payslip, payslip, round_05


@pytest.mark.parametrize(
    ("annual", "pensum", "expected"),
    [
        ("78000", 100, ("6000.00", "318.00", "66.00", "5616.00")),
        ("62627", 100, ("4817.45", "255.30", "53.00", "4509.15")),
        ("60148", 80, ("3701.40", "196.15", "40.70", "3464.55")),
        ("61110", 60, ("2820.45", "149.50", "31.00", "2639.95")),
        ("63737", 50, ("2451.40", "129.90", "26.95", "2294.55")),
        ("150000", 100, ("11538.45", "611.55", "125.40", "10801.50")),
        ("260000", 100, ("20000.00", "1060.00", "125.40", "18814.60")),
    ],
)
def test_payslips_checked_by_the_fiduciary(annual, pensum, expected):
    assert payslip(Decimal(annual), pensum) == Payslip(*map(Decimal, expected))


@pytest.mark.parametrize(
    ("annual", "pensum", "alv"),
    [
        ("260000", 60, "125.40"),
        ("200000", 50, "84.60"),
        ("180000", 70, "106.60"),
        ("160000", 40, "54.15"),
    ],
)
def test_alv_of_part_time_employees_with_a_high_salary(annual, pensum, alv):
    slip = payslip(Decimal(annual), pensum)
    assert slip.alv == Decimal(alv)
    assert slip.net == slip.gross - slip.ahv - slip.alv


@pytest.mark.parametrize(
    ("amount", "expected"),
    [("2.025", "2.05"), ("2.075", "2.10"), ("128.525", "128.55"), ("2.024", "2.00"), ("2.0751", "2.10"), ("0", "0.00")],
)
def test_rounding_to_5_rappen(amount, expected):
    assert round_05(Decimal(amount)) == Decimal(expected)


@pytest.mark.parametrize(("annual", "pensum"), [("31525", 100), ("41031", 80), ("63050", 50)])
def test_halves_are_rounded_up(annual, pensum):
    slip = payslip(Decimal(annual), pensum)
    exact_ahv = slip.gross * Decimal("0.053")
    assert (exact_ahv * 20) % 1 == Decimal("0.5")
    assert slip.ahv == (exact_ahv * 20).quantize(Decimal(1), rounding="ROUND_HALF_UP") / 20


def test_deductions_follow_the_payslip():
    for annual in range(60000, 200000, 1777):
        for pensum in (100, 90, 75, 60, 40, 20):
            slip = payslip(Decimal(annual), pensum)
            assert slip.ahv == (slip.gross * Decimal("0.053") * 20).quantize(Decimal(1), rounding="ROUND_HALF_UP") / 20
            insured = min(slip.gross, Decimal("11400"))
            assert slip.alv == (insured * Decimal("0.011") * 20).quantize(Decimal(1), rounding="ROUND_HALF_UP") / 20
            assert slip.net == slip.gross - slip.ahv - slip.alv
