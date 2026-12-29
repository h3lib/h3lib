# Nothing happens

Your mod is in the game. You press the button and nothing happens.

## 1. Does your code run?

Put a line at the very start:

```csharp
WristMenu.Button("Give me a gun", () =>
{
    Log.Info("1: pressed");
    ItemDef? gun = GameItems.Find("AK-74");
    Log.Info($"2: found {gun != null}");
    if (gun == null) return;
    GameObject? made = GameItems.SpawnInFront(gun);
    Log.Info($"3: made {made != null}");
});
```

Build, install, press it and [read the log](read-the-log.md).

| The log has | It means |
|---|---|
| Nothing | The button isn't yours or it is an old build |
| `1` and no `2` | The line between them failed. The error is below it |
| `2: found False` | The name is wrong |
| `3: made True` | It is there. Look around you |

This works for everything. Write a line before and after what you doubt.

## 2. The usual reasons

| You did | What happens |
|---|---|
| Set something in `OnLoad` | The game isn't ready. Do it in `WhenPlayerAppears` |
| Set it once and went to another place | New place, new things. Do it again in `WhenPlayerAppears` |
| Changed a gun after it was made | Some things are read only when it starts. Do it in `GameGuns.WhenAppears` |
| Hooked one of the game's functions | The game may not call it that way. See [Use the game's own code](game-code.md) |
| Installed it with the game open | Close the game first |

## 3. Is it another mod?

Switch all others off except H3Lib. Does it work now? Switch them on one by one.

## Still nothing?

[Ask for help](ask-for-help.md)
