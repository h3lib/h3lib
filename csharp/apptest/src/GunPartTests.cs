using System;
using System.Collections.Generic;
using System.Linq;
using H3Game.Footlong;
using H3Game.Footlong.Content;
using H3Game.Footlong.FirearmModules;
using H3Lib;
using H3Lib.Unity;
using UnityEngine = H3Game.UnityEngine;
using Pose = H3Game.UnityEngine.Pose;

namespace AppTest;

// The guide's guesses about the parts inside guns: chamber, magazine, trigger, selector, bolt and gas port.
static class GunPartTests
{
    static Action<string, bool> check = null!;
    static readonly List<UnityEngine.GameObject> spawned = [];

    public static void Run(Action<string, bool> c)
    {
        check = c;
        GameTask.Run(Tests);
    }

    static T Keep<T>(T thing) where T : Il2CppObject
    {
        GcHandle.KeepForever(thing);
        return thing;
    }

    static FirearmBase SpawnAK(out Magazine magazine)
    {
        UnityEngine.GameObject made = Keep(GameItems.SpawnInFront(GameItems.Find("ak74")!, 1)!);
        spawned.Add(made);
        FirearmBase gun = Keep(made.GetComponentInChildren<FirearmBase>()!);
        Magazine? mag = GameGuns.AddMagazine(gun);
        if (mag == null) throw new InvalidOperationException("no magazine for the AK");
        magazine = Keep(mag);
        if (magazine.gameObject is { } go) spawned.Add(go);
        return gun;
    }

    static async GameTask Tests()
    {
        try
        {
            FirearmBase gun = SpawnAK(out Magazine magazine);
            await Parts(gun, magazine);
            GameGuns.Restore(gun);
            RoundHolderTest();
            ContainerTest();
            RevolverTest();
        }
        catch (Exception e)
        {
            Log.Error("gun part guesses", e);
            check($"gun parts: {e.Message}", false);
        }
        finally
        {
            for (int i = spawned.Count - 1; i >= 0; i--)
                if (spawned[i] != null) UnityEngine.Object.Destroy(spawned[i]);
            spawned.Clear();
        }
    }

    static async GameTask Parts(FirearmBase gun, Magazine magazine)
    {
        Barrel barrel = gun.GetBarrel(0)!;
        Chamber chamber = barrel.chamber!;
        SelfLoadingFirearm self = gun.GetComponent<SelfLoadingFirearm>()!;
        CyclicBolt bolt = gun.GetCyclicBolt(0)!;

        int filled = GameGuns.FillUp(gun);
        RoundData? live = chamber.LoadedRound();
        bool liveLoaded = chamber.Loaded();
        Log.Info($"chamber: filled {filled}, Loaded {liveLoaded}, round {live?.def?.name}, fired {live?.fired}");
        check("Chamber.Loaded is true with a round", liveLoaded && live is { fired: false });
        if (live != null)
        {
            live.fired = true;
            chamber.OnContentsChanged();
            bool spentLoaded = chamber.Loaded();
            Log.Info($"chamber with a spent case: Loaded {spentLoaded}, rounds in its holder {chamber.roundHolder?.RoundCount()}");
            check("Chamber.Loaded counts a spent case too", spentLoaded);
            live.fired = false;
            chamber.OnContentsChanged();
        }

        Pose pose = default;
        RoundData? viaMagazine = magazine.GetRound(0, ref pose);
        RoundData? viaHolder = magazine.RoundHolder?.GetRound(0);
        Log.Info($"Magazine.GetRound(0): {viaMagazine?.def?.name}, same as RoundHolder.GetRound(0) {viaMagazine?.Ptr == viaHolder?.Ptr}, at {pose.position}");
        check("Magazine.GetRound(0) is the next round", viaMagazine != null && viaMagazine.Ptr == viaHolder?.Ptr);

        GameGuns.SetMode(gun, FireMode.SemiAuto);
        gun.SetHammerCocked(true);
        bool canBefore = gun.CanPullTrigger();
        GameListener block = gun.ListenCanPullTriggerCheck(c => c.Value = false);
        bool canBlocked = gun.CanPullTrigger();
        block.Stop();
        bool canAfter = gun.CanPullTrigger();
        Log.Info($"CanPullTrigger: before {canBefore}, with a listener setting false {canBlocked}, stopped {canAfter}");
        check("CanPullTriggerCheck: a listener can block the trigger", canBefore && !canBlocked && canAfter);

        await Selector(gun, self);

        GameGuns.FillUp(gun);
        GameGuns.SetMode(gun, FireMode.SemiAuto);
        gun.SetHammerCocked(true);
        // At a tenth of the speed: a normal cycle is only a few frames long, and the differences one or two.
        GameGuns.SetFireRate(gun, 0.1f);
        float mass = bolt.mass;
        List<Shot> normal = await FireSlow(gun, bolt, barrel);
        check("SetBoltMass", GameGuns.SetBoltMass(gun, 0.5f) && bolt.mass == mass * 0.5f && GameGuns.BoltMass(gun) == 0.5f);
        List<Shot> light = await FireSlow(gun, bolt, barrel);
        GameGuns.SetBoltMass(gun, 2);
        List<Shot> heavy = await FireSlow(gun, bolt, barrel);
        GameGuns.SetBoltMass(gun, 1);
        CyclicBolt_Spring spring = bolt.mainSpring!;
        float stiff = spring.springConstant;
        GameGuns.FillUp(gun);
        check("SetSpring", GameGuns.SetSpring(gun, 2) && spring.springConstant == stiff * 2 && GameGuns.Spring(gun) == 2);
        List<Shot> stiffer = await FireSlow(gun, bolt, barrel);
        float gas = barrel.gasPortFactor;
        GameGuns.SetFireRate(gun, 1);
        GameGuns.SetSpring(gun, 1);
        check("SetGas", GameGuns.SetGas(gun, 0) && barrel.gasPortFactor == 0 && GameGuns.Gas(gun) == 0);
        Shot noGas = await FireAndWatch(gun, bolt, barrel);
        // Restore has to undo all three.
        GameGuns.SetBoltMass(gun, 3);
        GameGuns.SetSpring(gun, 3);
        GameGuns.Restore(gun);
        Log.Info($"bolt mass {mass} ({bolt.MassGrams:0.0} g), a frame is {UnityEngine.Time.deltaTime:0.000}s");
        Log.Info($"normal: {string.Join("; ", normal)}");
        Log.Info($"half: {string.Join("; ", light)}");
        Log.Info($"double: {string.Join("; ", heavy)}");
        Log.Info($"spring {stiff}, doubled: {string.Join("; ", stiffer)}");
        check("CyclicBolt.mainSpring: a stiffer one closes faster", stiffer.All(s => s.Loaded && s.Cycle > 0) && stiffer.Max(s => s.Cycle) < normal.Min(s => s.Cycle));
        check("CyclicBolt.mass: a lighter bolt cycles faster", light.All(s => s.Loaded && s.Cycle > 0) && light.Max(s => s.Cycle) < normal.Min(s => s.Cycle));
        check("CyclicBolt.mass: a heavier bolt cycles slower", heavy.All(s => s.Loaded) && heavy.Min(s => s.Cycle) > normal.Max(s => s.Cycle));
        Log.Info($"gas port {barrel.hasGasPort}, factor {gas}: no gas {noGas}");
        check("Barrel.gasPortFactor: no gas stops the bolt cycling or loading", noGas.MaxPos < normal.Min(s => s.MaxPos) * 0.5f || !noGas.Loaded);
        check("the AK's parts are put back", bolt.mass == mass && barrel.gasPortFactor == gas && spring.springConstant == stiff);
        await Again(gun, self, barrel);
    }

    // The shot without gas left its case in the chamber.
    static async GameTask Again(FirearmBase gun, SelfLoadingFirearm self, Barrel barrel)
    {
        Chamber chamber = barrel.chamber!;
        RoundData? spent = chamber.LoadedRound();
        if (spent is not { fired: true })
        {
            check("a spent case to use again", false);
            return;
        }
        float spentLength = spent.GetLength();
        spent.fired = false;
        chamber.OnContentsChanged();
        float liveLength = spent.GetLength();
        gun.SetHammerCocked(true);
        await GameTask.Seconds(0.2f);
        FireControlGroup_FCGHammer? hammer = self.fireControlGroup?.Hammer;
        float cocked = hammer?.PosNrm ?? -1;
        bool live = GameGuns.IsLoaded(gun);
        gun.Fire(chamber, barrel);
        bool firedAgain = spent.fired;
        gun.SetHammerCocked(false);
        await GameTask.Seconds(0.2f);
        float down = hammer?.PosNrm ?? -1;
        bool still = gun.IsCocked();
        hammer?.SetPosition(0);
        float moved = hammer?.PosNrm ?? -1;
        await GameTask.Seconds(0.2f);
        float later = hammer?.PosNrm ?? -1;
        bool cockedAfter = gun.IsCocked();
        gun.SetHammerCocked(true);
        await GameTask.Seconds(0.2f);
        bool cockedAgain = gun.IsCocked();
        float up = hammer?.PosNrm ?? -1;
        Log.Info($"used again: live {live}, fired after the shot {firedAgain}; length live {liveLength}, spent {spentLength}; hammer cocked {cocked:0.00}");
        Log.Info($"SetHammerCocked(false): {down:0.00}, IsCocked {still}; SetPosition(0): {moved:0.00}, later {later:0.00}, IsCocked {cockedAfter}; cocked again {up:0.00}, IsCocked {cockedAgain}");
        check("RoundData.fired: false makes a case live, and it shoots again", live && firedAgain);
        check("SetHammerCocked(false) leaves the AK's hammer up", down == cocked && still);
        check("FCGHammer.SetPosition moves the hammer, but IsCocked stays true; SetHammerCocked(true) puts it up again", later < 0.1f && cockedAfter && cockedAgain && up == cocked);
    }

    static void RevolverTest()
    {
        ItemDef item = GameItems.With<ItemFirearmDef>().First(i => i.GetProperty<ItemFirearmDef>()!.Action is H3Game.Footlong.Content.TagFirearmAction.DoubleActionRevolver);
        UnityEngine.GameObject made = Keep(GameItems.SpawnInFront(item, 1)!);
        spawned.Add(made);
        Revolver revolver = Keep(made.GetComponentInChildren<Revolver>()!);
        Revolver_RevolverCylinder cylinder = revolver.Cylinder!;
        Chamber[] chambers = cylinder.chambers!.Select(c => c!).ToArray();
        GameGuns.FillUp(revolver);
        RoundData round = chambers[0].LoadedRound()!;
        round.fired = true;
        Round? dropped = cylinder.EjectRound(1, 0, 0, round.GetLength());
        if (dropped?.gameObject is { } go) spawned.Add(Keep(go));
        int left = chambers.Count(c => c.Loaded());
        Log.Info($"{item.name}: EjectRound(1) gave {dropped?.name}, {left} of {chambers.Length} chambers left");
        check("RevolverCylinder.EjectRound empties one chamber and drops the round", dropped != null && left == chambers.Length - 1 && !chambers[1].Loaded());

        round.fired = false;
        revolver.LoadAllChambers(round);
        int same = chambers.Count(c => c.LoadedRound()?.Ptr == round.Ptr);
        Log.Info($"LoadAllChambers: {chambers.Count(c => c.Loaded())} of {chambers.Length} loaded, {same} with the very same round");
        check("Revolver.LoadAllChambers fills every chamber", chambers.All(c => c.LoadedRound() is { fired: false }));

        ItemDef? kind = round.def;
        ItemDef? loader = GameItems.All.FirstOrDefault(i => i.name?.Contains("speedloader", StringComparison.OrdinalIgnoreCase) == true);
        if (loader == null || GameItems.SpawnInFront(loader, 1) is not { } loaderObject)
        {
            Log.Info("NOT TESTED: no speedloader");
            return;
        }
        spawned.Add(Keep(loaderObject));
        RevolverSpeedloader? speed = loaderObject.GetComponentInChildren<RevolverSpeedloader>();
        if (speed == null)
        {
            Log.Info($"NOT TESTED: {loader.name} has no RevolverSpeedloader");
            return;
        }
        int Held() => speed.LoadableRoundHolders!.Sum(h => h.RoundHolder?.RoundCount() ?? 0);
        bool some = speed.LoadWithRound(kind, 2);
        int two = Held();
        bool more = speed.LoadWithRound(kind, 3);
        Log.Info($"{loader.name}: LoadWithRound(2) of {kind?.name} {some} -> {two}; then 3 {more} -> {Held()}");
        check("RevolverSpeedloader.LoadWithRound puts that many in an empty one", some && two == 2);

        int empty = Held();
        bool usual = speed.LoadWithDefaultRound(loader);
        int filled = Held();
        Log.Info($"with {empty} rounds: LoadWithDefaultRound {usual} -> {filled}");
        check("RevolverSpeedloader.LoadWithDefaultRound fills it", usual && filled > empty && filled > 3);
    }

    static void ContainerTest()
    {
        FirearmBase gun = SpawnAK(out Magazine magazine);
        bool usual = RoundContainerUtil.TryLoadRoundContainerWithDefaultRound(magazine.gameObject, GameItems.Of(magazine.gameObject!));
        int full = magazine.RoundCount();
        ItemDef? kind = magazine.RoundHolder?.GetRound(0)?.def;
        bool some = RoundContainerUtil.TryLoadRoundContainer(magazine.gameObject, kind, 3);
        int three = magazine.RoundCount();
        Log.Info($"RoundContainerUtil: usual {usual} -> {full} of {kind?.name}; three {some} -> {three}");
        check("RoundContainerUtil.TryLoadRoundContainerWithDefaultRound fills a magazine", usual && full == magazine.RoundContainers![0]!.Capacity);
        check("RoundContainerUtil.TryLoadRoundContainer loads that many", some && three == 3);
    }

    static async GameTask Selector(FirearmBase gun, SelfLoadingFirearm self)
    {
        FireControlGroup_FCGSelector? selector = self.fireControlGroup?.selectors?.selectors?.FirstOrDefault(s => (s?.selectorPositions?.Length ?? 0) > 1);
        if (selector == null)
        {
            check("a fire selector with several positions", false);
            return;
        }
        FireControlGroup_SelectorPositionType[] positions = selector.selectorPositions!.Select(p => p!.type).ToArray();
        string State() => $"index {selector.CurIndex} ({selector.CurPosition?.type}), pos {selector.PosNrm:0.00}, moving {selector.Moving}";
        Log.Info($"selector positions: {string.Join(", ", positions)}; at {State()}");

        selector.SetPositionDirect(0f);
        Log.Info($"SetPositionDirect(0) -> {State()}");
        check("FCGSelector.SetPositionDirect jumps to the first position", selector.CurIndex == 0 && selector.CurPosition?.type == positions[0]);

        selector.SetPositionDirect(positions.Length - 1);
        Log.Info($"SetPositionDirect({positions.Length - 1}) -> {State()}");
        check("FCGSelector.SetPositionDirect jumps to the last position", selector.CurIndex == positions.Length - 1 && selector.CurPosition?.type == positions[^1]);

        bool started = selector.SetTargetPosition(Input_XRHand.Right, 0f, true);
        await GameTask.Until(() => !selector.Moving, 1.5f);
        Log.Info($"SetTargetPosition(0) returned {started} -> {State()}");
        check("FCGSelector.SetTargetPosition moves to the first position", started && selector.CurIndex == 0 && selector.CurPosition?.type == positions[0]);

        bool stepped = selector.IncrementPosition(Input_XRHand.Right, true);
        await GameTask.Until(() => !selector.Moving, 1.5f);
        Log.Info($"IncrementPosition returned {stepped} -> {State()}");
        check("FCGSelector.IncrementPosition moves one position on", stepped && selector.CurIndex == 1 && selector.CurPosition?.type == positions[1]);

        GameGuns.SetMode(gun, FireMode.SemiAuto);
        Log.Info($"after SetMode(SemiAuto): {State()}");
    }

    sealed class Shot
    {
        public float Start, Cycle, MaxPos, EndPos;
        public bool Loaded;
        public bool? Spent;
        public int Rounds;

        public override string ToString() => $"cycle {Cycle:0.000}s, peak {MaxPos:0.00}, end {EndPos:0.00}, loaded {Loaded}, chamber fired {Spent}, {Rounds} rounds";
    }

    static async GameTask<List<Shot>> FireSlow(FirearmBase gun, CyclicBolt bolt, Barrel barrel)
    {
        var shots = new List<Shot>();
        for (int i = 0; i < 2; i++) shots.Add(await FireAndWatch(gun, bolt, barrel, 1.8f));
        return shots;
    }

    static async GameTask<Shot> FireAndWatch(FirearmBase gun, CyclicBolt bolt, Barrel barrel, float seconds = 0.8f)
    {
        var shot = new Shot();
        GameTimer timer = GameLoop.Every(0, () =>
        {
            float p = bolt.PosNrm;
            if (p > shot.MaxPos) shot.MaxPos = p;
            if (p > 0.02f) shot.Cycle = UnityEngine.Time.time - shot.Start;
            shot.EndPos = p;
        });
        shot.Start = UnityEngine.Time.time;
        gun.Fire(barrel.chamber, barrel);
        await GameTask.Seconds(seconds);
        timer.Stop();
        shot.Rounds = GameGuns.Rounds(gun);
        shot.Loaded = GameGuns.IsLoaded(gun);
        shot.Spent = barrel.chamber!.LoadedRound()?.fired;
        return shot;
    }

    static void RoundHolderTest()
    {
        FirearmBase full = SpawnAK(out Magazine fullMag);
        int filled = GameGuns.FillUp(full);
        int capacity = fullMag.RoundContainers![0]!.Capacity;
        int count = fullMag.RoundCount();

        FirearmBase other = SpawnAK(out Magazine otherMag);
        GameGuns.FillUp(other);
        RoundData? extra = otherMag.RoundHolder!.RemoveRound(true);
        if (extra == null)
        {
            check("a spare round from another magazine", false);
            return;
        }
        bool tried = fullMag.RoundHolder!.TryLoadRound(extra);
        int afterTry = fullMag.RoundCount();
        fullMag.RoundHolder.LoadRound(extra, fullMag.RoundCount());
        int afterLoad = fullMag.RoundCount();
        Log.Info($"magazine {count}/{capacity} (filled {filled}): TryLoadRound {tried} -> {afterTry}; LoadRound -> {afterLoad}");
        check("RoundHolder.TryLoadRound refuses a full magazine", !tried && afterTry == count);
        check("RoundHolder.LoadRound ignores capacity", afterLoad == count + 1);
    }
}
