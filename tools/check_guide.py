"""Checks docs/learn and docs/guide/recipes.md: every example compiles, every link and picture is there, every H3Lib name exists.

    python tools/check_guide.py [--links] [--mod <folder>]

--links leaves out the compiling. --mod writes the examples of docs/learn as sources there (see csharp/guidetest).
Needs csharp/h3lib-mod/bin/Release/net10.0/H3Lib.dll: csharp/h3lib-mod/build.ps1 -LibraryOnly makes it.

What stands behind ```csharp says where an example goes:
    nothing, with a namespace in it    a whole file
    nothing                            in OnLoad
    build                              in a vendo app's Build(VendoPage page), with a VendoText status
    class                              in the mod's class
    test                               in a self-test, with t
    file                               in a file, outside the mod's class
    usings                             the lines at the top for the page's other examples
    skip                               not checked
"""
import argparse, os, re, shutil, subprocess, sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
LEARN = ROOT / "docs/learn"
PAGES = sorted(LEARN.glob("*.md")) + [ROOT / "docs/guide/recipes.md"]
DLL = ROOT / "csharp/h3lib-mod/bin/Release/net10.0/H3Lib.dll"
WORK = ROOT / "test-backup/guide-check"
DOTNET = r"D:\dotnet\dotnet.exe" if Path(r"D:\dotnet\dotnet.exe").exists() else "dotnet"
problems = []


def blocks(path):
    """(line, language, mark, text) of each code block."""
    out, start = [], None
    for n, line in enumerate(path.read_text(encoding="utf-8").splitlines(), 1):
        if start is None and (m := re.match(r"\s*```(\w*) ?(\w*)", line)):
            start, kind, mark, text = n, m[1], m[2], []
        elif start is not None and line.strip() == "```":
            out.append((start, kind, mark, "\n".join(text)))
            start = None
        elif start is not None:
            text.append(line)
    if start is not None:
        problems.append(f"{path.name}:{start}: a code block without an end")
    return out


def anchors(path):
    found, inside = set(), False
    for line in path.read_text(encoding="utf-8").splitlines():
        if line.lstrip().startswith("```"):
            inside = not inside
        elif not inside and (m := re.match(r"#+ (.+)", line)):
            words = re.sub(r"\[([^\]]*)\]\([^)]*\)", r"\1", m[1]).strip().lower()
            found.add(re.sub(r"[^\w\- ]", "", words).replace(" ", "-"))
    return found


def check_links():
    count = 0
    for page in PAGES:
        prose = re.sub(r"```.*?```", lambda m: "\n" * m[0].count("\n"), page.read_text(encoding="utf-8"), flags=re.S)
        for n, line in enumerate(prose.splitlines(), 1):
            for target in re.findall(r"\]\(([^)\s]+)\)", line):
                if target.startswith("http"):
                    continue
                count += 1
                name, _, anchor = target.partition("#")
                file = (page.parent / name).resolve() if name else page
                if not file.exists():
                    problems.append(f"{page.name}:{n}: {target} is not there")
                elif anchor and anchor not in anchors(file):
                    problems.append(f"{page.name}:{n}: {name or page.name} has no heading #{anchor}")
    linked = {(LEARN / t.partition("#")[0]).resolve() for p in LEARN.glob("*.md")
              for t in re.findall(r"\]\(([^)\s]+)\)", p.read_text(encoding="utf-8")) if not t.startswith("http")}
    for page in LEARN.glob("*.md"):
        if page.resolve() not in linked:
            problems.append(f"{page.name}: no page links to it")
    print(f"{count} links")


def check_names():
    """`GameItems.Find` in the text has to be a public function in docs/functions.md."""
    functions = (ROOT / "docs/functions.md").read_text(encoding="utf-8")
    classes = set(re.findall(r"^### (\w+)$", functions, flags=re.M))
    count = 0
    for page in LEARN.glob("*.md"):
        for cls, member in re.findall(r"`(\w+)\.(\w+)[^`]*`", page.read_text(encoding="utf-8")):
            if cls not in classes:
                continue
            count += 1
            part = re.search(rf"^### {cls}$.*?(?=^##|\Z)", functions, flags=re.M | re.S)[0]
            if not re.search(rf"\b{member}\b", part):
                problems.append(f"{page.name}: {cls}.{member} is not in functions.md")
    print(f"{count} names")


INSIDE = {
    "": "public sealed class Example : Mod {{ protected override void OnLoad() {{\n{0}\n}} }}",
    "class": "public sealed class Example : Mod {{ protected override void OnLoad() {{ }}\n{0}\n}}",
    "build": "public sealed class Example : VendoApp {{ public Example() : base(\"X\", new Color(0, 0, 0)) {{ }}\n"
             "protected override void Build(VendoPage page) {{ VendoText status = page.Text(\"\");\n{0}\n}} }}",
    "test": "public sealed class Example : Mod {{ protected override void OnLoad() {{ SelfTest.Add(\"x\", async t => {{ await t.Seconds(0);\n{0}\nt.Check(\"it ran\", true); }}); }} }}",
    "file": "{0}",
}


def compile_all():
    if not DLL.exists():
        sys.exit(f"{DLL} is not there; run csharp\\h3lib-mod\\build.ps1 -LibraryOnly")
    src = WORK / "src"
    if src.exists():
        shutil.rmtree(src)
    src.mkdir(parents=True)
    # The usings that how-the-code-works.md promises and new-mod.ps1 writes.
    standard = next(t for _, _, m, t in blocks(LEARN / "how-the-code-works.md") if m == "usings")
    template = (ROOT / "tools/new-mod.ps1").read_text(encoding="utf-8").replace("\r\n", "\n")
    if standard not in template:
        problems.append("new-mod.ps1 doesn't start a mod with the usings in how-the-code-works.md")
    count = 0
    for page in PAGES:
        found = [b for b in blocks(page) if b[1] == "csharp"]
        usings = next((t for _, _, m, t in found if m == "usings"), standard)
        for line, _, mark, text in found:
            if mark in ("usings", "skip") or "// the recipe" in text:
                continue
            space = f"{re.sub(r'[^a-z]', '', page.stem)}_{line}"
            whole = re.search(r"^namespace \w+;", text, flags=re.M)
            if whole:
                code = f'#line {line + 1} "{page}"\n' + text.replace(whole[0], f"namespace {space};")
            elif mark in INSIDE:
                code = f'{usings}\n' + ("" if mark == "file" else f"namespace {space};\n") + INSIDE[mark].format(f'#line {line + 1} "{page}"\n{text}\n#line default')
            else:
                problems.append(f"{page.name}:{line}: what is 'csharp {mark}'?")
                continue
            (src / f"{space}.cs").write_text(code, encoding="utf-8")
            count += 1
    (WORK / "Check.csproj").write_text(f"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework><OutputType>Library</OutputType><Nullable>enable</Nullable><LangVersion>latest</LangVersion>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks><ImplicitUsings>disable</ImplicitUsings><EnableDefaultItems>false</EnableDefaultItems><NoWarn>CS8019;CS1998;CS0219;CS0414</NoWarn>
  </PropertyGroup>
  <ItemGroup><Compile Include="src/*.cs" /><Reference Include="H3Lib"><HintPath>{DLL}</HintPath></Reference></ItemGroup>
</Project>
""", encoding="utf-8")
    done = subprocess.run([DOTNET, "build", str(WORK / "Check.csproj"), "-nologo", "-v:q", "-clp:NoSummary"], capture_output=True, text=True,
                          env={**os.environ, "DOTNET_NOLOGO": "1", "DOTNET_CLI_UI_LANGUAGE": "en"})
    said = sorted(set(re.findall(r"([^\\/\n]+\(\d+,\d+\): (?:error|warning) \w+: [^\[\n]+)", done.stdout)))
    problems.extend(said)
    if done.returncode and not said:
        problems.append(done.stdout + done.stderr)
    print(f"{count} examples compiled")


def write_mod(to):
    """Every example of docs/learn that is a mod or goes in OnLoad, each in a namespace of its own."""
    to.mkdir(parents=True, exist_ok=True)
    for old in to.glob("*.cs"):
        old.unlink()
    usings = next(t for _, _, m, t in blocks(LEARN / "how-the-code-works.md") if m == "usings")
    count = 0
    for page in sorted(LEARN.glob("*.md")):
        for line, kind, mark, text in blocks(page):
            if kind != "csharp" or mark not in ("", "test"):
                continue
            name = f"{page.stem.replace('-', '_')}_{line}"
            if re.search(r"^namespace \w+;", text, flags=re.M):
                code = re.sub(r"^namespace \w+;", f"namespace {name};", text, flags=re.M)
            else:
                code = f"{usings}\nnamespace {name};\n{INSIDE[mark].format(text)}"
            (to / f"{name}.cs").write_text("#pragma warning disable CS1998\n" + code + "\n", encoding="utf-8")
            count += 1
    print(f"{count} examples")


args = argparse.ArgumentParser()
args.add_argument("--links", action="store_true")
args.add_argument("--mod", type=Path)
args = args.parse_args()
if args.mod:
    write_mod(args.mod)
    sys.exit()
check_links()
check_names()
if not args.links:
    compile_all()
print("\n".join(problems) or "all good")
sys.exit(1 if problems else 0)
