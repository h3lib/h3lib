# Timers and waiting

Do something now, later or again and again.

## Which one?

| I want it | Write |
|---|---|
| once in 5 seconds | `GameLoop.After(5, ...)` |
| every 5 seconds | `GameLoop.Every(5, ...)` |
| all the time | `GameLoop.EveryFrame(...)` |
| when the player is there | `GameLoop.WhenPlayerAppears(...)` |
| when they go to another place | `GameLoop.WhenSceneChanges(...)` |
| step by step with pauses | `GameTask.Run(...)` |

All of them work from `OnLoad`.

## Again and again

```csharp
GameTimer timer = GameLoop.Every(60, () => GameMessage.Show("Tip", "Drink some water."));
WristMenu.Button("No more tips", () => timer.Stop());
```

Timers stand still while the game is paused.

`EveryFrame` runs 72 times a second or more. Keep what is in it short.

## Step by step

A countdown:

```csharp
WristMenu.Button("Countdown", () => GameTask.Run(async () =>
{
    for (int i = 3; i > 0; i--)
    {
        GameMessage.Show("Ready?", $"{i}");
        await GameTask.Seconds(2);
    }
    GameWorld.SlowMotion(0.3f, 5);
}));
```

- `async` means that this function can wait.
- `await` is where it waits. The game goes on meanwhile.

| Write | It waits |
|---|---|
| `await GameTask.Seconds(2)` | 2 seconds |
| `await GameTask.NextFrame()` | a moment |
| `await GameTask.Until(() => ...)` | until that is true |

> Never use `Thread.Sleep`. It freezes the whole game.

## Check it worked

Press **Countdown**. You see 3, 2 and 1. Then time slows down.

## If it did not work

| You see | Do this |
|---|---|
| The game freezes | There is a loop without an `await` in it |
| It stops halfway | An error. [Read the log](read-the-log.md) |
| It goes on in the next place | Write `untilSceneChanges: true` as the last thing in `GameTask.Run` |

## Next

[Save your own data](save-data.md)
