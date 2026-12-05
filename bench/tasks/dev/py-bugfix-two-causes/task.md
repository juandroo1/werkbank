# Payslips do not match the fiduciary's calculation

The fiduciary checked our payslips and found differences:

- Some payslips are off by 5 Rappen in the deductions and the net salary. `tests/test_payroll.py` contains one of her
  examples, and it fails.
- For some part-time employees the ALV deduction is far too low. She did not send details.

The rules for payslips are in the docstring of `payroll.py`; they are correct. Fix `payroll.py` so that every payslip
follows them. Keep the interface `payslip(full_time_annual: Decimal, pensum: int) -> Payslip`. The tests in `tests/` must
keep passing.
