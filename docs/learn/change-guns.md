# Change guns

Ammo, fire rate, recoil and more. Everything is for one gun at a time.

## 1. The code

This changes the gun in the player's right hand. In `OnLoad`:

```csharp
WristMenu.Button("Fast gun", () =>
{
    if (GameGuns.Held(ControllerHand.Right) is not { } gun)
    {
        GameMessage.Show("Fast gun", "Hold a gun in your right hand.");
        return;
    }
    GameGuns.SetFireRate(gun, 2);
    GameGuns.SetRecoil(gun, 0.5f);
    GameGuns.SetInfiniteAmmo(gun, true);
});

WristMenu.Button("Normal gun", () =>
{
    if (GameGuns.Held(ControllerHand.Right) is { } gun) GameGuns.Restore(gun);
});
```

- `2` is twice as fast as the gun was.
- `0.5f` is half the kick.
- `Restore` puts all of it back.

## Check it worked

1. Hold a gun with a magazine in it.
2. Press **Fast gun** and shoot. It never runs out.
3. Press **Normal gun**. It is as it was.

## What you can change

| Function | What it does |
|---|---|
| `SetFireRate(gun, 2)` | How fast it runs |
| `SetRecoil(gun, 0)` | How hard it kicks |
| `SetInfiniteAmmo(gun, true)` | Fills it after every shot |
| `SetMode(gun, FireMode.FullAuto)` | Moves the selector. Only to what the gun has |
| `FillUp(gun)` | Fills the magazine and the chamber |
| `AddMagazine(gun)` | Puts an empty magazine in |
| `Rack(gun)` | Works the bolt |

They give back `false` when the gun doesn't have that part.

## What you can ask

| Function | What you get |
|---|---|
| `Held(ControllerHand.Right)` | The gun in that hand or nothing |
| `Rounds(gun)` | How many it can still fire |
| `IsLoaded(gun)` | Whether there is one in the chamber |
| `Mode(gun)` | What the selector is on |

## All guns

`WhenAppears` tells you about every new gun:

```csharp
GameGuns.WhenAppears(gun => GameGuns.SetRecoil(gun, 0.5f));
```

## When a gun does something

```csharp
GameGuns.WhenFired((gun, held) => { if (held) Log.Info("bang"); });
GameGuns.WhenMagazineIn((gun, magazine) => Log.Info("in"));
GameGuns.WhenMagazineOut((gun, magazine) => Log.Info("out"));
```

`held` is true when the player fired. Sosigs fire guns too.

## If it did not work

| You see | Do this |
|---|---|
| The gun doesn't change | You hold it with the other hand |
| Infinite ammo doesn't work | The gun needs a magazine in it |
| The fire rate stays the same | Guns that are worked by hand have none |

## Next

[The player and the world](player-and-world.md)
