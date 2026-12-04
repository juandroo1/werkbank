from contacts import Contact
from export import export_csv

HEADER = "name,email,phone,note\r\n"


def test_empty_list_gives_the_header():
    assert export_csv([]) == HEADER


def test_plain_fields_are_not_quoted():
    contacts = [Contact("Anna Muster", "anna@example.ch", "+41 31 123 45 67", "met at BEA")]
    assert export_csv(contacts) == HEADER + "Anna Muster,anna@example.ch,+41 31 123 45 67,met at BEA\r\n"


def test_missing_values_are_empty():
    assert export_csv([Contact("Beat")]) == HEADER + "Beat,,,\r\n"


def test_sorted_by_name_ignoring_case():
    contacts = [Contact("bruno"), Contact("Anna"), Contact("Claire")]
    assert export_csv(contacts) == HEADER + "Anna,,,\r\nbruno,,,\r\nClaire,,,\r\n"


def test_comma_and_quotes_are_quoted():
    contacts = [Contact("Muster, Anna", note='says "hi"')]
    assert export_csv(contacts) == HEADER + '"Muster, Anna",,,"says ""hi"""\r\n'


def test_line_break_in_note_is_kept_in_quotes():
    contacts = [Contact("Anna", note="line one\nline two")]
    assert export_csv(contacts) == HEADER + 'Anna,,,"line one\nline two"\r\n'


def test_leading_and_trailing_spaces_are_quoted():
    contacts = [Contact("Anna", note=" padded ")]
    assert export_csv(contacts) == HEADER + 'Anna,,," padded "\r\n'
