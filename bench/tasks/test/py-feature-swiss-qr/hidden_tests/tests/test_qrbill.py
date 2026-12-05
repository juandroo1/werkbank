from decimal import Decimal

import pytest

from qrbill import creditor_reference, format_amount, is_valid_creditor_reference, is_valid_qr_reference, qr_reference


@pytest.mark.parametrize(
    ("payload", "expected"),
    [
        ("21000000000313947143000901", "21 00000 00003 13947 14300 09017"),
        ("1", "00 00000 00000 00000 00000 00011"),
        ("0", "00 00000 00000 00000 00000 00000"),
        ("313947143000901", "00 00000 00003 13947 14300 09018"),
        ("9999999999", "00 00000 00000 00009 99999 99992"),
        ("12345678901234567890123456", "12 34567 89012 34567 89012 34567"),
        (" 12 345 ", "00 00000 00000 00000 00001 23457"),
    ],
)
def test_qr_reference(payload, expected):
    assert qr_reference(payload) == expected


@pytest.mark.parametrize("payload", ["", "   ", "123456789012345678901234567", "12a45", "12-45"])
def test_invalid_qr_payload(payload):
    with pytest.raises(ValueError):
        qr_reference(payload)


@pytest.mark.parametrize(
    ("text", "valid"),
    [
        ("21 00000 00003 13947 14300 09017", True),
        ("210000000003139471430009017", True),
        ("21 00000 00003 13947 14300 09016", False),
        ("12 00000 00003 13947 14300 09017", False),
        ("21000000000313947143000901", False),
        ("2100000000031394714300090170", False),
        ("21 00000 00003 13947 14300 0901x", False),
        ("", False),
    ],
)
def test_is_valid_qr_reference(text, valid):
    assert is_valid_qr_reference(text) is valid


@pytest.mark.parametrize(
    ("payload", "expected"),
    [
        ("539007547034", "RF18 5390 0754 7034"),
        ("1", "RF74 1"),
        ("H", "RF30 H"),
        ("00001", "RF74 0000 1"),
        ("rechnung 2027", "RF66 RECH NUNG 2027"),
        ("ABCDEFGHIJKLMNOPQRSTU", "RF95 ABCD EFGH IJKL MNOP QRST U"),
    ],
)
def test_creditor_reference(payload, expected):
    assert creditor_reference(payload) == expected


@pytest.mark.parametrize("payload", ["", "ABCDEFGHIJKLMNOPQRSTUV", "Ä1", "AB-12", "AB_12"])
def test_invalid_creditor_payload(payload):
    with pytest.raises(ValueError):
        creditor_reference(payload)


@pytest.mark.parametrize(
    ("text", "valid"),
    [
        ("RF18 5390 0754 7034", True),
        ("rf18539007547034", True),
        ("RF18 5390 0754 7035", False),
        ("RF81 5390 0754 7034", False),
        ("RF66 RECH NUNG 2027", True),
        ("RF66 RECH NUNG 2028", False),
        ("RF74 1", True),
        ("RF74", False),
        ("RX18 5390 0754 7034", False),
        ("RF1A 5390 0754 7034", False),
        ("RF95 ABCD EFGH IJKL MNOP QRST UV", False),
        ("", False),
    ],
)
def test_is_valid_creditor_reference(text, valid):
    assert is_valid_creditor_reference(text) is valid


def test_every_creditor_reference_is_valid():
    for payload in ["X", "123", "CLUB2027MEMBER004711", "zz9", "Q" * 21]:
        assert is_valid_creditor_reference(creditor_reference(payload))


@pytest.mark.parametrize(
    ("amount", "expected"),
    [
        ("1949.75", "1 949.75"),
        ("380", "380.00"),
        ("380.5", "380.50"),
        ("0.01", "0.01"),
        ("999.99", "999.99"),
        ("1000", "1 000.00"),
        ("1000000", "1 000 000.00"),
        ("999999999.99", "999 999 999.99"),
    ],
)
def test_format_amount(amount, expected):
    assert format_amount(Decimal(amount)) == expected


@pytest.mark.parametrize("amount", ["0", "-5", "0.005", "12.345", "1000000000", "NaN", "Infinity"])
def test_invalid_amount(amount):
    with pytest.raises(ValueError):
        format_amount(Decimal(amount))
