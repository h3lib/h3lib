# Controller buttons

Do something when the player presses a button on a controller.

## 1. The code

In `OnLoad`:

```csharp
Controls.WhenPressed(ControllerHand.Left, ControllerButton.Primary, () =>
{
    if (GameGuns.Held(ControllerHand.Right) is { } gun) GameGuns.FillUp(gun);
    Controls.Buzz(ControllerHand.Left, 0.5f, 0.1f);
});
```

This fills the gun in your right hand when you press **X** on the left controller. The controller buzzes at half strength for a tenth of a second.

## Which button is which?

| Write | Left | Right |
|---|---|---|
| `Primary` | X | A |
| `Secondary` | Y | B |
| `Trigger` | trigger | trigger |
| `Grip` | grip | grip |
| `StickClick` | stick pressed in | stick pressed in |
| `Menu` | menu button | |

## Is it held?

```csharp
GameLoop.EveryFrame(() =>
{
    bool slow = Controls.IsHeld(ControllerHand.Left, ControllerButton.Secondary);
    GameWorld.GravityScale = slow ? 0.2f : 1;
});
```

| Write | What you get |
|---|---|
| `Controls.IsHeld(hand, button)` | true or false |
| `Controls.Trigger(hand)` | from 0 to 1 |
| `Controls.Grip(hand)` | from 0 to 1 |
| `Controls.Stick(hand)` | `x` and `y` from -1 to 1 |

## Good to know

- The game still does its own thing with the button.
- Other mods may use the same one. Let the player switch yours off with a [setting](settings-page.md).
- This was tested with simulated controllers. Nobody has felt the buzz yet.

## Check it worked

1. Shoot a few rounds.
2. Press **X**.
3. The magazine is full again.

## If it did not work

| You see | Do this |
|---|---|
| Nothing | You pressed the other controller's button |
| It happens twice | You asked twice. Do it in `OnLoad` only |

## Next

[Sounds](sounds.md)
