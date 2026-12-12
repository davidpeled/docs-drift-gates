# Samples

```ts
const total: number = 1 + 2;
```

A type error on line 10:

```ts
const name: string = 42;
```

<!-- skip -->

```ts
this is not TypeScript
```

```ts skip
neither is this
```

<!-- setup ts
import { add } from "./src/math.js";
-->

Uses the hidden setup, which imports from the project:

```typescript
const three: number = add(1, 2);
```

Wrong argument type on line 36:

```ts
add("1", 2);
```

A visible setup block is not checked on its own, but runs before later blocks:

```ts setup
const base = 10;
```

```ts
const eleven: number = add(base, 1);
```

JavaScript is checked for syntax only; line 53 has an error:

```js
const ok = undefinedName + 1;
let = ;
```

Other languages are not this package's:

```python
def broken(:
```

1. Blocks inside list items count too (line 65):

   ```ts
   const flag: boolean = "yes";
   ```
