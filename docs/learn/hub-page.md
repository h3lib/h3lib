# A page on the hub's board

To the right of the stairs in the hub is a board. Your mod can have a page on it.

**Use this** to tell players what your mod does and which buttons it uses.

## 1. The code

In `OnLoad`:

```csharp
ModPages.Add("My Mod", "Hold a gun and press <b>X</b> to fill it.");
```

A page that changes by itself:

```csharp
int shots = 0;
GameGuns.WhenFired((gun, held) => { if (held) shots++; });
ModPages.Add("My shots", () => $"You fired <b>{shots}</b> times.");
```

![A mod's page on the board](images/hub-page.png)

## A picture instead of text

```csharp
ModPage page = ModPages.Add("My picture", "");
page.Picture = ModData.Combine("mymod/picture.png");
```

The picture has to be on the player's device. A PNG or a JPG will do.

## Check it worked

1. Go to the hub.
2. Press `>` on the board until you see your page.

## If it did not work

| You see | Do this |
|---|---|
| No `<` and `>` | The board is switched off. Remove `hub_board=off` from `h3lib.cfg` |
| The page shows an error | Your function failed. [Read the log](read-the-log.md) |

## Next

[Give the player items](give-items.md)
