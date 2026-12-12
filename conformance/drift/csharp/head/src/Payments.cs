namespace Acme.Payments;

/// <summary>Payments.</summary>
public static class Payments
{
    /// <summary>Charges a card.</summary>
    public static void Charge(int amount, string currency) { }

    /// <summary>Refunds a payment, in part when <paramref name="amount"/> is given.</summary>
    public static void Refund(string id, int? amount = null) { }

    /// <summary>Voids a payment.</summary>
    public static void VoidPayment(string id, string reason) { }

    /// <summary>Formats an amount.</summary>
    public static string Format(
        int amount) => amount.ToString();
}

/// <summary>A client. See <see cref="Client.Connect"/> and <see cref="Payments.Legacy"/>.</summary>
public sealed class Client
{
    /// <summary>Connects.</summary>
    public void Connect() { }
}
