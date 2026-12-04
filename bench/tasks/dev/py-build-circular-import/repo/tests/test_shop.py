from decimal import Decimal

import pytest

from shop import Catalog, Product
from shop.models import OrderLine
from shop.pricing import apply_vat


def test_standard_rate():
    assert apply_vat(Decimal("100.00"), "standard") == Decimal("108.10")


def test_reduced_rate_rounds_to_5_rappen():
    assert apply_vat(Decimal("4.50"), "reduced") == Decimal("4.60")


def test_unknown_category():
    with pytest.raises(ValueError):
        apply_vat(Decimal("1"), "luxury")


def test_order_line_total():
    bread = Product("B-1", "Bread", Decimal("4.50"), "reduced")
    assert OrderLine(bread, 3).total() == Decimal("13.80")


def test_catalog_cheaper_than():
    catalog = Catalog()
    catalog.add(Product("M-1", "Mug", Decimal("12.00")))
    catalog.add(Product("B-1", "Bread", Decimal("4.50"), "reduced"))
    catalog.add(Product("T-1", "T-shirt", Decimal("25.00")))
    assert [product.sku for product in catalog.cheaper_than(Decimal("20"))] == ["B-1", "M-1"]
