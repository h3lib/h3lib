# Which function do I use?

You know what you want. This says where to look.

## Show something

| I want to show | Use |
|---|---|
| one or two buttons | [`WristMenu.Button`](wrist-buttons.md) |
| settings | [`WristMenu.Page`](settings-page.md) |
| lists or pictures | [`VendoApp`](vendo-app.md) |
| something that just happened | [`GameMessage.Show`](messages.md) |
| how my mod works | [`ModPages.Add`](hub-page.md) |
| something only for me | [`Log.Info`](read-the-log.md) |

## Keep something

| I want to keep | Use |
|---|---|
| a setting | a name in [`page.Switch`](settings-page.md#3-how-it-is-remembered) and the others |
| scores or lists | [`SaveData`](save-data.md) |
| files that were a lot of work | [`GameJob.Once`](background-work.md#work-you-only-want-to-do-once) |

## Do it at the right time

| When | Use |
|---|---|
| a player presses a button | [`Controls.WhenPressed`](controller-buttons.md) |
| the player is there | [`GameLoop.WhenPlayerAppears`](timers-and-waiting.md) |
| later | [`GameLoop.After`](timers-and-waiting.md) |
| again and again | [`GameLoop.Every`](timers-and-waiting.md) |
| first this, wait, then that | [`GameTask`](timers-and-waiting.md#step-by-step) |
| next to the game | [`GameJob`](background-work.md) |
| the game does something itself | [`Hook`](game-code.md) |

## Which one of these two?

**A wrist page or a vendo app?**

- The player needs it in the middle of a fight: wrist page.
- It needs room or pictures: vendo app.

**`Config` or `SaveData`?**

- One value with a name: `Config`. The settings pages do it for you.
- Lists and many things together: `SaveData`.

**`GameTask` or `GameJob`?**

- Waiting: `GameTask`.
- Hard work: `GameJob`.

**`Every` or `EveryFrame`?**

- You can see it stutter: `EveryFrame`.
- All other things: `Every`.

## Everything

The [function list](../functions.md) has all of them.
