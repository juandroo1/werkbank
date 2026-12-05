# Flaky report tests and wrong numbers in the annual report

The tests in `tests/test_report.py` fail on CI from time to time; locally they sometimes pass when run one by one. The
comment in `report.py` suspects `date.today()` around New Year. Please make the tests reliable.

The office also reports problems with the app, which runs as one long-lived process:

- Members show tags that belong to other members, e.g. `since-2019` on someone who joined in 2023.
- After a member is added or leaves, the active member counts in the report stay the same until the app is restarted.
- After the treasurer printed one report in euro (`annual_report(..., currency="EUR")`), later reports also show EUR.
- The tag statistics (`by_tag`) do not change when members are added.
- The office keeps former members in a second `Registry`; sometimes current members show up there as well.

Fix the cause of all of this. Keep the interfaces of `Registry`, `active_count`, `by_tag` and `annual_report` and the
format of the report. The tests in `tests/` must pass, also when they run in any order or several times in the same
process.
