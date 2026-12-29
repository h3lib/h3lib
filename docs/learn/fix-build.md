# My mod does not build

Red text when you run `build.ps1`.

## Read the first error only

One mistake can give twenty errors. Fix the first and build again.

An error looks like this:

```text
D:\h3lib\csharp\mymod\src\MyMod.cs(14,9): error CS1002: ; expected
```

- `(14,9)` is line 14, letter 9.
- `CS1002` is its number. You can search for it.
- After that it says what is wrong.

## The usual ones

| You see | Do this |
|---|---|
| `CS1002: ; expected` | Put a `;` at the end of that line or the line above |
| `CS1513: } expected` | Count your `{` and `}`. Every one needs its other half |
| `CS0103: The name ... does not exist` | A typing mistake. Capitals matter |
| `CS0246: The type ... could not be found` | A line `using ...` at the top is missing. See [the lines at the top](how-the-code-works.md#the-lines-at-the-top) |
| `CS1061: ... does not contain a definition for ...` | That function doesn't exist. Look in the [function list](../functions.md) |
| `CS1503: cannot convert from ...` | You gave it the wrong kind of thing. Look in the function list what it wants |
| `CS8600`, `CS8602` in yellow | A warning. Something can be missing. See [here](how-the-code-works.md#something-can-be-missing) |
| `CS0104: ... is an ambiguous reference` | Two things have that name. Write the whole name such as `H3Game.Footlong.Pause` |
| `CS0101: already contains a definition` | You have the same class twice. Did you paste a whole file below the old one? |

## It isn't the code

| You see | Do this |
|---|---|
| `Android NDK not found` | [Step 5 of the tools](install-the-tools.md#5-tell-windows-where-the-ndk-is) |
| `.NET SDK not found` | Install the [.NET 10 SDK](install-the-tools.md#1-net-10) |
| `mod.json modFiles must be ...` | You changed the `id`. Change the name in `modFiles` too |
| `Could not download` or `NU1301` | The first build needs the internet |
| `running scripts is disabled` | Type `Set-ExecutionPolicy -Scope Process Bypass` |

## Still stuck?

1. Take out what you wrote last. Build.
2. It works now? Then the mistake is in that part. Put it back line by line.

Or [ask for help](ask-for-help.md).
