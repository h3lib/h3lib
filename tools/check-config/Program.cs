// Checks the code that reads and writes settings files. Exit code 1 if something fails.
// Usage: dotnet run --project tools/check-config [-- <a .cfg file to try> ...]   (works on copies)
using System.Text;
using System.Threading;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using H3Lib;
using Tweakr;

int failed = 0;
void Check(string what, bool ok)
{
    if (!ok) failed++;
    Console.WriteLine($"{(ok ? "ok    " : "FAILED")} {what}");
}

string dir = Directory.CreateTempSubdirectory("check-config").FullName;
string Temp(string name, string text)
{
    string path = Path.Combine(dir, name);
    File.WriteAllBytes(path, Encoding.UTF8.GetBytes(text));
    return path;
}
Setting Of(string key, string value, string comment = "") => Setting.Of(key, value, comment);

// --- CfgFile ---
string text = "\uFEFF# head\r\n\r\nany_round=1      # note, 0 = off\r\n  speed =  2.5\r\nname=Tom # 1\r\ncolor=#ff0000\r\nempty=\r\nany_round=0 # twice\r\nlast=7";
var cfg = new CfgFile(Temp("a.cfg", text));
List<Setting> read = cfg.Read();
Check("reads: " + string.Join(" ", read.Select(s => $"[{s.Key}|{s.Value}|{s.Comment}]")),
    string.Join(";", read.Select(s => $"{s.Key}|{s.Value}|{s.Comment}")) ==
    "any_round|1|note, 0 = off;speed|2.5|;name|Tom|1;color|#ff0000|;empty||;any_round|0|twice;last|7|");
foreach (Setting s in read.Where(s => s.Key != "any_round")) cfg.Set(s.Key, s.Value);
Check("setting the same values changes nothing", File.ReadAllText(Path.Combine(dir, "a.cfg"), new UTF8Encoding(false)).TrimStart('\uFEFF') == text.TrimStart('\uFEFF')
    && File.ReadAllBytes(Path.Combine(dir, "a.cfg")).SequenceEqual(Encoding.UTF8.GetBytes(text)));
cfg.Set("speed", "3"); cfg.Set("any_round", "1"); cfg.Set("last", "8"); cfg.Set("empty", "x");
Check("changes only the values", File.ReadAllBytes(Path.Combine(dir, "a.cfg")).SequenceEqual(Encoding.UTF8.GetBytes(
    text.Replace("2.5", "3").Replace("any_round=0", "any_round=1").Replace("last=7", "last=8").Replace("empty=", "empty=x"))));

Check("switch", Of("a", "1").Kind == Kind.Switch && Of("a", "1").Flipped == "0" && Of("a", "off").Flipped == "on" && Of("a", "True").Flipped == "false");
Check("range", Of("a", "100", "percent (0–300)") is { Kind: Kind.Range, Min: 0, Max: 300, ZeroOr: false } r && r.Snap(152) == 150 && r.Snap(299) == 300);
Check("range with 0", Of("a", "0", "0 = as fast as it can; else at most (120–1200)") is { Kind: Kind.Range, ZeroOr: true } z
    && z.Snap(30) == 0 && z.Snap(70) == 120 && z.Snap(604) == 600 && z.Snap(1200) == 1200);
Check("value outside its range is a number", Of("a", "500", "(0–300)").Kind == Kind.Number);
Check("choice", Of("a", "2", "2 = all, 1 = some, 0 = none") is { Kind: Kind.Choice } c && string.Join(",", c.Options) == "0,1,2");
Check("number", Of("a", "20", "(0 = none)").Kind == Kind.Number && Of("a", "20").Stepped(1) == "21" && Of("a", "150").Stepped(-1) == "140"
    && Of("a", "0.5").Stepped(1) == "0.6" && Of("a", "0.05").Stepped(-1) == "0" && Of("a", "-3").Stepped(1) == "-2");
Check("text", Of("a", "127.0.0.1").Kind == Kind.Text && Of("a", "").Kind == Kind.Text);

// --- Config.Shared ---
string shared = Temp("b.cfg", "# keep\na = 1\nb=2\n");
Config one = Config.Shared(shared);
int told = 0;
one.Watch("a", () => { told++; return true; });
one.Set("b", 3);
Thread.Sleep(900);
Check("saves, keeps comments", File.ReadAllText(shared) == "# keep\na = 1\nb=3\n" && told == 0);
File.WriteAllText(shared, "# keep\na = 5\nb=3\nc=9\n");
Thread.Sleep(1100);
Check("notices a change", Config.Shared(shared).GetInt("a", 0) == 5 && told == 1 && one.GetInt("c", 0) == 9);
File.WriteAllText(shared, "# new\na = 6\nb=3\n");
one.Set("b", 4);
Thread.Sleep(900);
Check("saving keeps what others wrote", File.ReadAllText(shared) == "# new\na = 6\nb=4\n" && told == 2);

// --- real files ---
foreach (string path in args)
{
    string copy = Path.Combine(dir, Path.GetFileName(path));
    File.Copy(path, copy, true);
    var file = new CfgFile(copy);
    List<Setting> all = file.Read();
    foreach (Setting s in all) file.Set(s.Key, s.Value);
    Check($"{Path.GetFileName(path)}: {all.Count} settings, unchanged by setting the same values", File.ReadAllBytes(copy).SequenceEqual(File.ReadAllBytes(path)));
    foreach (Setting s in all) Console.WriteLine($"         {s.Kind,-7} {s.Key} {(s.Kind == Kind.Range ? $"{(s.ZeroOr ? "0 or " : "")}{s.Min}..{s.Max}" : string.Join("/", s.Options))}");
}

Directory.Delete(dir, true);
Console.WriteLine(failed == 0 ? "all ok" : $"{failed} failed");
return failed == 0 ? 0 : 1;

namespace H3Lib
{
    static class Log
    {
        public static void Error(string what, Exception e) => Console.WriteLine($"error: {what}: {e}");
    }
}
