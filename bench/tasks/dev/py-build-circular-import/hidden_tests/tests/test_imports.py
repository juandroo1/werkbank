import subprocess
import sys
from decimal import Decimal
from pathlib import Path

import pytest

ROOT = Path(__file__).resolve().parent.parent


@pytest.mark.parametrize(
    "statement",
    [
        "import shop.pricing",
        "import shop.models",
        "import shop.catalog",
        "from shop.pricing import VAT_RATES, apply_vat, line_total",
        "from shop.models import Product, OrderLine",
        "from shop import Catalog, Product",
    ],
)
def test_each_module_imports_first_in_a_fresh_interpreter(statement):
    result = subprocess.run([sys.executable, "-c", statement], cwd=ROOT, capture_output=True, text=True, timeout=60)
    assert result.returncode == 0, result.stderr


def test_line_total_of_a_product_from_models():
    from shop.models import OrderLine, Product
    from shop.pricing import line_total

    mug = Product("M-1", "Mug", Decimal("12.00"))
    assert line_total(OrderLine(mug, 2)) == Decimal("25.90")


def test_line_total_rejects_other_products():
    from shop.models import OrderLine
    from shop.pricing import line_total

    class NotAProduct:
        def price_with_vat(self):
            return Decimal("1")

    with pytest.raises(TypeError):
        line_total(OrderLine(NotAProduct(), 1))


def test_price_with_vat_uses_the_rates_of_pricing():
    from shop.models import Product
    from shop.pricing import VAT_RATES

    assert set(VAT_RATES) == {"standard", "reduced", "accommodation", "exempt"}
    assert Product("H-1", "Hotel night", Decimal("150.00"), "accommodation").price_with_vat() == Decimal("155.70")
    assert Product("X-1", "Course", Decimal("80.00"), "exempt").price_with_vat() == Decimal("80.00")


def test_the_modules_stay_separate():
    import shop.models
    import shop.pricing

    assert "VAT_RATES" not in vars(shop.models)
    assert Path(shop.pricing.__file__).name == "pricing.py"
