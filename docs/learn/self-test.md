# A test that runs in the game

Your mod can check itself. You start the game, wait a moment and read what passed.

**Why:** you change something and don't have to try all the rest by hand again. It works the same on Venture and RETUBED.

**You need:** H3Lib 0.17 or newer

## 1. The code

Replace everything in `src\MyMod.cs` with this:

```csharp
using H3Game.Footlong;
using H3Game.UnityEngine;
using H3Lib;

namespace MyMod;

public sealed class MyMod : Mod
{
    protected override void OnLoad()
    {
        WristPage page = WristMenu.Page("My Mod");
        WristSwitch low = page.Switch("Low gravity", false, on => GameWorld.GravityScale = on ? 0.3f : 1);

        SelfTest.Add("the switch changes gravity", t =>
        {
            t.Press(low);
            t.Near("gravity when on", 0.3f, GameWorld.GravityScale, 0.01f);
            t.Press(low);
            t.Near("gravity when off", 1, GameWorld.GravityScale, 0.01f);
        });

        SelfTest.Add("a gun can be filled", async t =>
        {
            GameObject made = t.Spawn("AK-74");
            await t.Seconds(1);
            FirearmBase gun = made.GetComponentInChildren<FirearmBase>(true)!;
            GameGuns.AddMagazine(gun);
            GameGuns.FillUp(gun);
            t.Check("it has rounds", GameGuns.Rounds(gun) > 0);
        });
    }
}
```

- Each `SelfTest.Add` is one test.
- `t.Press(low)` does what the player does on the wrist menu.
- `t.Spawn` makes an item. It is gone after the test.
- Need to wait? Write `async t =>` and `await`.

Players never see these tests. They only run when you ask for them.

## 2. Run it

1. Build and [install](put-it-in-the-game.md) your mod.
2. Close the game.
3. Type this:

```powershell
.\tools\self-test.ps1 mymod
```

4. Start the game when it asks.

Is RETUBED not in `C:\RETUBED`? Then add `-Retubed` and its folder.

## Check it worked

You see this:

```text
mymod, H3Lib 0.17.0, game 20261221A
test: the switch changes gravity
  ok: gravity when on: 0.3, expected 0.3 give or take 0.01
  ok: gravity when off: 1, expected 1 give or take 0.01
test: a gun can be filled
  ok: it has rounds
PASS: 3 passed, 0 failed
```

The last line says it all. `PASS` is good and `FAIL` is not.

## What you can check

| Write | It checks |
|---|---|
| `t.Check("what", true or false)` | that it is true |
| `t.Equal("what", 30, rounds)` | that both are the same |
| `t.Near("what", 1.5f, height, 0.1f)` | that a number is close enough |
| `await t.Until("what", () => ...)` | that it becomes true within 5 seconds |
| `t.Note("...")` | nothing. It writes a line |

Clean up after yourself:

```csharp test
GameWorld.GravityScale = 0.3f;
t.After(() => GameWorld.GravityScale = 1);
```

`After` runs at the end of the test. Also when it failed.

## A good test can fail

Break your code on purpose once and run the test. It must say `FAIL`. If it doesn't, the test checks nothing.

## If it did not work

| You see | Do this |
|---|---|
| `no outcome after 10 minutes` | The mod isn't installed or it is an old build |
| `no game with H3Lib found` | Start the game once with H3Lib. For RETUBED give its folder with `-Retubed` |
| A test takes more than a minute | It is stopped and fails. Make it shorter |

## Next

[Try it by hand](try-by-hand.md)
