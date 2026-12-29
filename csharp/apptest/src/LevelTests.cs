using System;
using System.Collections.Generic;
using System.Linq;
using H3Lib;
using H3Lib.Unity;
using H3Game.Footlong;
using H3Game.Footlong.Content;
using H3Game.Footlong.Damage;
using H3Game.TMPro;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// apptest.cfg "level=Indoor Range,Proving Grounds,Facility": instead of the usual tests, goes from the hub to those scenes
// one after another and back, and tries things in each. The player gets hurt, and with "die=<scene>" dies there, so this
// changes the save.
static class LevelTests
{
    static string[] levels = [];
    static string die = "";
    static bool keep = true, machines, boards;   // "boards=on": tries Hub Board, with "level=Hub"
    static bool icons;   // "icons=on": only looks at the vendo's icons, before the first scene and back in the hub
    static bool sweep;   // "sweep=on": the game's GC clears up all the time once the hub is left, and what it freed is used again
    static string facility = "";   // the FacilityLevel to run; "machines=on" tries its doors and turrets instead of the rest
    static string carry = "";   // "carry=on" or "off": swaps what is on the sling for a gun, with KeepPlayerStateFromHub so; "keep=no": LoadScene without keepItems
    static Vector3? atVendo;   // where the player was as it started
    static Vector3 facing;
    static int next;
    static Action<string, bool> check = null!;
    static Action<string> photo = null!;
    static Action finish = null!;
    static readonly List<string> heard = [];
    static float asked;
    static bool arrived = true;

    public static bool On => levels.Length > 0;

    public static void Listen(Action<string, bool> c, Action<string> p, Action f)
    {
        (check, photo, finish) = (c, p, f);
        Config config = Config.Load(ModData.Combine("apptest.cfg"));
        levels = config.Get("level", "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        die = config.Get("die", "");
        carry = config.Get("carry", "");
        keep = config.Get("keep", "") != "no";
        boards = config.Get("boards", "") == "on";
        machines = config.Get("machines", "") == "on";
        icons = config.Get("icons", "") == "on";
        sweep = config.Get("sweep", "") == "on";
        facility = config.Get("facility", "FLevel_Bunker1_UpperReach");
        if (boards) Boards.AddPages();
        if (!On) return;
        if (machines) SosigGuesses.FriendlyTurrets();
        GamePlayer.WhenHurt(d => heard.Add($"hurt {d.amount:0.#}"));
        GamePlayer.WhenDies(_ => heard.Add("died"));
        GameSosigs.WhenDies(s => heard.Add($"a {s.profile?.DisplayName} died"));
        GameLoop.WhenPlayerAppears(_ => heard.Add("player"));
        GameLoop.WhenSceneChanges(s => Arrive(s));
        if (icons) GameLoop.EveryFrame(() =>
        {
            if (atVendo == null && DemoApp.All.Exists(a => a.Alive)) (atVendo, facing) = (GamePlayer.Position, GamePlayer.Facing);
        });
        Log.Info($"levels: {string.Join(", ", levels)}; dying in '{die}'");
    }

    static string Heard()
    {
        string all = string.Join(", ", heard);
        heard.Clear();
        return all;
    }

    static void After(float seconds, string what, Action run) => GameLoop.After(seconds, () =>
    {
        try
        {
            run();
        }
        catch (Exception e)
        {
            Log.Error(what, e);
            check($"{what}: {e.Message}", false);
        }
    });

    static void Arrive(SceneDef scene)
    {
        Log.Info($"now in {scene.Name}, mode {scene.GameMode?.name}, {UnityEngine.Time.realtimeSinceStartup - asked:0.0} s after asking");
        if (scene.Name == "Start Screen") return;
        if (arrived)
        {
            if (icons && next == 0) After(11, "the icons", () => AppTestMod.Icons("before"));
            if (boards) After(4, "the boards", () => Boards.Pictures(check, photo, finish));
            else if (next == 0 && carry != "") After(12, "a gun on the sling", Sling);
            if (next == 0 && !boards) After(14, "leaving the hub", Leave)   /* the auto hub mod moves the player there for 9 s */;
            else Log.Info("a scene we didn't ask for");
            return;
        }
        arrived = true;
        if (Facility.I?.loadingRig is { } rig) Log.Info($"on arrival, loading rig '{rig.name}', on {rig.activeInHierarchy}: {Tree(rig.transform!)}");
        if (FLSceneManager.I?.loadingScreenPrefab is { } loading) Log.Info($"loading screen: {Tree(loading.transform!)}");
        bool last = next > levels.Length;
        string wanted = last ? "Hub" : levels[next - 1];
        AppTestMod.Announce(next, levels.Length + 1, wanted, last ? "coming back to the hub" : "what works in this scene, and the way there");
        check($"arrived in {scene.Name}", scene.Name == wanted);
        After(5, wanted, () =>
        {
            if (carry != "") Log.Info($"carry {carry}, in {wanted}: {Carried()}");
            Log.Info($"{wanted}: heard {Heard()}; holding {GameItems.Held(ControllerHand.Right)?.name}, guns here {string.Join(", ", GameObjects.All<FirearmBase>().Select(g => g.name))}; health {GamePlayer.Health}; player at {GamePlayer.Position}");
            check($"a player in {wanted}", Player.I != null && GamePlayer.IsAlive);
            if (last && icons)
            {
                GamePlayer.Teleport(atVendo!.Value, facing);   // the vendo only starts with the player near
                After(6, "the icons", () => AppTestMod.Icons("after"));
                After(9, "the end", finish);
            }
            else if (last) After(2, "the end", finish);
            else if (wanted == "Facility") WaitForFacility(60);
            else Try(wanted);
        });
    }

    // To the next one, with a gun in the hand.
    static string Carried()
    {
        Player player = Player.I!;
        IEnumerable<string> worn = new[] { player.wearableSlots!.belt, player.wearableSlots.chest, player.wearableSlots.backpack }
            .Select(slot => slot?.Worn is { } w ? w.gameObject!.name : "nothing");
        Pocket? sling = player.pockets?.rifleSling;
        return $"sling {(sling?.Occupied == true ? sling.GetMainStored()?.gameObject!.name : "empty")}; belt, chest, back: {string.Join(", ", worn)}";
    }

    static void Sling()
    {
        GameModeDef mode = GameWorld.FindScene(levels[0])!.GameMode!;
        Log.Info($"{mode.name}.KeepPlayerStateFromHub was {mode.KeepPlayerStateFromHub}, now {carry}; before: {Carried()}");
        mode.KeepPlayerStateFromHub = carry == "on";
        Pocket sling = Player.I!.pockets!.rifleSling!;
        if (sling.GetMainStored() is { } old) sling.Remove(old);
        Storable gun = GameItems.SpawnInFront(GameItems.Find("AK74")!)!.GetComponentInChildren<Storable>()!;
        sling.Store(gun, false, true, false);
        check($"on the sling: {Carried()}", sling.GetMainStored()?.gameObject!.name.Contains("AK74") == true);
    }

    static void Leave()
    {
        string to = next < levels.Length ? levels[next] : "Hub";
        next++;
        if (GameItems.SpawnInFront(GameItems.Find("AK74")!) is { } gun)
            Player.I!.RightInteractionHand!.ForceGrab(gun.GetComponentInChildren<FirearmBase>()!.interactable, null, InteractionHand_GrabInput.Grip);
        Log.Info($"to {to}, holding {GameItems.Held(ControllerHand.Right)?.name}; money {GamePlayer.Money}, experience {GamePlayer.Experience}");
        asked = UnityEngine.Time.realtimeSinceStartup;
        arrived = false;
        if (sweep) Sweep();
        if (to == "Facility")
        {
            StartRun();
            return;
        }
        check($"LoadScene {to}", GameWorld.LoadScene(GameWorld.FindScene(to)!, keep));
        check("not twice", !GameWorld.LoadScene(GameWorld.FindScene(to)!));
    }

    // Whatever still looks at a game object of the old scene that it didn't keep finds a 2 where the object's pointer was, and
    // the game crashes. It has to happen before the new scene's first frame with a player: H3Lib does nothing until then, and
    // then asks at once. What we make is kept until the end, or the same few places would be used each time.
    static unsafe void Sweep()
    {
        Il2CppClass number = Il2CppClass.Find("System", "Int64"), thing = Il2CppClass.Find("System", "Object");
        List<GcHandle> made = [];
        List<string> when = [];
        void Clear(string moment)
        {
            when.Add(moment);
            Il2Cpp.Api.gc_collect(2);
            for (int n = 0; n < 40; n++)
            {
                nint some = Il2Cpp.Api.array_new(thing.Ptr, 25000);
                made.Add(new GcHandle(some));
                for (int i = 0; i < 25000; i++)
                {
                    nint one = number.New();
                    *(long*)(one + 16) = 2;
                    Il2Cpp.SetArrayItem(some, i, one);
                }
            }
            Log.Info($"cleared up, {moment}");
        }
        HookListener[] all =
        [
            Hook.After(UnityEngine.SceneManagement.SceneManager.Methods.Internal_SceneUnloaded, (UnityEngine.SceneManagement.Scene _) => Clear("scene unloaded")),
            Hook.After(UnityEngine.SceneManagement.SceneManager.Methods.Internal_SceneLoaded, (UnityEngine.SceneManagement.Scene _, UnityEngine.SceneManagement.LoadSceneMode _) => Clear("scene loaded")),
        ];
        GameLoop.After(20, () =>
        {
            foreach (HookListener one in all) one.Stop();
            check($"cleared up while leaving: {string.Join(", ", when)}", when.Count > 0);
            foreach (GcHandle one in made) one.Dispose();
        });
    }

    // The Facility only makes its rooms for a run. As free play does it: one level, nothing earned.
    static void StartRun()
    {
        foreach (FacilityGameMode m in GameContent.All<FacilityGameMode>())
            Log.Info($"mode {m.name} = {m.displayName}: loadouts {string.Join(", ", m.GetLoadouts()?.Select(l => l.RefId) ?? [])}; earns {m.earnXP}, keeps {m.keepExtractedLoot}, saves {m.canSaveAndQuit}");
        Log.Info($"levels {string.Join(", ", GameContent.All<FacilityLevel>().Select(l => l.name))}");
        Log.Info($"weather {string.Join(", ", GameContent.All<FacilityWeatherDef>().Select(l => l.name))}");
        FacilityLevel level = GameContent.All<FacilityLevel>().Find(l => l.name == facility)!;
        check("StartFacility", GameWorld.StartFacility(level, 1234));
    }

    static void WaitForFacility(int seconds)
    {
        if (Facility.I?.State == Facility_GameState.Playing || seconds == 0)
        {
            check($"the Facility is {Facility.I?.State}, {UnityEngine.Time.realtimeSinceStartup - asked:0.0} s after asking", seconds > 0);
            After(2, "the Facility", () =>
            {
                if (icons) Leave();
                else if (machines) SosigGuesses.Machines(check, Leave);
                else Try("Facility");
            });
            return;
        }
        if (seconds % 5 == 0)
        {
            if (Facility.I?.loadingRig is { } rig) Log.Info($"loading rig '{rig.name}', on {rig.activeInHierarchy}: {Tree(rig.transform!)}");
            Texts($"making it, {Facility.I?.State}");
            photo($"facility-loading{seconds}");
        }
        After(1, "waiting", () => WaitForFacility(seconds - 1));
    }

    static string Tree(UnityEngine.Transform t) =>
        $"{t.name}{(t.GetComponent<TMP_Text>() is { } text ? $" = '{text.text}'" : "")}{string.Concat(Enumerable.Range(0, t.childCount).Select(i => $" ({Tree(t.GetChild(i)!)})"))}";

    static void Texts(string when) =>
        Log.Info($"texts, {when}: {string.Join(" | ", GameObjects.All<TMP_Text>().Where(t => t.isActiveAndEnabled && !string.IsNullOrWhiteSpace(t.text)).Select(t => t.text!.Replace("\n", " ")).Distinct().Take(40))}");

    static void Try(string level)
    {
        string file = level.ToLowerInvariant().Replace(" ", "");
        photo(file);
        Log.Info($"{level}: Sosigs {string.Join(", ", GameSosigs.All.Select(s => $"{s.profile?.DisplayName} {s.team}"))}; vendos {GameObjects.All<H3Game.Footlong.VendOS.VendOS>().Length}, doors {GameObjects.All<Door>().Length}; area {Player.I!.currentArea?.name}");
        ItemDef knife = GameItems.Find("PocketKnife")!;
        UnityEngine.GameObject? made = GameItems.SpawnInFront(knife);
        check($"spawned a {knife.name}", made.IsAlive());

        After(0.5f, "bullets", () => GunGuesses.Bullets(check));
        After(6, "an enemy", () =>
        {
            Heard();
            GamePlayer.Heal();
            Vector3 at = GamePlayer.Position;
            Vector3? free = GameWorld.StandingPlace(at + GamePlayer.Facing * 6, 4);
            Sosig enemy = GameSosigs.Spawn(GameSosigs.Find("SProfile_SoSecGuard_T1")!, free ?? at + GamePlayer.Facing * 3, AIManager_Team.Hostile, facing: at - (free ?? default))!;
            GcHandle.KeepForever(enemy);
            foreach (Sosig s in GameSosigs.All) Log.Info($"{s.profile?.DisplayName} does {s.brain?.CurrentBehavior?.name}, looks {s.body?.CoreLink?.transform!.forward}");
            Log.Info($"an enemy at {free}, the player at {at}");
            After(0.5f, "its brain", () => Log.Info($"enemy: {enemy.body?.BodyState}, brain on {enemy.brain?.isActiveAndEnabled}, behaviors {string.Join(", ", enemy.brain?.behaviors?.Select(b => b?.name) ?? [])}"));
            for (int i = 1; i <= 5; i++)
                After(i * 2, "watching it", () =>
                {
                    if (!enemy.IsAlive() || enemy.body?.CoreLink == null) return;
                    Log.Info($"enemy {(enemy.body.CoreLink.transform!.position - GamePlayer.Position).magnitude:0.0} m away, does {SosigGuesses.Sees(enemy)}, dead {enemy.Dead}; health {GamePlayer.Health:0}; heard {Heard()}");
                });
            After(10.5f, "blowing it up", () =>
            {
                photo(file + "-enemy");
                GamePlayer.Invincible = true;
                if (!enemy.IsAlive()) return;
                Vector3 chest = enemy.body!.CoreLink!.transform!.position;
                GameWorld.Explode(chest + new Vector3(0.4f, 0, 0));
                After(1, "blown up", () =>
                {
                    check($"a grenade beside it: dead {enemy.Dead}; heard {Heard()}", enemy.Dead);
                    GamePlayer.Invincible = false;
                });
            });
        });
        After(19, "the player", () =>
        {
            GamePlayer.Heal();
            Heard();
            float before = GamePlayer.Health;
            GamePlayer.Hurt(10);
            Log.Info($"Hurt(10): {before} -> {GamePlayer.Health}; heard {string.Join(", ", heard)}");
            check("hurt", GamePlayer.Health < before);
            if (level != die)
            {
                After(1, "leaving", Leave);
                return;
            }
            if (Facility.I is { } facility)
            {
                facility.LenientRespawn();
                After(0.3f, "its screen", () =>
                {
                    if (Player.I!._objLenientRespawnScreen is not { } screen) return;
                    Log.Info($"respawn screen '{screen.name}', on {screen.activeInHierarchy}, layer {screen.layer}: {Tree(screen.transform!)}");
                });
                for (int i = 0; i < 6; i++)
                {
                    int n = i;
                    After(0.3f + i, "lenient", () => { Texts($"lenient respawn, {n}"); photo($"{file}-lenient{n}"); Log.Info($"player at {GamePlayer.Position}, health {GamePlayer.Health}"); });
                }
                After(8, "dying", Die);
            }
            else Die();
        });

        void Die()
        {
            if (Player.I!._objDeathScreen is { } screen) Log.Info($"death screen '{screen.name}': {Tree(screen.transform!)}");
            GamePlayer.Hurt(100000);
            After(0.3f, "a picture", () => photo(die.ToLowerInvariant().Replace(" ", "") + "-dying"));
            Log.Info($"Hurt(100000): {GamePlayer.Health}, alive {GamePlayer.IsAlive}; heard {Heard()}");
            check("died", !GamePlayer.IsAlive);
            for (int i = 1; i <= 7; i++)
                After(i * 2, "being dead", () =>
                {
                    Texts("dead");
                    Log.Info($"dead: health {GamePlayer.Health}, alive {GamePlayer.IsAlive}, at {GamePlayer.Position}, loading {FLSceneManager.IsLoadingNewScene}; heard {Heard()}");
                });
            After(5, "a picture", () => photo(file + "-dead"));
            After(15, "leaving", Leave);
        }
    }
}
