# The game crashes

The game closes or freezes and you think it is your mod.

## 1. Is it your mod?

1. Switch your mod off and start the game.
2. Still crashes? Then it is something else. Switch the others off one by one.

## 2. It freezes

| Your code has | Do this |
|---|---|
| `while (true)` without `await` | Use `GameLoop.EveryFrame` or put `await GameTask.NextFrame();` in it |
| `Thread.Sleep` | Use `await GameTask.Seconds(1)` |
| Big files that are read | Do it [in the background](background-work.md) |
| Much work in `OnLoad` | Do it later |

## 3. It closes

| Your code has | Do this |
|---|---|
| `Hook.Install` | Use `Hook.Before` or `Hook.After` |
| Something of the game in `GameJob` or `InBackground` | Move it to `onDone` |
| `async void` | Write `async GameTask` |
| A gun or item kept for later | It may be gone and even `IsAlive()` can crash then. Ask for it again each time or [keep it with a `GcHandle`](../guide/recipes.md#bring-a-dead-sosig-back) |
| `unsafe` or pointers | Take them out |

## 4. Read the end of the log

[Open the log](read-the-log.md) and go to the last lines. The last line your mod wrote is close to where it went wrong.

Nothing there? Add more lines with `Log.Info` and try again.

## 5. Take half of it out

1. Remove half of your code. Start the game.
2. Does it still crash? It is in the half that is left. Otherwise it is in the other.
3. Do it again with that half.

After a few times you have the line.

## Still stuck?

[Ask for help](ask-for-help.md)
