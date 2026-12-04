# Tests no longer start after moving the VAT code

In the last change, the VAT calculation moved from `shop/models.py` into its own module `shop/pricing.py`. Since
then `pytest` stops while collecting the tests with an `ImportError` (`cannot import name ... from partially
initialized module`).

Make the tests run again. The public interface must stay as it is:

- `from shop.models import Product, OrderLine`
- `from shop.pricing import VAT_RATES, apply_vat, line_total`
- `from shop import Catalog, Product`
- `Product.price_with_vat()` and `OrderLine.total()` keep working.

Each module must be importable on its own, in any order, in a fresh interpreter. Do not merge the modules back into
one file. The existing tests in `tests/` must pass.
