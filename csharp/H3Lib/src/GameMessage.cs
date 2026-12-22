using H3Game;
using H3Game.Footlong;

namespace H3Lib;

// Shows the player a message wherever they are, as the pop-up the game uses for unlocks and rewards.
//
//   GameMessage.Show("Low ammo", "Only 5 rounds left.");
//
// Messages wait for each other. Nothing is saved: the message isn't in the player's list of activities.
// Works from any thread; before there is a player it waits for one.
public static class GameMessage
{
    // fanfare: with the sound of winning something. TextMeshPro tags such as <b> work; use VendoText.Plain
    // for text that isn't yours.
    public static void Show(string title, string text, bool fanfare = false) => GameLoop.Run(() =>
    {
        ActivityTracker? tracker = ActivityTracker.I;
        if (tracker == null)
        {
            Log.Warn($"can't show the message '{title}' here");
            return;
        }
        // The game marks an activity as seen when its pop-up is closed, so it needs one; ours goes nowhere.
        using var made = new GcHandle(SavedActivity.GameClass.New());
        var activity = new SavedActivity(made.Target) { Title = title, Description = text };
        tracker.ShowToast(activity, title, text, fanfare);
    });
}
