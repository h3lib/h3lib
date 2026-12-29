# 3D models

Put a model of your own in the game. Or make one from boxes and balls.

## Without a file

In `OnLoad`:

```csharp
GameModel ball = GameModel.Ball(0.1f, new Color(1, 0.3f, 0.1f));
WristMenu.Button("Give me a ball", () => ball.SpawnGrabbable(GamePlayer.Position + GamePlayer.Facing * 0.5f + Vector3.up));
```

- `0.1f` is ten centimetres.
- `SpawnGrabbable` makes a thing the player can pick up.

There is also `Box` and `Cylinder`.

![A ball and a box made by code](images/models.png)

## With a file

1. Make a model in [Blender](https://www.blender.org/). It is free.
2. Export it as **Wavefront (.obj)**.
3. Put the `.obj`, the `.mtl` and its pictures in a folder `models` in your mod's folder.

```csharp
GameModel crate = GameModel.BuiltIn("crate");
crate.Fit(0.3f);
WristMenu.Button("Place a crate", () => crate.PlaceInFront(solid: true));
```

- `crate` is `models\crate.obj`.
- `Fit(0.3f)` makes its longest side 30 centimetres.
- `solid: true` means that you can't put your hand through it.

## Good to know

- See-through parts don't work.
- Pictures can be PNG or JPG.
- A thing made by `SpawnGrabbable` is a copy of a game item that looks like your model. It keeps that item's weight and sound.
- Want a real gun or item of your own? That is a job for another mod, Toppings.

## Check it worked

Press the button on the wrist menu. Your model is there.

## If it did not work

| You see | Do this |
|---|---|
| Can't find the model | It isn't in the folder `models` or you didn't build again |
| It is enormous or tiny | Use `Fit` |
| It is grey | The `.mtl` or its pictures are missing |

## Next

[Timers and waiting](timers-and-waiting.md)
