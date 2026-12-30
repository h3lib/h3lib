using System;
using System.Collections.Generic;
using System.Linq;
using H3Lib;
using H3Lib.Unity;
using H3Game.Footlong;
using H3Game.Footlong.AI;
using H3Game.Footlong.Content;
using UnityEngine = H3Game.UnityEngine;

namespace AppTest;

// A desk of our own with a guard behind it in other colours, a normal guard beside it, and the game's box with answers.
// Tries what a shop or an insurance desk in the hub needs.
static class Desk
{
    static Action<string, bool> check = null!;
    static Action<string, Vector3, Vector3> photo = null!;   // name, from, at
    static Sosig ours = null!, normal = null!;
    static UnityEngine.GameObject? desk;
    static NPCDialogBox? box;
    static Vector3 at, ahead;   // the desk on the floor, and from the player to it
    static string held = "";
    static readonly Color Blue = new(0.15f, 0.3f, 0.9f);

    public static void Run(Action<string, bool> c, Action<string, Vector3, Vector3> p)
    {
        (check, photo) = (c, p);
        Part("npcs", Npcs);
        Part("placing", Place);
        After(1.5f, "colours", Colours);
        After(2.5f, "a picture", () => Picture("desk"));
        After(3.5f, "talking", Talk);
        After(8, "standing", Standing);
        After(9, "clearing", Clear);
    }

    static void Part(string name, Action run)
    {
        try { run(); }
        catch (Exception e)
        {
            Log.Error($"the desk, {name}", e);
            check($"the desk, {name}: {e.Message}", false);
        }
    }

    static void After(float seconds, string name, Action run) => GameLoop.After(seconds, () => Part(name, run));
    static string Held(Sosig s) => string.Join(", ", new[] { s.hands!.leftHand, s.hands.rightHand }.Select(h => h?.Holding?.name).Where(n => n != null));
    static Vector3 Middle(Sosig s) => s.body!.CoreLink!.transform!.position;

    // The game's own characters in the hub, to see how they are set up.
    static void Npcs()
    {
        foreach (SosigNPCSpawner s in GameObjects.All<SosigNPCSpawner>(true))
            Log.Info($"npc {s.name}: {s.profile.Asset?.name}, at {s.transform!.position}, alive {s.Alive}, respawns {s.respawnOnDeath}");
        foreach (SosigNPCConversationRuntime r in GameObjects.All<SosigNPCConversationRuntime>(true))
        {
            Log.Info($"talks {r.name}: can {r.canInteract}, near {r.interactRadius}, box {r.DialogBox?.name}, bubble {r.testSpeechBubble?.name}");
            foreach (SosigNPCConversation? talk in r.conversations ?? Enumerable.Empty<SosigNPCConversation?>())
                Log.Info($"  {talk?.name}: {talk?.prompts?.Length} questions, {talk?.nodes?.Length} steps");
        }
        foreach (NPCDialogBox b in GameObjects.All<NPCDialogBox>(true)) Log.Info($"box {b.name} under {b.transform!.parent?.name}, visible {b.Visible}, size {b.transform.lossyScale}");
    }

    static void Place()
    {
        ahead = GamePlayer.Facing;
        at = GamePlayer.Position + ahead * 1.6f;
        Vector3 side = new(ahead.z, 0, -ahead.x);
        GameModel model = GameModel.Box(new Vector3(1.4f, 0.9f, 0.6f), new Color(0.35f, 0.2f, 0.1f));
        float half = MathF.Atan2(ahead.x, ahead.z) / 2;
        desk = model.Place(at + new Vector3(0, 0.45f, 0), new Quaternion(0, MathF.Sin(half), 0, MathF.Cos(half)), solid: true);
        GcHandle.KeepForever(desk);

        SosigProfile guard = GameSosigs.Find("SProfile_SoSecGuard_T1")!;
        ours = Stand(guard, at + ahead * 0.8f);
        normal = Stand(guard, at + ahead * 0.8f + side * 1.3f);
    }

    static Sosig Stand(SosigProfile profile, Vector3 where)
    {
        Sosig made = GameSosigs.Spawn(profile, where + new Vector3(0, 0.2f, 0), AIManager_Team.Friendly, loot: false, facing: GamePlayer.Position - where)!;
        GcHandle.KeepForever(made);
        return made;
    }

    // Our guard's own copies of the materials, so that the other keeps the game's.
    static void Colours()
    {
        held = Held(ours);
        foreach (Sosig s in new[] { ours, normal })
        {
            s.brain!.RemoveAllBehaviors();
            s.hands!.DropAll();
        }
        foreach (SosigWearable? w in ours.body!.wearing!) Log.Info($"wears {w!.name}: {w.Def?.slots}, {w.skinners?.Length} soft, {w.hardAttaches?.Length} hard");
        int changed = 0;
        foreach (UnityEngine.MeshRenderer r in Clothes(ours))
        {
            using var all = new GcHandle(r.materials);   // asking for these makes them its own
            foreach (UnityEngine.Material? m in r.materials!)
            {
                bool has = m!.HasProperty("_BaseColor");
                Log.Info($"material {m.name} on {r.name}: {m.shader?.name}, base colour {has}{(has ? $" {m.GetColor("_BaseColor").r:0.00}" : "")}, keywords {string.Join(" ", m.shaderKeywords ?? Enumerable.Empty<string?>())}");
                if (!has) continue;
                m.SetColor("_BaseColor", Blue);
                changed++;
            }
        }
        check($"our guard's clothes got a colour of their own: {changed}", changed > 0);
        After(0.3f, "colours apart", () =>
        {
            check("our guard is blue", Blues(ours) > 0);
            check("the other guard isn't", Blues(normal) == 0);
        });
    }

    static List<UnityEngine.MeshRenderer> Clothes(Sosig s) =>
        s.body!.wearing!.SelectMany(w => Renderers(w!)).ToList();

    static IEnumerable<UnityEngine.MeshRenderer> Renderers(SosigWearable w) =>
        GameObjects.All<UnityEngine.MeshRenderer>(true).Where(r => r.transform!.IsChildOf(w.transform));

    static int Blues(Sosig s) => Clothes(s).Sum(r => r.sharedMaterials!.Count(m => m != null && m.HasProperty("_BaseColor") && m.GetColor("_BaseColor") is { r: < 0.2f, b: > 0.85f }));

    static void Picture(string name) => photo(name, at - ahead * 1.6f + new Vector3(0, 1.6f, 0), at + ahead * 0.6f + new Vector3(0, 1.1f, 0));

    // The game's own box with answers, from the original it keeps for its characters. Ours belongs to no character, so nothing of it
    // gets into the save.
    static void Talk()
    {
        string chosen = "";
        box = new UnityEngine.GameObject(UnityEngine.Object.Instantiate(AIManager.I!.npcDialogBoxPrefab!, null, false)!).GetComponent<NPCDialogBox>()!;
        GcHandle.KeepForever(box);
        box.transform!.position = at + new Vector3(0, 1.25f, 0);
        float half = MathF.Atan2(-ahead.x, -ahead.z) / 2;   // it is read from its front, unlike a vendo's screen
        box.transform.rotation = new Quaternion(0, MathF.Sin(half), 0, MathF.Cos(half));
        box.Clear();
        foreach (string answer in new[] { "Insure what is on the desk", "Not now" })
            box.AddDialogButton(answer, GameDelegate.Action(box, () => chosen += answer), false);
        box.Visible = true;
        After(1.2f, "the answers", () =>
        {
            foreach (H3Game.TMPro.TMP_Text t in GameObjects.All<H3Game.TMPro.TMP_Text>(true).Where(t => t.transform!.IsChildOf(box.transform)))
                Log.Info($"answer text '{t.text}' on {t.name} under {t.transform!.parent?.name}, shown {t.gameObject!.activeInHierarchy}");
            H3Game.UnityEngine.UI.Button[] answers = GameObjects.All<H3Game.UnityEngine.UI.Button>().Where(b => b.transform!.IsChildOf(box.transform)).ToArray();
            check($"the box has our two answers: {box.dialogButtons!.Count}, {answers.Length} buttons, visible {box.Visible}", box.dialogButtons.Count == 2 && answers.Length == 2 && box.Visible);
            Picture("talk");
            After(0.5f, "choosing", () =>
            {
                answers.First(b => b.GetComponentInChildren<H3Game.TMPro.TMP_Text>()!.text.StartsWith("Insure")).onClick!.Invoke();
                check($"choosing an answer reaches us, once: '{chosen}'", chosen == "Insure what is on the desk");
            });
        });
    }

    static void Standing()
    {
        Vector3 away = Middle(ours) - (at + ahead * 0.8f);
        away.y = 0;
        check($"our guard stayed behind the desk: {away.magnitude:0.00} m off, {ours.body!.BodyState}", ours.Alive && away.magnitude < 0.3f);
        foreach (SosigHoldable h in GameObjects.All<SosigHoldable>().Where(h => (h.transform!.position - Middle(ours)).magnitude < 1))
            Log.Info($"near our guard: {h.name}, {(h.transform!.position - Middle(ours)).magnitude:0.00} m");
        check($"and holds nothing; it held {held} when it came", held != "" && Held(ours) == "");
    }

    static void Clear()
    {
        ours.DestroySosig(true, true);
        normal.DestroySosig(true, true);
        if (desk.IsAlive()) UnityEngine.Object.Destroy(desk);
        if (box != null && box.IsAlive()) UnityEngine.Object.Destroy(box.gameObject);
    }
}
