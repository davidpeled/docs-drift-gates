# Samples

```python
total = 1 + 2
```

A syntax error on line 10:

```python
def broken(:
    pass
```

<!-- skip -->

```python
this is not Python
```

```py skip
neither is this
```

<!-- setup python
from acme.math import add
-->

```py
three = add(1, 2)
```

Top-level await is allowed, as in a notebook or `asyncio` REPL:

```python
import asyncio
await asyncio.sleep(0)
```

Interactive sessions drop prompts and output; the error is on line 47:

```pycon
>>> add(1, 2)
3
>>> print(
...     "closed")
closed
>>> x = = 1
```

Other languages are not this package's:

```ts
const x: number = "no";
```

1. Blocks inside list items count too (line 59):

   ```python
   if True
       pass
   ```
