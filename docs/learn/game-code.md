# Use the game's own code

H3Lib has no function for it? You can use the game's own.

**This is harder.** Look in the [function list](../functions.md) first.

## 1. Find the class

A class is one kind of thing in the game such as `Magazine` or `Door`. Search for a word:

```powershell
Select-String -Path .\csharp\H3Lib\generated\Footlong.g.cs -Pattern "partial class \w*Door\w*"
```

Then look at what a class has:

```powershell
Select-String -Path .\csharp\H3Lib\generated\Footlong.g.cs -Pattern "partial class Door " -Context 0,300
```

- The files in `generated` are huge. Search them. Don't read them.
- They have the exact names and types.
- What a function does isn't written there. Try it.

## 2. Find the things in the scene

```csharp
GameLoop.WhenPlayerAppears(_ =>
{
    foreach (Door door in GameObjects.All<Door>()) Log.Info($"a door: {door.name}");
});
```

## 3. Listen to the game

Many classes tell when something happens. Those functions start with `Listen`:

```csharp
GameLoop.WhenPlayerAppears(_ =>
{
    foreach (Door door in GameObjects.All<Door>())
        door.ListenOnStateChanged(open => Log.Info($"{door.name} is {(open ? "open" : "closed")}"));
});
```

## 4. Run your code with the game's

A **hook** runs your code when the game runs one of its own functions:

```csharp
Hook.After(PlayStatsManager.Methods.OnEventTracked, (PlayStatsManager stats, EventTracker_EventType what) =>
{
    if (what == EventTracker_EventType.Grab) Log.Info("picked something up");
});
```

- `Hook.After` runs yours after the game's.
- `Hook.Before` runs yours first. Then you can change what the game is given.

## Good to know

- An update of the game can change its own code. Then this part of your mod may stop.
- Mods that only use H3Lib's functions break less.
- Not every function can be hooked. If yours never runs try one named `Start`, `Update` or `Awake`.
- Don't use `Hook.Install`. It works on Quest only.

## Check it worked

[Read the log](read-the-log.md) and do what should trigger it.

## If it did not work

| You see | Do this |
|---|---|
| An exception that says the type is wrong | Take the types from the `generated` file |
| Your hook never runs | The game calls that function directly. Hook another one |
| Something is `null` | It isn't there yet. Wait with `WhenPlayerAppears` |

## Next

- [The recipes](../guide/recipes.md) have more examples.
- [The guide to the game's classes](../guide/README.md) is one big page about all of them.
