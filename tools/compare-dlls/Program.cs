// Compares metadata\h3dump.json (the Quest game) with the DLLs of a Mono build, such as RETUBED. Usage: dotnet run -- <h3dump.json> <...\RETUBED_Data\Managed>
using System.Collections.Immutable; using System.Reflection; using System.Reflection.Metadata; using System.Reflection.PortableExecutable; using System.Text.Json;
// our dump against RETUBED's DLLs: classes, fields, methods, enum values, order of struct fields
string N(string s) => System.Text.RegularExpressions.Regex.Replace(s.Replace('+', '.').Replace('/', '.').Replace(" ", ""), "`\\d+", "");
var dump = JsonDocument.Parse(File.ReadAllBytes(args[0])).RootElement.GetProperty("classes");
var pc = new Dictionary<string, (string asm, Dictionary<string, string> fields, HashSet<string> methods, HashSet<string> names, Dictionary<string, string> consts, List<string> order)>();
foreach (string f in Directory.GetFiles(args[1], "*.dll"))
{
    using var pe = new PEReader(File.OpenRead(f)); if (!pe.HasMetadata) continue;
    var r = pe.GetMetadataReader(); var names = new Names();
    foreach (var h in r.TypeDefinitions)
    {
        var t = r.GetTypeDefinition(h); string full = Names.Full(r, h);
        var ctx = (t.GetGenericParameters().Select(g => r.GetString(r.GetGenericParameter(g).Name)).ToArray(), Array.Empty<string>());
        var fields = new Dictionary<string, string>(); var consts = new Dictionary<string, string>(); var order = new List<string>();
        foreach (var fh in t.GetFields())
        {
            var fd = r.GetFieldDefinition(fh); string n = r.GetString(fd.Name); fields[n] = N(fd.DecodeSignature(names, ctx));
            if ((fd.Attributes & FieldAttributes.Static) == 0) order.Add(n);
            if (!fd.GetDefaultValue().IsNil) { var c = r.GetConstant(fd.GetDefaultValue()); consts[n] = r.GetBlobReader(c.Value).ReadConstant(c.TypeCode)?.ToString() ?? "null"; }
        }
        var ms = new HashSet<string>(); var mn = new HashSet<string>();
        foreach (var mh in t.GetMethods())
        {
            var m = r.GetMethodDefinition(mh); string n = r.GetString(m.Name); mn.Add(n);
            var c2 = (ctx.Item1, m.GetGenericParameters().Select(g => r.GetString(r.GetGenericParameter(g).Name)).ToArray());
            ms.Add(n + "(" + string.Join(",", m.DecodeSignature(names, c2).ParameterTypes.Select(p => N(p).TrimEnd('&'))) + ")");
        }
        pc[N(full)] = (Path.GetFileName(f), fields, ms, mn, consts, order);
    }
}
var totals = new SortedDictionary<string, int[]>(); var missing = new List<string>(); var examples = new Dictionary<string, List<string>>();
void Ex(string k, string v) { if (!examples.TryGetValue(k, out var l)) examples[k] = l = []; l.Add(v); }
var byName = dump.EnumerateArray().ToList();
foreach (var c in byName)
{
    string asm = c.GetProperty("asm").GetString()!; if (!(asm.StartsWith("Footlong") || asm.StartsWith("UnityEngine") || asm == "Unity.InputSystem.dll")) continue;
    string g = asm.StartsWith("Footlong") ? "1 the game" : asm.StartsWith("UnityEngine") ? "2 Unity" : "3 input";
    string ns = c.GetProperty("ns").GetString()!, name = c.GetProperty("name").GetString()!; if (name.Contains('<')) continue;
    string full = N(c.TryGetProperty("declaring", out var d) ? d.GetString() + "." + name : ns == "" ? name : ns + "." + name);
    if (full.Contains('<')) continue;
    if (!totals.TryGetValue(g, out var t)) totals[g] = t = new int[12]; t[0]++;
    if (!pc.TryGetValue(full, out var p) ) { t[1]++; Ex(g + " class missing", full); continue; }
    string kind = c.GetProperty("kind").GetString()!;
    foreach (var f in c.TryGetProperty("fields", out var fs) ? fs.EnumerateArray().ToArray() : [])
    {
        string n = f.GetProperty("name").GetString()!; t[2]++;
        if (!p.fields.TryGetValue(n, out var pt)) { t[3]++; Ex(g + " field missing", full + "." + n); continue; }
        if (kind == "enum") { if (f.TryGetProperty("value", out var v) && p.consts.GetValueOrDefault(n) != v.ToString()) { t[10]++; Ex(g + " enum value differs", $"{full}.{n} {v} / {p.consts.GetValueOrDefault(n)}"); } continue; }
        string ot = N(f.GetProperty("type").GetProperty("name").GetString()!); if (ot != pt) { t[4]++; Ex(g + " field type differs", $"{full}.{n}: {ot} / {pt}"); }
    }
    foreach (var m in c.TryGetProperty("methods", out var mm) ? mm.EnumerateArray().ToArray() : [])
    {
        string n = m.GetProperty("name").GetString()!; if (n.Contains('<')) continue; t[5]++;
        var ps = m.TryGetProperty("params", out var pp) ? pp.EnumerateArray().Select(x => N((x.TryGetProperty("type", out var ty) ? ty : x).GetProperty("name").GetString()!).TrimEnd('&')) : [];
        string sig = n + "(" + string.Join(",", ps) + ")";
        if (p.methods.Contains(sig)) continue;
        if (p.names.Contains(n)) { t[7]++; Ex(g + " method differs", full + "." + sig + "  /  " + string.Join(" ", p.methods.Where(x => x.StartsWith(n + "(")))); } else { t[6]++; Ex(g + " method missing", full + "." + sig); }
    }
    if (kind == "struct")
    {
        t[8]++;
        var order = c.GetProperty("fields").EnumerateArray().Where(f => !(f.TryGetProperty("static", out var s) && s.GetBoolean())).OrderBy(f => f.TryGetProperty("offset", out var o) ? o.GetInt32() : 0).Select(f => f.GetProperty("name").GetString()!).ToList();
        if (!order.SequenceEqual(p.order)) { t[9]++; Ex(g + " struct order differs", full); }
    }
}
foreach (var (g, t) in totals) Console.WriteLine($"{g}: {t[0]} classes, {t[1]} missing | {t[2]} fields, {t[3]} missing, {t[4]} other type | {t[5]} methods, {t[6]} missing, {t[7]} other parameters | {t[8]} structs, {t[9]} other order | {t[10]} enum values differ");
foreach (var (k, l) in examples.OrderBy(x => x.Key)) { Console.WriteLine($"-- {k} ({l.Count})"); foreach (var x in l.Take(k.StartsWith("1") ? 14 : 6)) Console.WriteLine("   " + (x.Length > 230 ? x[..230] : x)); }
File.WriteAllLines("differences.txt", examples.OrderBy(x => x.Key).SelectMany(x => x.Value.Select(v => x.Key + "\t" + v)));

class Names : ISignatureTypeProvider<string, (string[] t, string[] m)>
{
    public static string Full(MetadataReader r, TypeDefinitionHandle h) { var t = r.GetTypeDefinition(h); string n = r.GetString(t.Name); if (!t.GetDeclaringType().IsNil) return Full(r, t.GetDeclaringType()) + "." + n; string s = r.GetString(t.Namespace); return s == "" ? n : s + "." + n; }
    public string GetTypeFromDefinition(MetadataReader r, TypeDefinitionHandle h, byte k) => Full(r, h);
    public string GetTypeFromReference(MetadataReader r, TypeReferenceHandle h, byte k) { var t = r.GetTypeReference(h); string n = r.GetString(t.Name); if (t.ResolutionScope.Kind == HandleKind.TypeReference) return GetTypeFromReference(r, (TypeReferenceHandle)t.ResolutionScope, 0) + "." + n; string s = r.GetString(t.Namespace); return s == "" ? n : s + "." + n; }
    public string GetTypeFromSpecification(MetadataReader r, (string[] t, string[] m) c, TypeSpecificationHandle h, byte k) => r.GetTypeSpecification(h).DecodeSignature(this, c);
    public string GetPrimitiveType(PrimitiveTypeCode c) => "System." + c;
    public string GetSZArrayType(string e) => e + "[]"; public string GetArrayType(string e, ArrayShape s) => e + "[" + new string(',', s.Rank - 1) + "]";
    public string GetByReferenceType(string e) => e + "&"; public string GetPointerType(string e) => e + "*"; public string GetPinnedType(string e) => e;
    public string GetGenericInstantiation(string g, ImmutableArray<string> a) => g + "<" + string.Join(",", a) + ">";
    public string GetGenericTypeParameter((string[] t, string[] m) c, int i) => i < c.t.Length ? c.t[i] : "T" + i; public string GetGenericMethodParameter((string[] t, string[] m) c, int i) => i < c.m.Length ? c.m[i] : "M" + i;
    public string GetModifiedType(string m, string u, bool r) => u; public string GetFunctionPointerType(MethodSignature<string> s) => "fnptr";
}
