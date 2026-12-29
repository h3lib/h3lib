# After a game update

The game was updated and your mod is broken.

## 1. Update H3Lib

Get the newest one from the [releases](https://github.com/h3lib/h3lib/releases). Often that is all.

- H3Lib talks to the game. Your mod talks to H3Lib.
- So your mod usually doesn't need a new build.

No new H3Lib yet? Wait for it. Is there an [issue](https://github.com/h3lib/h3lib/issues) about the update? If not, make one.

## 2. Look which part is broken

[Read the log](read-the-log.md).

| The log says | Do this |
|---|---|
| `made for game ..., and this is ...` | A warning. It may still work |
| A class, method or field isn't there | The game changed that part. See step 3 |

## 3. You use the game's own code

That part of your mod can break with every update.

1. Get the newest copy of H3Lib's folder.
2. Build your mod again.
3. Red text? That part has another name now. [Search for it](game-code.md#1-find-the-class).

## 4. Tell players

1. Change `packageVersion` in `mod.json` to the new game version.
2. Raise `version`.
3. [Share it](share-your-mod.md).

## Next time

Use H3Lib's own functions where you can. Is there one missing? [Ask for it](ask-for-help.md).
