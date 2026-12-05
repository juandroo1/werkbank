import pytest

from iban import format_iban, is_valid_iban


def test_valid_iban():
    assert is_valid_iban("CH9300762011623852957")


def test_wrong_check_digits():
    assert not is_valid_iban("CH9400762011623852957")


def test_wrong_length():
    assert not is_valid_iban("CH930076201162385295")


def test_other_country():
    assert not is_valid_iban("DE89370400440532013000")


def test_format_groups_of_four():
    assert format_iban("CH9300762011623852957") == "CH93 0076 2011 6238 5295 7"


def test_format_rejects_invalid():
    with pytest.raises(ValueError):
        format_iban("CH9400762011623852957")
