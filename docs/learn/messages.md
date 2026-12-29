# Messages

Show the player a pop-up wherever they are.

## 1. The code

In `OnLoad`:

```csharp
int dead = 0;
GameSosigs.WhenDies(_ => GameMessage.Show("Sosig down", $"That makes {++dead}."));
```

- The first text is the title.
- The second is what is below it.

![A message in the game](images/message.png)

## Good to know

- Messages wait for each other. Ten at once take a while.
- The game shows them in capitals.
- You can use `<b>bold</b>` and `<color=#ff8800>colour</color>`.
- Nothing is saved.

Text from a file or a player may have a `<` in it. Clean it first:

```csharp
string name = "a <strange> name";
WristMenu.Button("Say it", () => GameMessage.Show("Hello", VendoText.Plain(name)));
```

## Check it worked

Kill a Sosig. The message appears near you.

## If it did not work

| You see | Do this |
|---|---|
| Nothing | Put a `Log.Info` next to it to see whether your code runs. See [Nothing happens](fix-nothing-happens.md) |
| It comes late | Others are waiting before it. Show fewer |

## Next

[A page on the hub's board](hub-page.md)
