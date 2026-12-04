import pytest

from iban import format_iban, is_valid_iban


@pytest.mark.parametrize(
    "raw",
    [
        "CH93 0076 2011 6238 5295 7",
        "ch9300762011623852957",
        "  CH56 0483 5012 3456 7800 9  ",
        "ch27\t8080 8000 0123 4567 a",
        "CH53 0076 2011 6238 5295 x",
        "CH15\u00a00900\u00a00000\u00a03000\u00a01234\u00a00",
    ],
)
def test_spaces_and_case_are_ignored(raw):
    assert is_valid_iban(raw)


@pytest.mark.parametrize(
    "raw",
    [
        "CH93-0076-2011-6238-5295-7",
        "CH93.0076.2011.6238.5295.7",
        "CH94 0076 2011 6238 5295 7",
        "DE89 3704 0044 0532 0130 00",
        "CH93 0076 2011 6238 5295",
        "",
        "   ",
        "CH93 0076 2011 6238 5295 ７",
    ],
)
def test_invalid_input_stays_invalid(raw):
    assert not is_valid_iban(raw)


def test_format_normalizes_the_input():
    assert format_iban("ch27 8080 8000 0123 4567 a") == "CH27 8080 8000 0123 4567 A"
    assert format_iban(" CH9300762011623852957 ") == "CH93 0076 2011 6238 5295 7"


def test_format_rejects_other_characters():
    with pytest.raises(ValueError):
        format_iban("CH93-0076-2011-6238-5295-7")
