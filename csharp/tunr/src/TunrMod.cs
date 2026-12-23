using System;
using System.Collections.Generic;
using System.Linq;
using H3Game.Footlong;
using H3Lib;
using H3Lib.Unity;
using static H3Lib.VendoText;

namespace Tunr;

// TUNR: a vendo app that changes how the gun you hold, or held last, runs.
public sealed class TunrMod : Mod
{
    protected override void OnLoad()
    {
        VendoApp.Register<TunrApp>();
        GameLoop.EveryFrame(TunrApp.Watch);
    }
}

public sealed class TunrApp : VendoApp
{
    // Every vendo's app, so that a change made on one shows on the others.
    static readonly List<TunrApp> all = [];
    static GcHandle? last;

    static FirearmBase? Gun
    {
        get
        {
            if (last == null || last.Target == 0) return null;
            var gun = new FirearmBase(last.Target);
            return gun.IsAlive() ? gun : null;
        }
    }

    // Each number is how many times the gun's own it is.
    sealed record Part(string Label, float Min, float Max, Func<FirearmBase, float> Get, Func<FirearmBase, float, bool> Set);

    static readonly Part[] parts =
    [
        new("Fire rate", 0.1f, 3, GameGuns.FireRate, GameGuns.SetFireRate),
        new("Bolt weight", 0.25f, 4, GameGuns.BoltMass, GameGuns.SetBoltMass),
        new("Spring", 0.25f, 4, GameGuns.Spring, GameGuns.SetSpring),
        new("Gas", 0, 3, GameGuns.Gas, GameGuns.SetGas),
        new("Recoil", 0, 3, GameGuns.Recoil, GameGuns.SetRecoil),
    ];

    readonly List<VendoSlider> _sliders = [];
    VendoText _name = null!, _note = null!;
    VendoToggle _ammo = null!;
    VendoButton _reset = null!;

    public TunrApp() : base("TUNR", new Color(0.72f, 0.50f, 0.08f)) { }

    // Runs every frame: a gun may be in the hand only for a moment.
    public static void Watch()
    {
        if (!all.Any(a => a.Alive)) return;
        FirearmBase? held = GameGuns.Held(ControllerHand.Right) ?? GameGuns.Held(ControllerHand.Left);
        if (held == null || held.Ptr == last?.Target) return;
        last?.Dispose();
        last = GcHandle.Weak(held);
        RefreshAll();
    }

    protected override void Build(VendoPage page)
    {
        _name = page.Text("", 18);
        _note = page.Text("", 12);
        VendoGroup grid = page.Grid();
        foreach (Part part in parts)
        {
            VendoSlider slider = null!;
            slider = grid.Slider(part.Label, part.Min, part.Max, 1, v =>
            {
                // Steps of 0.05, so that 1 is easy to find again.
                slider.Value = MathF.Round(v * 20) / 20;
                if (Gun is { } gun) part.Set(gun, slider.Value);
                RefreshAll();
            });
            _sliders.Add(slider);
        }
        _ammo = grid.Toggle("Infinite ammo", false, on =>
        {
            if (Gun is { } gun) GameGuns.SetInfiniteAmmo(gun, on);
            RefreshAll();
        });
        _reset = page.Button("Back to normal", () =>
        {
            if (Gun is { } gun) GameGuns.Restore(gun);
            RefreshAll();
        });
        all.RemoveAll(a => !a.Alive);
        all.Add(this);
        page.Shown += Refresh;
        Refresh();
    }

    static void RefreshAll()
    {
        foreach (TunrApp app in all.Where(a => a.Alive)) app.Refresh();
    }

    void Refresh()
    {
        FirearmBase? gun = Gun;
        bool self = gun != null && GameGuns.HasBolt(gun);
        for (int i = 0; i < parts.Length; i++)
        {
            // Setting what it already is does nothing, but tells whether the gun has that part.
            float now = gun == null ? 1 : parts[i].Get(gun);
            _sliders[i].Visible = gun != null && parts[i].Set(gun, now);
            _sliders[i].Value = now;
        }
        _ammo.Visible = _reset.Visible = gun != null;
        _ammo.Value = gun != null && GameGuns.HasInfiniteAmmo(gun);
        _name.Text = gun == null ? "<b>No gun yet</b>" : $"<b>{Plain(NameOf(gun))}</b>";
        _note.Text = gun == null ? "Pick up a gun, and tune it here."
            : self ? "1 is normal. Only this gun changes, until you leave the scene."
            : "You work this one by hand, so there is less to tune. 1 is normal.";
    }

    static string NameOf(FirearmBase gun) => GameItems.Of(gun.gameObject!) is { } item ? GameItems.NameOf(item) : gun.name ?? "Gun";
}
