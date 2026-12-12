# Samples

```csharp
var total = 1 + 2;
Console.WriteLine(total);
```

A type error on line 11:

```csharp
string name = 42;
```

<!-- skip -->

```csharp
this is not C#
```

```cs skip
neither is this
```

<!-- setup csharp
using System.Text;
static int Add(int a, int b) => a + b;
-->

Uses the hidden setup; its `using` moves to the top:

```cs
using System.Globalization;
var builder = new StringBuilder();
builder.Append(Add(1, 2).ToString(CultureInfo.InvariantCulture));
```

Declarations without statements compile as a library; line 42 has an error:

```csharp
public sealed class Invoice
{
    public decimal Total => Missing;
}
```

Other languages are not this package's:

```python
def broken(:
```

1. Blocks inside list items count too (line 55):

   ```c#
   int count = "many";
   ```
