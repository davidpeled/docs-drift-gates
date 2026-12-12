namespace Acme.Payments;

/// <summary>Payments.</summary>
public static class Payments
{
    /// <summary>Charges a card.</summary>
    public static void Charge(int amount) { }

    /// <summary>Refunds a payment.</summary>
    public static void Refund(string id) { }

    /// <summary>Voids a payment.</summary>
    public static void VoidPayment(string id) { }

    /// <summary>Formats an amount.</summary>
    public static string Format(int amount) => amount.ToString();

    /// <summary>Removed in this change.</summary>
    public static void Legacy() { }
}

/// <summary>A client.</summary>
public sealed class Client
{
    /// <summary>Connects.</summary>
    public void Connect() { }
}
