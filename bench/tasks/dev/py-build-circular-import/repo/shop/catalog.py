"""The product catalog of the shop."""

from decimal import Decimal

from shop.models import Product


class Catalog:
    def __init__(self) -> None:
        self._products: dict[str, Product] = {}

    def add(self, product: Product) -> None:
        if product.sku in self._products:
            raise ValueError(f"duplicate SKU: {product.sku}")
        self._products[product.sku] = product

    def find(self, sku: str) -> Product | None:
        return self._products.get(sku)

    def cheaper_than(self, gross: Decimal) -> list[Product]:
        """Products whose gross price is below `gross`, cheapest first."""
        found = [product for product in self._products.values() if product.price_with_vat() < gross]
        return sorted(found, key=lambda product: (product.price_with_vat(), product.sku))
