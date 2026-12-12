namespace Acme.Billing;

/// <summary>A billing client.</summary>
/// <param name="endpoint">Where the API lives.</param>
public sealed class Client(string endpoint)
{
    /// <summary>The API endpoint.</summary>
    public string Endpoint { get; } = endpoint;

    public int Timeout { get; set; } = 30;

    /// <summary>Sends an invoice.</summary>
    /// <param name="invoiceId">The invoice.</param>
    /// <param name="retries">How often to retry.</param>
    public void Send(string id, int retries) { }

    internal void Debug() { }

    private void Secret() { }

    /// <inheritdoc/>
    public override string ToString() => Endpoint;

    public override int GetHashCode() => 0;
}

/// <summary>Math.</summary>
public static class MathOps
{
    /// <summary>Adds two numbers.</summary>
    /// <param name="a">The first.</param>
    public static int Add(int a, int b) => a + b;

    /// <summary>Subtracts, documenting no parameters, which is allowed by default.</summary>
    public static int Subtract(int a, int b) => a - b;

    public static void Undocumented() { }

    /// <summary>Overloads: the doc on one covers the others.</summary>
    public static int Parse(string text) => int.Parse(text);

    public static int Parse(string text, int radix) => radix;

    public const string Version = "1.0.0";
}

public interface IOptions
{
    /// <summary>Verbose output.</summary>
    bool Verbose { get; }

    int Retries { get; }
}

/// <summary>A status.</summary>
public enum Status
{
    /// <summary>Paid.</summary>
    Paid,
    Open,
}

internal sealed class Hidden
{
    public void NotPublic() { }
}

/// <summary>A point.</summary>
/// <param name="X">Across.</param>
/// <param name="Z">Not a parameter.</param>
public sealed record Point(int X, int Y);
