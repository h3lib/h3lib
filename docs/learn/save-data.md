# Save your own data

Keep high scores and lists for the next time.

**First:** is it a setting? Then you don't need this. A [settings page](settings-page.md) saves itself.

## 1. The code

Replace everything in `src\MyMod.cs` with this:

```csharp
using System.Collections.Generic;
using System.Text.Json.Serialization;
using H3Lib;

namespace MyMod;

public class Progress
{
    public int Kills { get; set; }
    public List<string> Names { get; set; } = new();
}

[JsonSerializable(typeof(Progress))]
partial class MyJson : JsonSerializerContext { }

public sealed class MyMod : Mod
{
    static readonly SaveData<Progress> save = SaveData.Open("mymod.json", MyJson.Default.Progress, autosave: true);

    protected override void OnLoad()
    {
        GameSosigs.WhenDies(sosig =>
        {
            save.Value.Kills++;
            save.Value.Names.Add(sosig.profile?.DisplayName ?? "unknown");
        });

        WristMenu.Button("My kills", () => GameMessage.Show("My kills", $"{save.Value.Kills} so far."));
    }
}
```

- `Progress` is what you want to keep. Add your own lines to it.
- Every line needs `{ get; set; }` or it isn't saved.
- Leave the two lines with `MyJson` as they are.
- `autosave: true` writes the file by itself a few seconds after a change.

## Check it worked

1. Kill a Sosig.
2. Close the game after a few seconds and start it again.
3. Press **My kills**. The number is still there.

## Where is it?

In `mymod.json` in the game's folder for mods:

| Game | Folder |
|---|---|
| Venture | `%LOCALAPPDATA%\Venture\data\users\...\external\ModData\com.rustltd.h3vr2` |
| RETUBED | `recompdata\mods\BepInEx\config\H3Lib` in RETUBED's folder |

The player's own save is never touched.

## If it did not work

| You see | Do this |
|---|---|
| Red text about `MyJson` | The line `partial class MyJson` is missing |
| One value is always 0 | It has no `{ get; set; }` |
| Everything is gone | The file was broken. The old one is `mymod.broken.json` |

## Next

[Heavy work in the background](background-work.md)
