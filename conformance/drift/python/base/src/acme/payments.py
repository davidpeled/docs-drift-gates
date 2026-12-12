"""Payments."""


def charge(amount: int) -> None:
    """Charge a card."""


def refund(payment_id: str) -> None:
    """Refund a payment."""


def void_payment(payment_id: str) -> None:
    """Void a payment."""


def format_amount(amount: int) -> str:
    """Format an amount."""
    return str(amount)


def legacy() -> None:
    """Removed in this change."""


class Client:
    """A client."""

    def connect(self) -> None:
        """Connect."""
