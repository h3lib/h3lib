// Checks the code that reads and writes settings files. Exit code 1 if something fails.
// Usage: dotnet run --project tools/check-config
using System.Text;
using System.Threading;
using System;
using System.IO;
using H3Lib;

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
