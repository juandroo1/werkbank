"""A small shop: products, VAT and a catalog."""

from shop.catalog import Catalog
from shop.models import OrderLine, Product

__all__ = ["Catalog", "OrderLine", "Product"]
