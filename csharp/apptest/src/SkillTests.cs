using System;
using System.Linq;
using H3Lib;
using H3Lib.Unity;
using H3Game.Footlong;
using H3Game.Footlong.Content;

namespace AppTest;

// GameSosigs.SetSkill: for one Sosig and for a kind. Another one of the same or another kind is there to compare with.
static class SkillTests
{
    public static void Run(Action<string, bool> check)
    {
        SosigProfile guard = GameSosigs.Find("SProfile_SoSecGuard_T1")!, other = GameSosigs.Find("SProfile_Greydog_Fast")!;
        Sosig Make(SosigProfile kind, float side)
        {
            Sosig made = GameSosigs.Spawn(kind, GamePlayer.Position + new Vector3(side, 0.2f, 1.5f), AIManager_Team.Friendly, loot: false)!;
            GcHandle.KeepForever(made);
            return made;
        }
        static int Grit(Sosig s) => s.GetStat(SosigStats.Grit);

        Sosig one = Make(guard, 1.5f), two = Make(guard, -1.5f), dog = Make(other, 2.5f);
        GameLoop.After(0.5f, () =>
        {
            int normal = Grit(one), nerve = one.GetStat(SosigStats.Nerve), dogs = Grit(dog), want = normal == 9 ? 8 : 9, kinds = want - 2;
            GameListener first = GameSosigs.SetSkill(one, SosigStats.Grit, want);
            check($"one Sosig's grit: {normal}, set to {want}: {Grit(one)}; its nerve {nerve}, then {one.GetStat(SosigStats.Nerve)}; the other one's grit {Grit(two)}",
                Grit(one) == want && one.GetStat(SosigStats.Nerve) == nerve && Grit(two) == normal);
            first.Stop();
            check($"stopped: {Grit(one)}", Grit(one) == normal);

            GameListener all = GameSosigs.SetSkill(guard, SosigStats.Grit, kinds);
            GameLoop.After(1.2f, () =>
            {
                Sosig late = Make(guard, 0);
                GameLoop.After(0.5f, () =>
                {
                    check($"a kind's grit set to {kinds}: {Grit(one)}, {Grit(two)}, one made later {Grit(late)}; another kind {dogs}, then {Grit(dog)}; the kind itself {guard.Stats.Asset?.Grit}",
                        Grit(one) == kinds && Grit(two) == kinds && Grit(late) == kinds && Grit(dog) == dogs && guard.Stats.Asset?.Grit == normal);
                    all.Stop();
                    check($"stopped for the kind: {Grit(one)}, {Grit(two)}, {Grit(late)}", new[] { one, two, late }.All(s => Grit(s) == normal));
                    foreach (Sosig s in new[] { one, two, late, dog }) s.DestroySosig(true, true);
                });
            });
        });
    }
}
