using System;
using System.Collections.Generic;
using System.Linq;
using H3Lib;
using H3Lib.Unity;
using H3Game.Footlong;
using H3Game.Footlong.Content;

namespace AppTest;

// What each kind of weenie does for its own side. Every round has a friendly and a hostile Sosig that stand still, both hurt and with one round
// in their gun, and a weenie: friendly from the start, or an enemy that is turned halfway. The first round has no weenie, to compare with.
static class Buffs
{
    const AIManager_Team Us = AIManager_Team.Friendly, Them = AIManager_Team.Hostile;
    const float Takes = 10.5f;
    static readonly (string Kind, bool Turn)[] rounds =
    [
        ("", false), ("Healer", false), ("Healer", true), ("Shield", false), ("Shield", true), ("Ammo", false), ("Ammo", true),
        ("Juicer_All", false), ("Juicer_All", true), ("Shrieker", true), ("Sec", true),
    ];

    public const float Seconds = 11 * Takes + 1, HelpSeconds = 5 * PlayerTakes + 1;
    const float PlayerTakes = 8.5f;

    struct State
    {
        public float Mustard, Parts, Bleeding, Lost;
        public int Rounds, Skills;
        public bool Buffed;
        public override readonly string ToString() => $"mustard {Mustard:0.0}, parts {Parts:0}, bleeding {Bleeding:0.0}, rounds {Rounds}, skills {Skills}, in the beam {Buffed}";
    }

    static float Parts(Sosig s) => s.body?.links?.Sum(l => l != null && l.IsAlive() ? l.Integrity : 0) ?? 0;

    static IEnumerable<SosigGun> Guns(Sosig s) =>
        new[] { s.hands!.leftHand, s.hands.rightHand }.Select(h => h?.Holding?.Gun).Where(g => g != null && g.IsAlive()).Select(g => g!);

    static State Look(Sosig s, WeenieModuleBuffing? module) => new()
    {
        Mustard = s.body!.mustard,
        Parts = Parts(s),
        Bleeding = s.body.bleedRate,
        Rounds = Guns(s).Select(g => g.RoundsLeft).DefaultIfEmpty(-1).First(),
        Skills = Enum.GetValues<SosigStats>().Sum(s.GetStat),
        Buffed = module?.buffedSosigs?.Any(b => b?.Ptr == s.Ptr) == true,
    };

    static void Weaken(Sosig s)
    {
        s.body!.SetMustard(40);
        s.body.bleedRate = 1;
        foreach (var link in s.body.links!) if (link != null && link.IsAlive()) link.Integrity = link.startIntegrity * 0.5f;
        foreach (SosigGun gun in Guns(s)) gun.RoundsLeft = 1;
    }

    // What is left of a hit of 10 of everything.
    static float Hit(Sosig s)
    {
        DamageCalculator_SosigDamage damage = default;
        damage.integrityDamage = damage.staggerDamage = damage.mustardLossInstant = damage.mustardBleed = damage.headTrauma = 10;
        s.ApplyDamageResistModifiers(ref damage);
        Log.Info($"  10 of each becomes: parts {damage.integrityDamage:0.0}, stagger {damage.staggerDamage:0.0}, mustard {damage.mustardLossInstant:0.0}, bleeding {damage.mustardBleed:0.0}, head {damage.headTrauma:0.0}");
        return damage.integrityDamage + damage.staggerDamage + damage.mustardLossInstant + damage.mustardBleed + damage.headTrauma;
    }

    public static void Run(Action<string, bool> check, Action<string, Vector3, Vector3> photo)
    {
        bool finished = false;
        GameLoop.After(Seconds - 0.2f, () => check("the tests of the weenies' help came to their end", finished));
        GamePlayer.Invincible = true;
        State[] friends = new State[rounds.Length], enemies = new State[rounds.Length];
        for (int i = 0; i < rounds.Length; i++)
        {
            int n = i;
            GameLoop.After(0.1f + i * Takes, () => Round(n, friends, enemies, photo));
        }
        GameLoop.After(rounds.Length * Takes, () =>
        {
            GamePlayer.Invincible = false;
            Judge(check, friends, enemies);
            finished = true;
        });
    }

    static Sosig Stand(float side, AIManager_Team team)
    {
        Vector3 ahead = GamePlayer.Facing, at = GamePlayer.Position + ahead * 3 + new Vector3(ahead.z, 0, -ahead.x) * side;
        Sosig made = GameSosigs.Spawn(GameSosigs.Find("SProfile_SoSecGuard_T1")!, GameWorld.StandingPlace(at, 1) ?? at, team, loot: false, facing: -ahead)!;
        GcHandle.KeepForever(made);
        return made;
    }

    static void Round(int n, State[] friends, State[] enemies, Action<string, Vector3, Vector3> photo)
    {
        (string kind, bool turn) = rounds[n];
        Sosig friend = Stand(-0.8f, Us), enemy = Stand(0.8f, Them);
        Vector3 up = new(0, 1.4f, 0);
        Weenie? weenie = null;
        WeenieModuleBuffing? module = null;
        if (kind != "")
        {
            Vector3 from = GamePlayer.Position + GamePlayer.Facing * 1.6f + up;
            weenie = GameWeenies.Spawn(GameWeenies.Find("WeenieBot_" + kind)!, from, turn ? Them : Us, GamePlayer.Facing)!;
            GcHandle.KeepForever(weenie);
            GameItems.KeepOutOfStorage(weenie.gameObject!);
            module = weenie.GetComponentInChildren<WeenieModuleBuffing>(true);
            if (module != null) GcHandle.KeepForever(module);
            if (kind == "Ammo") module!.BuffRange = 10;   // the game's own is 0, and then it helps nobody
        }
        string About() => weenie == null ? "no weenie" : !weenie.IsAlive() || weenie._isDestroyed ? "weenie gone" :
            $"{module?.Buff}, reach {module?.BuffRange}, protects {(weenie._protectedSosig is not { } p ? "nobody" : p.Ptr == friend.Ptr ? "the friend" : p.Ptr == enemy.Ptr ? "the enemy" : "another")}, threat {weenie.HasMainThreat}, aggro {weenie._isAggro}, {(weenie.transform!.position - friend.transform!.position - up).magnitude:0.0} m from the friend, {(weenie.transform.position - enemy.transform!.position - up).magnitude:0.0} m from the enemy";
        void Say(string when) => Log.Info($"{(kind == "" ? "nobody" : kind)}{(turn ? ", turned" : "")}, {when}: friend {Look(friend, module)}; enemy {Look(enemy, module)}; {About()}");

        GameLoop.After(0.6f, () =>
        {
            foreach (Sosig s in new[] { friend, enemy })
            {
                s.brain!.RemoveAllBehaviors();
                if (!Guns(s).Any()) Arm(s);
            }
        });
        GameLoop.After(1.2f, () => { Weaken(friend); Weaken(enemy); Say("weakened"); });
        GameLoop.After(4, () =>
        {
            Say("before the turn");
            if (turn) GameWeenies.SetTeam(weenie!, Us);
        });
        GameLoop.After(4.6f, () => { Weaken(friend); Weaken(enemy); });
        GameLoop.After(6, () =>
        {
            if (kind is "Healer" or "Ammo" && !turn) photo("weenie-" + kind.ToLowerInvariant(), GamePlayer.Position + new Vector3(0, 1.7f, 0), (friend.transform!.position + enemy.transform!.position) * 0.5f + new Vector3(0, 1.1f, 0));
        });
        GameLoop.After(8.6f, () =>
        {
            Say("at the end");
            if (module?.buffedSosigBeams is { Count: > 0 } beams && beams[0]?.transform is { } beam)
                Log.Info($"the beam {beam.name}: at {(beam.position - weenie!.transform!.position).magnitude:0.00} m from the weenie, size {beam.localScale}, thickness {module.BeamThickness}, along its z {beam.forward}, from weenie to friend {friend.body!.CoreLink!.transform!.position - weenie.transform.position}");
            (friends[n], enemies[n]) = (Look(friend, module), Look(enemy, module));
            (friends[n].Lost, enemies[n].Lost) = (Hit(friend), Hit(enemy));
            Log.Info($"the same hit took {friends[n].Lost:0.0} from the friend, {enemies[n].Lost:0.0} from the enemy");
            friend.DestroySosig(true, true);
            enemy.DestroySosig(true, true);
            if (weenie != null && weenie.IsAlive() && !weenie._isDestroyed) weenie.Destruct();
        });
    }

    static void Arm(Sosig s)
    {
        ItemDef? item = GameItems.With<ItemSosigHoldableDef>().FirstOrDefault(d => GameItems.Prefab(d)?.GetComponentInChildren<SosigGun>(true) != null);
        SosigHoldable? gun = item == null ? null : GameItems.Spawn(item, s.transform!.position + new Vector3(0, 1.2f, 0))?.GetComponentInChildren<SosigHoldable>(true);
        Log.Info($"it holds no gun; giving it {item?.name}");
        if (gun == null) return;
        GameItems.KeepOutOfStorage(gun.gameObject!);
        s.hands!.GetHand(true)!.Grab(gun);
    }

    static void Judge(Action<string, bool> check, State[] friends, State[] enemies)
    {
        int At(string kind, bool turn) => Array.IndexOf(rounds, (kind, turn));
        foreach (bool turn in new[] { false, true })
        {
            string how = turn ? "a turned" : "a friendly";
            (State f, State e, State none) = (friends[At("Healer", turn)], enemies[At("Healer", turn)], friends[0]);
            check($"{how} healer: friend's mustard {f.Mustard:0.0}, parts {f.Parts:0}; enemy's {e.Mustard:0.0}, {e.Parts:0}; without a weenie {none.Mustard:0.0}, {none.Parts:0}",
                f.Mustard + f.Parts > none.Mustard + none.Parts + 5 && e.Mustard + e.Parts < none.Mustard + none.Parts + 5);
            (f, e) = (friends[At("Shield", turn)], enemies[At("Shield", turn)]);
            check($"{how} shield: the same hit takes {f.Lost:0.0} from the friend, {e.Lost:0.0} from the enemy, {none.Lost:0.0} without a weenie", f.Lost < none.Lost * 0.9f && e.Lost > none.Lost * 0.9f);
            (f, e) = (friends[At("Ammo", turn)], enemies[At("Ammo", turn)]);
            check($"{how} ammo one: the friend's gun has {f.Rounds} rounds, the enemy's {e.Rounds}; without a weenie {none.Rounds}", none.Rounds == 1 && f.Rounds > 1 && (turn || e.Rounds == 1));
            (f, e) = (friends[At("Juicer_All", turn)], enemies[At("Juicer_All", turn)]);
            check($"{how} juicer: the friend's skills add up to {f.Skills}, the enemy's to {e.Skills}; without a weenie {none.Skills}", f.Skills > none.Skills && e.Skills == enemies[0].Skills);
        }
    }

    struct Mine
    {
        public float Healed, Lost, Steady, Pace, Away;
        public int Rounds;
        public bool Endless, Resist, Muscle, Left;
        public override readonly string ToString() => $"healed {Healed:0.0}, a hit of 10 took {Lost:0.0}, {Rounds} rounds, endless {Endless}, shield {Resist}, steady {Muscle} ({Steady:0.00}), pace {Pace:0.000}, {Away:0.0} m away; anything left after it stopped {Left}";
    }

    // GameWeenies.HelpPlayer: an enemy 6 m away becomes the player's. The first round is without one. That the game itself
    // does nothing for the player was seen in run 671.
    public static void Player(Action<string, bool> check, Action<string, Vector3, Vector3> photo)
    {
        bool finished = false;
        GameLoop.After(HelpSeconds - 0.2f, () => check("the tests of weenies that help the player came to their end", finished));
        string[] with = ["", "Healer", "Shield", "Juicer_All", "Ammo"];
        Mine[] got = new Mine[with.Length];
        float full = GamePlayer.MaxHealth, was = GamePlayer.Health;
        for (int i = 0; i < with.Length; i++)
        {
            int n = i;
            GameLoop.After(0.1f + n * PlayerTakes, () =>
            {
                H3Game.UnityEngine.GameObject made = GameItems.SpawnInFront(GameItems.Find("AK74")!, 0.8f)!;
                FirearmBase gun = made.GetComponentInChildren<FirearmBase>(true)!;
                GcHandle.KeepForever(gun);
                GameItems.KeepOutOfStorage(made);
                InteractionHand hand = H3Game.Footlong.Player.I!.RightInteractionHand!;
                if (Pc.Is) Pc.WakeHand(hand);
                GameGuns.AddMagazine(gun);
                Weenie? weenie = null;
                GameListener? help = null;
                if (n > 0)
                {
                    Vector3 at = GamePlayer.Position + GamePlayer.Facing * 6 + new Vector3(0, 2, 0);
                    weenie = GameWeenies.Spawn(GameWeenies.Find("WeenieBot_" + with[n])!, at, Them, GamePlayer.Position - at)!;
                    GcHandle.KeepForever(weenie);
                    GameItems.KeepOutOfStorage(weenie.gameObject!);
                }
                GameLoop.After(0.5f, () =>
                {
                    // Nobody squeezes the grip, and then the hand drops what it holds.
                    BoolTimer keep = hand.doNotDrop;
                    keep.Set(6.5f);
                    hand.doNotDrop = keep;
                    hand.ForceGrab(gun.interactable?.Root ?? gun.interactable, null, InteractionHand_GrabInput.Grip);
                    if (weenie != null) help = GameWeenies.HelpPlayer(weenie);
                    GamePlayer.Health = full * 0.5f;
                });
                foreach (float t in new[] { 0.4f, 1, 2, 3, 4, 5, 6 })
                    GameLoop.After(t, () =>
                    {
                        if (weenie != null && weenie.IsAlive()) Log.Info($"  {t} s: {weenie.transform!.position - GamePlayer.Head!.position} from the head, going to {weenie._destinationPoint - GamePlayer.Head.position}, guards {weenie._guardPoint - GamePlayer.Head.position}, speed {weenie._defaultSpeed} (now {weenie._currentSpeed}), {weenie._defaultBehavior}, threat {weenie.HasMainThreat}; in the hand {GameGuns.Held(ControllerHand.Right)?.name}");
                    });
                GameLoop.After(1.9f, () =>
                {
                    if (weenie == null || !weenie.IsAlive()) return;
                    Vector3 from = weenie.transform!.position, way = weenie._guardPoint - from;
                    H3Game.UnityEngine.RaycastHit wall = default;
                    bool any = H3Game.UnityEngine.Physics.Raycast(from, way, ref wall, way.magnitude, weenie.LM_Env.value);
                    Log.Info($"  in its way: {(any ? $"{wall.collider?.name} of {wall.collider?.transform?.root?.name}, {wall.distance:0.00} m ahead" : "nothing")}");
                });
                GameLoop.After(4, () => { if (n == 1) photo("weenie-helps", GamePlayer.Position + GamePlayer.Facing * 3 + new Vector3(0, 1.6f, 0), GamePlayer.Position + new Vector3(0, 1.4f, 0)); });
                GameLoop.After(6.5f, () =>
                {
                    float before = GamePlayer.Health;
                    H3Game.Footlong.Damage.DamageSummary hit = default;
                    (hit.amount, hit.position, hit.normal, hit.direction) = (10, GamePlayer.Head!.position, GamePlayer.Facing, -GamePlayer.Facing);
                    H3Game.Footlong.Player.I!.Damage(hit, true, true, false, true);
                    got[n] = new Mine
                    {
                        Healed = before - full * 0.5f, Lost = before - GamePlayer.Health,
                        Rounds = GameGuns.Rounds(gun), Endless = GameGuns.HasInfiniteAmmo(gun),
                        Resist = GamePlayer.HasEffect(PlayerEffect.DamageResist), Muscle = GamePlayer.HasEffect(PlayerEffect.MuscleMeat), Steady = gun.recoil?.GetMuscleMeatStrength() ?? -1, Pace = PlayerTests.Pace(),
                        Away = weenie != null && weenie.IsAlive() ? (weenie.transform!.position - GamePlayer.Head.position).magnitude : -1,
                    };
                    help?.Stop();
                });
                GameLoop.After(7.5f, () =>
                {
                    got[n].Left = GameGuns.HasInfiniteAmmo(gun) || GamePlayer.HasEffect(PlayerEffect.DamageResist) || GamePlayer.HasEffect(PlayerEffect.MuscleMeat);
                    Log.Info($"the player with {(n == 0 ? "nobody" : with[n])}: {got[n]}");
                    if (weenie != null && weenie.IsAlive() && !weenie._isDestroyed) weenie.Destruct();
                    H3Game.UnityEngine.Object.Destroy(gun.GetComponentInParent<CompoundRigidbody>(true)?.gameObject ?? made);
                    if (n < with.Length - 1) return;
                    GamePlayer.Health = was;
                    Mine none = got[0], healer = got[1], shield = got[2], juicer = got[3], ammo = got[4];
                    check($"a healer heals the player: {healer.Healed:0.0} in 6 s, without one {none.Healed:0.0}", healer.Healed is > 20 and < 35 && none.Healed < 1);
                    check($"a shield weakens a hit on the player: {shield.Lost:0.0}, without one {none.Lost:0.0}", none.Lost > 1 && MathF.Abs(shield.Lost - none.Lost / 2) < 1);
                    check($"an ammo one fills the player's gun: {ammo.Rounds} rounds, without one {none.Rounds}", none.Rounds == 0 && ammo.Rounds > 10 && ammo.Endless);
                    check($"a juicer makes the player steadier: {juicer.Steady:0.00}, without one {none.Steady:0.00}", juicer.Muscle && !none.Muscle && juicer.Steady != none.Steady);
                    if (none.Pace < 0.001f) Log.Warn("the stick doesn't move the player with these settings, so the juicer's speed isn't tested");
                    else check($"and faster: {juicer.Pace:0.000}, without one {none.Pace:0.000}", MathF.Abs(juicer.Pace / none.Pace - 1.3f) < 0.05f && MathF.Abs(healer.Pace / none.Pace - 1) < 0.02f);
                    check($"they come along: {string.Join(", ", got.Skip(1).Select(g => $"{g.Away:0.0}"))} m from the player", got.Skip(1).All(g => g.Away is > 0 and < 3));
                    check("each gives only its own help, and nothing is left when it stops", got.All(g => !g.Left) && healer is { Endless: false, Resist: false, Muscle: false } && shield is { Endless: false, Muscle: false } && juicer is { Endless: false, Resist: false } && ammo is { Resist: false, Muscle: false });
                    finished = true;
                });
            });
        }
    }
}
