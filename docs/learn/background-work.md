# Heavy work in the background

Reading big files takes time. In the background the game doesn't freeze.

**You need:** H3Lib 0.17 or newer

## 1. The code

This counts all lines in the files of the mods folder. In `OnLoad`:

```csharp
GameJob? job = null;
int lines = 0;

WristPage page = WristMenu.Page("Counting");
page.Button("Count", () =>
{
    if (job is { IsDone: false }) return;
    job = GameJob.Start("Counting", j =>
    {
        string[] files = Directory.GetFiles(ModData.Folder, "*.cfg");
        int found = 0;
        for (int i = 0; i < files.Length; i++)
        {
            j.Report((float)i / files.Length, Path.GetFileName(files[i]));
            found += File.ReadAllLines(files[i]).Length;
        }
        lines = found;
    },
    onDone: () => GameMessage.Show("Done", $"{lines} lines."),
    onFailed: e => GameMessage.Show("That failed", VendoText.Plain(e.Message)));
});
page.Text(() => job?.Status ?? "Not started.");
```

- The first part does the work. It runs next to the game.
- `Report` tells how far it is. `0.5f` is half.
- `onDone` runs when it is ready.
- `onFailed` runs when something went wrong.
- `Status` is one line for the player such as `Counting: tunr.cfg, 40%`.

## The one rule

**Nothing of the game in the work.** No items, no guns, no messages. Do that in `onDone`.

Files, sums and texts are fine.

## Work you only want to do once

Unpacking or converting files is slow. Keep the outcome:

```csharp
GameJob.Once("Unpacking", "pictures", 1, (job, folder) =>
{
    File.WriteAllText(Path.Combine(folder, "hello.txt"), "This was a lot of work.");
},
onDone: folder => Log.Info($"ready in {folder}"));
```

- The first time it does the work and keeps the files.
- Every time after that it gives you the folder at once.
- `1` is the version. Make it `2` and the work is done again.
- If it is cut off halfway nothing is kept.

## Stop it

```csharp
GameJob job = GameJob.Start("Slow", j =>
{
    for (int i = 0; i < 100; i++) { j.Report(i / 100f); System.Threading.Thread.Sleep(100); }
});
WristMenu.Button("Stop", () => job.Stop());
```

It stops at the next `Report`.

## Check it worked

1. Open the page **Counting** on the wrist menu.
2. Press **Count**. A message shows the number.

## If it did not work

| You see | Do this |
|---|---|
| The game crashes | There is something of the game in the work. See the one rule |
| It never stops | The work doesn't call `Report` |
| Old files come back | Raise the version |

## Next

[Use the game's own code](game-code.md)
