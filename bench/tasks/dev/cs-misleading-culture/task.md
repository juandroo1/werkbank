# The 2024 figures do not match the bank

For the general assembly the treasurer imported last year's bank statement (`samples/statement-2024.csv`, an older
export) and got figures that do not match the bank. The test `Statement_2024` in `tests/` shows the problem. She
suspects the banker's rounding in `FeeSummary.AverageFee` (see the FIXME there) and would like it changed to rounding
half up.

Find the actual cause and fix it so that both export formats described in `BankStatement` are read correctly. The
behaviour that `FeeSummary` documents stays as it is. Keep the public interfaces. The tests in `tests/` must keep
passing.
