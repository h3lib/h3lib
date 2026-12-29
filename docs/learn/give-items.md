# Give the player items

Spawn guns, magazines or anything else the game has.

## 1. The code

In `OnLoad`:

```csharp
WristMenu.Button("Give me a gun", () =>
{
    if (GameItems.Find("AK-74") is { } gun) GameItems.SpawnInFront(gun);
});
```

- `Find` looks for the name you know from the game. Capitals don't matter.
- `is { } gun` means: only if it was found.
- `SpawnInFront` puts it at arm's length.

## Check it worked

Press the button on the wrist menu. The gun floats down in front of you.

## What are the names?

Write them all to the log once:

```csharp
GameLoop.WhenPlayerAppears(_ =>
{
    foreach (ItemDef gun in GameItems.With<ItemFirearmDef>())
        Log.Info(GameItems.NameOf(gun));
});
```

Then [read the log](read-the-log.md). Other kinds:

| Write | For |
|---|---|
| `ItemFirearmDef` | Guns |
| `ItemRoundDef` | Rounds |
| `ItemMeleeWeaponDef` | Melee weapons |
| `ItemWearableDef` | Clothes |

`GameItems.All` has everything.

## A random gun

```csharp
WristMenu.Button("Surprise me", () =>
{
    List<ItemDef> guns = GameItems.With<ItemFirearmDef>().ToList();
    GameItems.SpawnInFront(guns[System.Random.Shared.Next(guns.Count)]);
});
```

## A loaded gun

A new gun can be empty. Give it a moment and then fill it:

```csharp
WristMenu.Button("Give me a loaded gun", () =>
{
    if (GameItems.Find("AK-74") is not { } item || GameItems.SpawnInFront(item) is not { } made) return;
    GameLoop.After(0.5f, () =>
    {
        if (made.GetComponentInChildren<FirearmBase>(true) is not { } gun) return;
        GameGuns.AddMagazine(gun);
        GameGuns.FillUp(gun);
    });
});
```

## When the player picks something up

```csharp
GameItems.WhenPickedUp((thing, hand) =>
{
    if (GameItems.Of(thing) is { } item) Log.Info($"{hand} hand: {GameItems.NameOf(item)}");
});
```

`WhenDropped` is the same for letting go.

## Good to know

- The hub keeps what lies around. A gun you spawn there can end up in the player's save.
- Don't want that? Call `GameItems.KeepOutOfStorage(made)` on what you spawned.
- Multiplayer isn't tested. Other players may not see the item.

## If it did not work

| You see | Do this |
|---|---|
| Nothing appears | The name is wrong. List the names as above |
| It falls through the floor | Spawn it a bit higher or closer |

## Next

[Change guns](change-guns.md)
