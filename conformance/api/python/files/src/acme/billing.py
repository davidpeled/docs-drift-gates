"""Billing."""

from __future__ import annotations

__all__ = ["Client", "add", "subtract", "undocumented", "numpy_style", "sphinx_style", "Status"]


class Client:
    """A billing client.

    Args:
        endpoint: Where the API lives.
    """

    def __init__(self, endpoint: str) -> None:
        self.endpoint = endpoint

    @property
    def timeout(self) -> int:
        return 30

    def send(self, id: str, retries: int) -> None:
        """Send an invoice.

        Args:
            invoice_id: The invoice.
            retries (int): How often to retry.
        """

    def _secret(self) -> None:
        pass

    @staticmethod
    def parse(text: str) -> int:
        """Parse a number.

        Args:
            text: The text.
        """
        return int(text)


def add(a: int, b: int) -> int:
    """Add two numbers.

    Args:
        a: The first.
    """
    return a + b


def subtract(a: int, b: int) -> int:
    """Subtract, documenting no parameters, which is allowed by default."""
    return a - b


def undocumented() -> None:
    pass


def numpy_style(x: int, *args: int, **kwargs: int) -> int:
    """NumPy style.

    Parameters
    ----------
    x : int
        The value.
    *args
        More values.
    y : int
        Not a parameter.

    Returns
    -------
    int
        The result.
    """
    return x


def sphinx_style(a: int, b: int) -> int:
    """Sphinx style.

    :param a: The first.
    :param int c: Not a parameter.
    """
    return a


class Status:
    pass


def not_exported() -> None:
    pass
