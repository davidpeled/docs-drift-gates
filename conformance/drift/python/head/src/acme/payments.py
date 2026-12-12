"""Payments."""


def charge(amount: int, currency: str) -> None:
    """Charge a card."""


def refund(payment_id: str, amount: int | None = None) -> None:
    """Refund a payment, in part when ``amount`` is given."""


def void_payment(payment_id: str, reason: str) -> None:
    """Void a payment."""


def format_amount(
    amount: int,
) -> str:
    """Format an amount."""
    return str(amount)


class Client:
    """A client. See :meth:`acme.payments.Client.connect` and :func:`acme.payments.legacy`."""

    def connect(self) -> None:
        """Connect."""
