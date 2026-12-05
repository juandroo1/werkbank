import pytest

import client
from retry import retry


class Flaky:
    def __init__(self, failures, error=TimeoutError):
        self.failures = list(failures) if not isinstance(failures, int) else [error("boom")] * failures
        self.calls = []

    def __call__(self, *args, **kwargs):
        self.calls.append((args, kwargs))
        if self.failures:
            raise self.failures.pop(0)
        return "ok"


def test_success_needs_no_retry():
    sleeps = []
    function = Flaky(0)
    assert retry(sleep=sleeps.append)(function)(1, key="v") == "ok"
    assert function.calls == [((1,), {"key": "v"})]
    assert sleeps == []


def test_retries_with_exponential_backoff():
    sleeps = []
    function = Flaky(3)
    assert retry(attempts=4, backoff=0.1, sleep=sleeps.append)(function)() == "ok"
    assert len(function.calls) == 4
    assert sleeps == pytest.approx([0.1, 0.2, 0.4])


def test_last_exception_is_raised_as_it_is_and_no_sleep_after_it():
    sleeps = []
    errors = [TimeoutError("1"), ConnectionError("2"), OSError("3")]
    function = Flaky(list(errors))
    with pytest.raises(OSError) as raised:
        retry(attempts=3, backoff=1, exceptions=(OSError,), sleep=sleeps.append)(function)()
    assert raised.value is errors[2]
    assert sleeps == [1, 2]
    assert len(function.calls) == 3


def test_other_exceptions_are_not_retried():
    sleeps = []
    function = Flaky([KeyError("x")])
    with pytest.raises(KeyError):
        retry(exceptions=(TimeoutError,), sleep=sleeps.append)(function)()
    assert len(function.calls) == 1
    assert sleeps == []


def test_subclasses_count_as_the_listed_exception():
    function = Flaky([ConnectionResetError("reset")])
    assert retry(exceptions=(ConnectionError,), sleep=lambda s: None)(function)() == "ok"


def test_one_attempt_means_no_retry():
    function = Flaky(1)
    with pytest.raises(TimeoutError):
        retry(attempts=1, sleep=lambda s: pytest.fail("must not sleep"))(function)()


@pytest.mark.parametrize("kwargs", [{"attempts": 0}, {"attempts": -1}, {"backoff": -0.1}])
def test_invalid_arguments_fail_when_the_decorator_is_created(kwargs):
    with pytest.raises(ValueError):
        retry(**kwargs)


def test_keeps_name_and_doc():
    @retry()
    def departures():
        """Doc of departures."""

    assert departures.__name__ == "departures"
    assert departures.__doc__ == "Doc of departures."


def test_default_sleep_is_time_sleep(monkeypatch):
    import time

    sleeps = []
    monkeypatch.setattr(time, "sleep", sleeps.append)
    import importlib

    import retry as retry_module

    importlib.reload(retry_module)
    function = Flaky(1)
    assert retry_module.retry()(function)() == "ok"
    assert sleeps == [0.1]


def test_client_retries_transient_errors(monkeypatch):
    import time

    sleeps = []
    monkeypatch.setattr(time, "sleep", sleeps.append)
    import importlib

    import retry as retry_module

    importlib.reload(retry_module)
    importlib.reload(client)
    answers = [client.TransientError("503"), client.TransientError("timeout"), {"departures": [{"line": "6", "time": "12:04"}]}]

    def transport(path):
        answer = answers.pop(0)
        if isinstance(answer, Exception):
            raise answer
        return answer

    assert client.fetch_departures(transport, "8507000") == [{"line": "6", "time": "12:04"}]
    assert sleeps == [0.5, 1.0]


def test_client_does_not_retry_unknown_stops(monkeypatch):
    import time

    monkeypatch.setattr(time, "sleep", lambda s: pytest.fail("must not sleep"))
    import importlib

    import retry as retry_module

    importlib.reload(retry_module)
    importlib.reload(client)
    calls = []

    def transport(path):
        calls.append(path)
        return {"error": "not_found"}

    with pytest.raises(client.NotFound):
        client.fetch_departures(transport, "1")
    assert len(calls) == 1
    assert client.fetch_departures.__name__ == "fetch_departures"
