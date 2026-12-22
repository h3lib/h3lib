using System;
using H3Lib;
using H3Lib.Unity;

namespace Testr;

// The TESTR app to play with: every control of the app framework. (csharp/apptest has its own TESTR, which clicks itself.)
public sealed class TestrMod : Mod
{
    protected override void OnLoad() => VendoApp.Register<TestrApp>();
}

sealed class TestrApp : VendoApp
{
    int _pressed;

    public TestrApp() : base("TESTR", new Color(0.85f, 0.35f, 0.15f)) { }

    // Not testr.cfg: the automated tests write and delete that one.
    protected override string SettingsFile => "testr-app.cfg";

    protected override void Build(VendoPage page)
    {
        page.Title("Test app");
        page.Text("Every control an H3Lib app can have. The ones under \"The game\" really change it, until you leave the scene or put them back.", 12);

        VendoText status = null!;
        VendoGroup row = page.Row();
        row.Button("Press me", () => status.Text = $"Pressed {++_pressed} times.");
        row.Button("Greyed out", () => { }, 100).Enabled = false;
        status = row.Text("Not pressed yet.", 12);

        page.Text("<b>The game</b>", 14);
        VendoGroup game = page.Grid();
        VendoToggle god = game.Toggle("Invincible", GamePlayer.Invincible, on => GamePlayer.Invincible = on);
        VendoSlider gravity = game.Slider("Gravity", 0, 2, GameWorld.GravityScale, v => GameWorld.GravityScale = v);
        VendoSlider speed = game.Slider("Walking speed", 0.5f, 3, GamePlayer.SpeedScale, v => GamePlayer.SpeedScale = v);
        page.Button("Back to normal", () =>
        {
            GamePlayer.Invincible = god.Value = false;
            GameWorld.GravityScale = gravity.Value = 1;
            GamePlayer.SpeedScale = speed.Value = 1;
        });
        page.Shown += () => (god.Value, gravity.Value, speed.Value) = (GamePlayer.Invincible, GameWorld.GravityScale, GamePlayer.SpeedScale);

        page.Text("<b>Remembered</b>", 14);
        VendoGroup kept = page.Grid();
        kept.Toggle("A switch", "switch", false);
        kept.Slider("Whole numbers", 0, 10, "count", 4, whole: true);
        kept.Choice("A choice", ["Slow", "Normal", "Fast"], "choice", "Normal");
        page.Input("Callsign", "callsign", "");

        page.Image(VendoIcon.FromText("PICTURE"), 256, 64);
        VendoPage second = NewPage("Second page");
        second.Text("Its own page, with a Back button. The vendo's own Back works too.", 12);
        page.Button("Second page", () => Show(second));
    }
}
