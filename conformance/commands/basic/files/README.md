# Commands

A passing block:

```bash test
echo hello
```

A failing block (line 11):

```bash test
false
```

An expected non-zero exit:

```bash test exit=3
exit 3
```

Exact output:

```bash test
printf 'one\ntwo\n'
```

```output
one
two
```

Output that does not match (line 34):

```bash test
echo actual
```

```output
expected
```

Contains:

```sh test
echo "the answer is 42, as always"
```

```output contains
answer is 42
```

Ellipsis lines match any number of lines:

```bash test
printf 'start\nnoise 1\nnoise 2\nend\n'
```

```output
start
...
end
```

A hidden setup block runs before every later test block of this file:

<!-- setup bash
GREETING=hi
-->

```bash test
test "$GREETING" = hi
```

Skipped, so its failure does not count:

<!-- skip -->

```bash test
exit 1
```

Not tagged `test`, so it does not run:

```bash
exit 1
```

Runs in another folder:

```bash test cwd=sub
test -f marker.txt
```

Stops at the first failing command (line 96):

```bash test
false
echo "not reached"
```
