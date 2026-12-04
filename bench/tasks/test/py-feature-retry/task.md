# Retry for the timetable client

The timetable API sometimes answers with a timeout or a 503 for a moment. `client.py` should try again instead of
failing at once. Please write a decorator `retry` in a new module `retry.py` and use it in `client.py` for
`fetch_departures`.

```python
def retry(attempts: int = 3, backoff: float = 0.1, exceptions: tuple[type[BaseException], ...] = (Exception,),
          sleep: Callable[[float], None] = time.sleep)
```

Rules:

- The decorated function is called at most `attempts` times. `attempts` below 1 raises a `ValueError` when the
  decorator is created, as does a negative `backoff`.
- Only exceptions that are instances of one of `exceptions` lead to another attempt. Any other exception is raised
  at once.
- Before attempt n (n ≥ 2) the decorator calls `sleep(backoff * 2 ** (n - 2))`: 0.1, 0.2, 0.4, … for the defaults.
  There is no sleep before the first attempt and none after the last one.
- If the last attempt fails, its exception is raised as it is (the same object).
- The return value of a successful attempt is returned. Arguments are passed on unchanged.
- The decorated function keeps its `__name__` and `__doc__`.

In `client.py`, `fetch_departures` retries 3 times on `TransientError` with a backoff of 0.5 seconds. The existing
tests in `tests/` must keep passing.
