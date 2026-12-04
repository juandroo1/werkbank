import pytest

from contacts import Contact, parse_contacts


def test_parses_blocks():
    text = "name: Anna Muster\nemail: anna@example.ch\n\nname: Beat Beispiel\nphone: +41 31 123 45 67\n"
    assert parse_contacts(text) == [
        Contact("Anna Muster", email="anna@example.ch"),
        Contact("Beat Beispiel", phone="+41 31 123 45 67"),
    ]


def test_empty_text_has_no_contacts():
    assert parse_contacts("  \n") == []


def test_contact_without_name_is_an_error():
    with pytest.raises(ValueError):
        parse_contacts("email: x@example.ch")
