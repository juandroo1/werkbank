from decimal import Decimal

import pytest

from payroll import Payslip, payslip


def test_round_salary():
    assert payslip(Decimal("65000"), 100) == Payslip(Decimal("5000.00"), Decimal("265.00"), Decimal("55.00"), Decimal("4680.00"))


def test_salary_with_rappen():
    # Checked by the fiduciary.
    assert payslip(Decimal("60407"), 100) == Payslip(
        Decimal("4646.70"), Decimal("246.30"), Decimal("51.10"), Decimal("4349.30")
    )


def test_pensum_out_of_range():
    with pytest.raises(ValueError):
        payslip(Decimal("65000"), 5)
