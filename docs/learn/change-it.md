# Change it

Add a button of your own. Then see it in the game.

**You need:** [your mod in the game](put-it-in-the-game.md)

## 1. Open the code

Open `D:\h3lib\csharp\mymod\src\MyMod.cs` in your editor.

## 2. Find this part

```csharp skip
page.Button("Give me a gun", () =>
{
    ...
});
```

It makes the button you pressed.

## 3. Add a second button

Paste this right below it:

```csharp build
page.Button("Fill my gun", () =>
{
    if (GameGuns.Held(ControllerHand.Right) is { } gun)
        status.Text = $"Rounds loaded: {GameGuns.FillUp(gun)}.";
    else
        status.Text = "Hold a gun in your right hand.";
});
```

- The first line makes a button with a label.
- What is between `{` and `}` runs when the player presses it.
- `status` is the line of text that is already on the page.

## 4. Build and install

1. Save the file.
2. Close the game.
3. Build it:

```powershell
.\csharp\mymod\build.ps1
```

4. [Install the new file](put-it-in-the-game.md) over the old one.

## Check it worked

1. Open your app on the vendo.
2. Press **Fill my gun** with nothing in your hand. The text tells you to hold a gun.
3. Take a gun with a magazine in your right hand and press it again. The text tells you how many rounds went in.

![The app with the new button](../images/first-mod.png)

## If it did not work

| You see | Do this |
|---|---|
| Red text when you build | A `;` or `}` is missing. See [My mod does not build](fix-build.md) |
| The old app without your button | You didn't save, build or install. Do step 4 again |

## Next

[How the code works](how-the-code-works.md)
