# Names and versions

What to change in `mod.json` and what never to change again.

## The file

```json
{
  "name": "My Mod",
  "id": "mymod",
  "author": "You",
  "version": "0.1.0",
  "packageVersion": "20261221A",
  "description": "Gives you a gun."
}
```

There is more in it. Leave the rest as it is.

| Line | What it is |
|---|---|
| `name` | What players see |
| `id` | What the game uses. Small letters and digits |
| `author` | You |
| `version` | Raise it every time you share a new one |
| `packageVersion` | The game version you made it for |
| `description` | One sentence |

## Which number do I raise?

| You did | From 1.2.3 to |
|---|---|
| Fixed something | 1.2.4 |
| Added something | 1.3.0 |
| Changed how it works | 2.0.0 |

## Never change these

After you shared your mod, players depend on these:

- `id`. Another id is another mod. Players would have both.
- The names in your settings such as `"gravity_on"`. Players lose what they set.
- The name of your save file.

What players read can always change. That is the label, not the name in the file.

## Needs a newer H3Lib

Your mod needs the H3Lib it was built with or a newer one. The build writes that into the mod. Players with an older one see it on the board in the hub.

## Next

[Share your mod](share-your-mod.md)
