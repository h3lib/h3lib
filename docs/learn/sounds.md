# Sounds

Play your own sound or put it in place of one of the game's.

## 1. Add a sound file

1. Make a folder `sounds` in your mod's folder.
2. Put your file in it, such as `csharp\mymod\sounds\ding.wav`.

- It can be a `.wav`, `.ogg` or `.mp3`.
- It becomes a part of your mod. Players don't have to do anything.

## 2. The code

In `OnLoad`:

```csharp
GameSound ding = GameSound.BuiltIn("ding.wav");
WristMenu.Button("Ding", () => ding.Play(0.5f * GameSound.GameVolume));
```

- `0.5f` is half as loud.
- `GameVolume` is what the player chose in the game's settings.

## Play it somewhere

From a place in the world:

```csharp
GameSound ding = GameSound.BuiltIn("ding.wav");
GameSosigs.WhenDies(sosig => ding.PlayAt(sosig.transform!.position, GameSound.GameVolume));
```

From a thing that moves:

```csharp
GameSound hum = GameSound.BuiltIn("hum.wav");
GameItems.WhenPickedUp((thing, hand) =>
{
    PlayingSound playing = hum.PlayOn(thing, 0.3f, loop: true);
    GameLoop.After(3, () => playing.Stop());
});
```

## Replace one of the game's

First find its name. This writes every sound that starts to the log:

```csharp
GameSound.WhenGameSoundStarts(s => Log.Info(s.Name));
```

Then put yours in its place:

```csharp
GameSound ding = GameSound.BuiltIn("ding.wav");
GameSound.WhenGameSoundStarts(s =>
{
    if (s.Name != "event:/Sfx/H3VR/Misc/GenericDial_Click") return;
    s.Silence();
    ding.PlayAt(s.Position, GameSound.GameVolume);
});
```

Sosigs still hear the game's own sound.

## Only use sounds you may share

Make them yourself or take ones with a free licence.

## Check it worked

Press **Ding** on the wrist menu and listen.

## If it did not work

| You see | Do this |
|---|---|
| An error that it can't find the sound | The name isn't the same as the file's. Build again after you add a file |
| You don't hear it | The game's volume is off or it plays far away |

## Next

[3D models](models.md)
