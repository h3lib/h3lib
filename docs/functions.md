# Functions

Everything H3Lib gives a mod, about 550 functions and properties, with the comments from its source. New here? Start with
[the guide for beginners](learn/README.md). For code you can copy, see the [recipes](guide/recipes.md).

Most functions work only once the game is running and on Unity's thread: in a button, a hook or anything from `GameLoop`. The
comments say which ones you can also call from `OnLoad`. Names such as `FirearmBase` and `Sosig` are the
[game's own classes](guide/README.md).

<!-- Made by tools/gen_functions.py from csharp/H3Lib/src. Don't edit it by hand. -->

| | |
|---|---|
| [Your mod](#your-mod) | [Mod](#mod), [Log](#log), [Config](#config), [SaveData](#savedata), [SelfTest](#selftest) |
| [Screens and messages](#screens-and-messages) | [VendoApp](#vendoapp), [VendoPage](#vendopage), [VendoIcon](#vendoicon), [WristMenu](#wristmenu), [WristPage](#wristpage), [GameMessage](#gamemessage), [ModPages](#modpages) |
| [Guns, items and Sosigs](#guns-items-and-sosigs) | [GameGuns](#gameguns), [GameItems](#gameitems), [GameSosigs](#gamesosigs), [GameWeenies](#gameweenies), [WeenieHelp](#weeniehelp), [GameContent](#gamecontent) |
| [Player, controllers and world](#player-controllers-and-world) | [GamePlayer](#gameplayer), [Controls](#controls), [GameWorld](#gameworld) |
| [Time and waiting](#time-and-waiting) | [GameLoop](#gameloop), [GameTask](#gametask), [GameJob](#gamejob) |
| [Sounds, models and pictures](#sounds-models-and-pictures) | [GameSound](#gamesound), [GameModel](#gamemodel), [ModelPart](#modelpart), [GameMaterial](#gamematerial), [GameTexture](#gametexture) |
| [Hooks and events](#hooks-and-events) | [Hook](#hook), [HookCall](#hookcall), [GameEvent](#gameevent) |
| [Game objects and lists](#game-objects-and-lists) | [GameObjects](#gameobjects), [GameSingleton](#gamesingleton), [GameRef](#gameref), [GameList](#gamelist), [GameDictionary](#gamedictionary), [GcHandle](#gchandle) |
| [Low level](#low-level) | [VendoApps](#vendoapps), [GameDelegate](#gamedelegate), [Il2Cpp](#il2cpp), [Il2CppClass](#il2cppclass), [Il2CppMethod](#il2cppmethod), [Il2CppField](#il2cppfield), [Il2CppObject](#il2cppobject) |

## Your mod

### Mod

Base class of a C# mod. Name it in the mod's .csproj (&lt;H3ModClass&gt;MyMod.MyMod&lt;/H3ModClass&gt;);
the build generates the setup/load/late_load exports that create it and call these.

```csharp
public sealed class MyMod : Mod
{
    protected override void OnLoad() { ... find classes, install hooks ... }
}
```

An exception thrown out of any of these is caught and logged, and the later ones are not called. What the
mod had already set up (hooks, GameLoop) keeps running.

```csharp
abstract class Mod
    string Id { get; }
    string Version { get; }

    // The loader has just loaded the .so. il2cpp is NOT usable yet: no game classes here.
    protected virtual void OnSetup()

    // il2cpp is ready (Il2Cpp.Init succeeded): find classes and methods, install hooks.
    protected virtual void OnLoad()

    // After every mod's load.
    protected virtual void OnLateLoad()

// MadeFor, the game version the wrappers were generated from, is in generated/H3Lib.Game.g.cs.
static class H3LibInfo
    const string Version = "0.19.0"

    // The version of the running game, like "20261221A". From OnLoad on.
    static string Game { get; }
```

[Source](../csharp/H3Lib/src/Mod.cs) · [Top](#functions)

### Log

Android log (logcat; Venture copies it into its runtime log) under the mod's tag, which the
build sets from &lt;H3ModTag&gt; in the mod's .csproj. Read on PC with: grep "\[MyTag\]" &lt;runtime log&gt;

```csharp
static class Log
    static string Tag { get; }
    static void Info(string text)
    static void Warn(string text)
    static void Error(string text)

    // Logs an exception with its stack trace.
    static void Error(string what, Exception e)
```

[Source](../csharp/H3Lib/src/Log.cs) · [Top](#functions)

### Config

A key=value config file: one pair per line, '#' or ';' starts a comment line, spaces around key
and value are trimmed. A missing file is just an empty config. Same format as h3lib's C++ Config.

```csharp
var cfg = Config.Load(ModData.Combine("mymod.cfg"));
int step = cfg.GetInt("step", 4);
```

To change settings while playing, use Config.Shared: one Config per file for the whole mod, which
writes itself back shortly after a Set and keeps the file's comments.

```csharp
var settings = Config.Shared(ModData.Combine("mymod.cfg"));
settings.Set("step", 5);
```

Shared also notices when the file is changed by something else (checked once a second at most), so
call it each time instead of keeping what it returns.

Use it from the game's main thread.

```csharp
// Mod files on the device. Every mod's own files go under ModData.Path; Venture maps /sdcard to
// %LOCALAPPDATA%\Venture\data\users\<user>\<game>\external on PC.
static class ModData
    const string Path = "/sdcard/ModData/com.rustltd.h3vr2"

    // Where that is in this game: the same, or a folder of the PC version. Combine uses it, so use that rather than Path.
    static string Folder { get; }
    static string Combine(string relative)

sealed class Config
    IReadOnlyDictionary<string, string> Values { get; }
    static Config Load(string path)
    static Config Parse(string text)
    bool Has(string key)
    string Get(string key, string def = "")

    // Leading integer of the value like C's atoi ("12abc" -> 12, "abc" -> 0), else def.
    int GetInt(string key, int def)
    float GetFloat(string key, float def)

    // 1/true/yes/on and 0/false/no/off; anything else gives def.
    bool GetBool(string key, bool def)
    static Config Shared(string path)
    void Set(string key, bool value)
    void Set(string key, int value)
    void Set(string key, float value)
    void Set(string key, string value)
```

[Source](../csharp/H3Lib/src/Config.cs) · [Top](#functions)

### SaveData

Your mod's own saved data: any C# class, with numbers, texts, lists, dictionaries and other classes in it,
as a JSON file in ModData.Path. For simple settings, Config is easier.

```csharp
class Progress
{
    public int Kills { get; set; }                                   // { get; set; } is needed
    public List<string> Found { get; set; } = new();
    public Dictionary<string, float> BestTimes { get; set; } = new();
}

[JsonSerializable(typeof(Progress))]                                 // the build writes this class for you;
partial class MyJson : JsonSerializerContext { }                     // using System.Text.Json.Serialization;

static readonly SaveData<Progress> save = SaveData.Open("mymod.json", MyJson.Default.Progress);

save.Value.Kills++;
save.Save();
```

With autosave: true it saves by itself, a few seconds after something in it has changed.

A file is replaced as a whole, so a crash can't leave half of one. One that can't be read is kept under
another name (mymod.broken.json) and you start with new data. The game's own saves are never touched.

Open it from anywhere; use Value and Save from Unity's thread.

```csharp
static class SaveData
    // file: a name in ModData.Path; it may have folders in it. The same file gives the same SaveData again.
    static SaveData<T> Open<T>(string file, JsonTypeInfo<T> type, bool autosave = false) where T : class, new()

sealed class SaveData<T> where T : class, new()
    string Path { get; }

    // The data. Change what is in it, or give it a new one to start over.
    T Value { get; set; }

    // Writes the file, now. False if that failed; the log says why.
    bool Save()
```

[Source](../csharp/H3Lib/src/SaveData.cs) · [Top](#functions)

### SelfTest

Checks of your own mod that run inside the game, so you know that it works on Venture, RETUBED and Quest without trying
everything by hand. Add them in OnLoad:

```csharp
SelfTest.Add("a full magazine", async t =>
{
    GameObject gun = t.Spawn("AK-74");
    await t.Seconds(1);
    t.Check("the gun is there", gun.activeInHierarchy);
    t.Equal("the setting", 30, MyMod.Rounds);
});
```

Players never see them: they run only when &lt;ModData&gt;/selftest.cfg says run=&lt;mod id&gt; (or run=all), once, after the game has
put the player in its first scene. tools\self-test.ps1 writes that file for you and shows the outcome, which is also in the
log and in &lt;ModData&gt;/selftest-&lt;mod id&gt;.txt. They run one after another, in the order you added them. New in 0.17.

```csharp
static class SelfTest
    static void Add(string name, Action<SelfTestRun> test)

    // One that waits. After a minute of game time it counts as failed, and the next one starts.
    static void Add(string name, Func<SelfTestRun, GameTask> test)

// What a self-test is given. Use it on Unity's thread, so not in GameTask.InBackground.
sealed class SelfTestRun
    // what: what has to be so, in words you understand in a year. Gives ok back.
    bool Check(string what, bool ok)

    // The report also has what it was.
    bool Equal<T>(string what, T expected, T got)

    // For numbers that are never exactly the same twice, such as places and times.
    bool Near(string what, float expected, float got, float within)

    // A line in the report.
    void Note(string text)
    GameTask Seconds(float seconds)

    // Waits until it is so and checks that it became so in time.
    GameTask<bool> Until(string what, Func<bool> condition, float orSeconds = 5)

    // An item in front of the player, by its name or part of it. It is gone after the test.
    GameObject Spawn(string item)

    // Runs after this test, also when it failed: put settings back here.
    void After(Action action)

    // As if the player pressed it on the wrist menu. The menu needn't be open. On a number or choice it is the right one of its two
    // buttons.
    void Press(WristItem item)

    // The left one: a number goes down, a choice goes back.
    void PressLeft(WristStepper item)
```

[Source](../csharp/H3Lib/src/SelfTest.cs) · [Top](#functions)

## Screens and messages

### VendoApp

A vendo app of your own:

```csharp
sealed class MyApp : VendoApp
{
    public MyApp() : base("MYAPP", new Color(0.2f, 0.6f, 0.3f)) { }
    protected override void Build(VendoPage page)
    {
        page.Title("My app");
        page.Button("Press me", () => Log.Info("pressed"));
    }
}

protected override void OnLoad() => VendoApp.Register<MyApp>();
```

Every vendo gets its own instance. The app is built from nothing: its own canvas, not a copy of
another app. Only the button, toggle, slider and scrollbar come from the game's ConfiguR app.

```csharp
abstract class VendoApp(string name, Color color)
    string Name { get; }
    Color Color { get; }

    // The vendo this instance is on, and the game's side of the app. Usable from Build on, for as long
    // as the vendo exists (Alive); it goes when its scene does.
    VendOS VendOS { get; }
    App App { get; }
    bool Alive { get; }

    // Saved settings, shared by this app on every vendo: <ModData>/<name in lower case>.cfg unless
    // you override SettingsFile. Controls made with a key load and save themselves.
    Config Settings { get; }
    protected virtual string SettingsFile { get; }

    // The launcher button's picture. Default: icons/<Name>.png in the mod's project folder, or the name
    // in block letters if there is none.
    protected virtual UnityEngine.Sprite? MakeIcon()

    // Fill the first page. Runs once per vendo, just before the vendo starts.
    protected abstract void Build(VendoPage page)

    // Shows this app on its vendo.
    void Open()

    // The page on show. Opening the app from the home screen starts at the first one.
    VendoPage Page { get; }

    // Goes to a page; the vendo's Back button returns from it. If another app is open, that one stays,
    // and yours starts at this page when it is opened.
    void Show(VendoPage page)

    // Opens a keyboard to change a text. done gets the new text, unless the player goes back instead.
    void AskText(string title, string text, Action<string> done, int maxLength = 100)

    // To the page Show was called from, like the vendo's Back button, but never out of the app.
    void Back()

    // Adds the app to every vendo that starts from now on. Call from OnLoad.
    static void Register<T>() where T : VendoApp, new()
```

[Source](../csharp/H3Lib/src/VendoApp.cs) · [Top](#functions)

### VendoPage

A page of a VendoApp: 512 x 230 units, filled from the top down. Scrolls when it is too full.

```csharp
// Anything on a page. The game destroys it with its vendo (Alive turns false); changing it after that
// does nothing.
abstract class VendoItem
    bool Alive { get; }

    // Hidden items take no room.
    bool Visible { get; set; }

// A container that arranges what you add to it: a page (top to bottom), a row or a grid.
class VendoGroup : VendoItem
    // A large heading.
    VendoText Title(string text)

    // Text (TextMeshPro rich text). Wraps at the edge of the page and takes the height it needs.
    VendoText Text(string text, float size = 10)
    VendoButton Button(string label, Action onClick, float width = 140, float height = 24)

    // An on/off switch, like ConfiguR's. onChange runs when the player changes it.
    VendoToggle Toggle(string label, bool value, Action<bool> onChange)

    // One that keeps its value in the app's Settings under key. def is used until there is one.
    VendoToggle Toggle(string label, string key, bool def, Action<bool>? onChange = null)

    // A slider from min to max; whole: only whole numbers.
    VendoSlider Slider(string label, float min, float max, float value, Action<float> onChange, bool whole = false)
    VendoSlider Slider(string label, float min, float max, string key, float def, Action<float>? onChange = null, bool whole = false)

    // One of a few options, by index: a slider that stops at each. Keep the names short.
    VendoChoice Choice(string label, string[] options, int index, Action<int> onChange)

    // Settings keep the option's name, so options can be added and moved later.
    VendoChoice Choice(string label, string[] options, string key, string def, Action<int>? onChange = null)

    // A text the player can change with a keyboard: a button with the text, and the label next to it.
    VendoInput Input(string label, string text, Action<string> onChange, int maxLength = 100)
    VendoInput Input(string label, string key, string def, Action<string>? onChange = null, int maxLength = 100)

    // A picture (see VendoIcon for making sprites), fitted inside width x height.
    VendoImage Image(UnityEngine.Sprite? sprite, float width, float height)
    void Space(float height)

    // Items side by side on a panel of that colour, as wide as the page.
    VendoGroup Card(Color color, int padding = 8)

    // Behind everything on it: a page, or the panel of a Card. Other rows and grids have none.
    Color Background { set; }

    // Items side by side.
    VendoGroup Row()

    // Items of one size, as many to a line as fit. The default is the size of toggles and sliders.
    VendoGroup Grid(float width = 120, float height = 40)

sealed class VendoPage : VendoGroup
    const float Width = 512, Height = 230.4f

    // Runs each time the player gets to this page, by any button, the vendo's Back and Forward included.
    // The place to refresh what it shows.
    event Action? Shown

    // How far down it is scrolled: 0 top, 1 bottom.
    float Scroll { get; set; }
    bool Visible { get; set; }

sealed class VendoText : VendoItem
    TMP_Text Component { get; }
    string Text { get; set; }
    Color Color { set; }

    // For text from elsewhere, such as a file: keeps TextMeshPro from reading it as rich-text tags.
    static string Plain(string s)

sealed class VendoInput : VendoItem
    VendoButton Button { get; }

    // Setting it from code does not run onChange.
    string Text { get; set; }

sealed class VendoButton : VendoItem
    GameUI.Button Component { get; }
    string Label { get; set; }

    // The size of the label's letters.
    float TextSize { set; }

    // The button itself. The game's own picture is tinted with it, and still lights up when pointed at.
    Color Color { set; }

    // A disabled button is greyed out and can't be pressed.
    bool Enabled { get; set; }

sealed class VendoToggle : VendoItem
    VendOSToggle Component { get; }

    // Setting it from code does not run onChange.
    bool Value { get; set; }

sealed class VendoSlider : VendoItem
    FreeVendOSSlider Component { get; }

    // Setting it from code does not run onChange.
    float Value { get; set; }

sealed class VendoChoice : VendoItem
    FixedVendOSSlider Component { get; }
    IReadOnlyList<string> Options { get; }

    // Setting it from code does not run onChange.
    int Index { get; set; }

sealed class VendoImage : VendoItem
    GameUI.Image Component { get; }
    UnityEngine.Sprite? Sprite { set; }
```

[Source](../csharp/H3Lib/src/VendoPage.cs) · [Top](#functions)

### VendoIcon

Makes sprites: from a PNG file, or launcher icons in white 5x7 block letters on transparent.

```csharp
static class VendoIcon
    // From a PNG or JPG. Null if it can't be read (logged). Launcher icons look best at 512 x 128.
    static UnityEngine.Sprite? FromFile(string path)

    // icons/<name>.png from the mod's project folder, which the build puts into the mod. Null if there is
    // none. Made once, then shared.
    static UnityEngine.Sprite? BuiltIn(string name)

    // Characters it has no letter for are left blank.
    static UnityEngine.Sprite? FromText(string text)
```

[Source](../csharp/H3Lib/src/VendoIcon.cs) · [Top](#functions)

### WristMenu

Buttons and switches on the wrist menu, which the player has with them in every scene. They are on a
page of their own, behind a "Mods" button in the menu, under the name of your mod.

```csharp
WristMenu.Button("Give me an AK", () => GameItems.SpawnInFront(GameItems.Find("AK74")!));
WristMenu.Switch("Low gravity", false, on => ...);
WristSwitch god = WristMenu.Switch("God mode", "god_mode", false);   // remembers itself; if (god.Value) ...
WristPage page = WristMenu.Page("My Mod");                           // a page of settings; see WristPage
```

Call these from anywhere, OnLoad included, once: they come back by themselves when the player goes to
another scene. Your function runs on Unity's thread.

```csharp
static class WristMenu
    // The heading above your buttons. Change it in OnLoad; the default is the mod's id.
    static string Title { get; set; }
    static WristButton Button(string label, Action onClick)
    static WristSwitch Switch(string label, bool value, Action<bool>? onChange = null)

    // One that keeps its value under key in a settings file: <ModData>/<mod id>.cfg, or for example your
    // vendo app's (its SettingsFile). def is used until there is one.
    static WristSwitch Switch(string label, string key, bool def, Action<bool>? onChange = null, string? file = null)

    // A page for your settings, with its own button on the Mods page. title: what is on that button; without it, Title.
    // file: where its settings are kept, <mod id>.cfg if you don't say.
    static WristPage Page(string? title = null, string? file = null)

    // These two on Unity's thread only.
    static bool IsOpen { get; }
    static void Close()

// A button or switch from WristMenu. Change it from any thread.
abstract class WristItem
    // TextMeshPro rich text; see VendoText.Plain for text from elsewhere.
    string Label { get; set; }

    // Hidden ones take no room.
    bool Visible { get; set; }

    // A disabled one is faded and can't be pressed.
    bool Enabled { get; set; }

    // Asked again and again while the menu is open: the player sees this only while it says true.
    //   page.Number("Gravity", 0, 2, "gravity", 1).ShownWhen = () => low.Value;
    Func<bool>? ShownWhen { get; set; }

    // The game's button, on Unity's thread. Null for a text, number or choice. Also null until the player opens the menu, and in a new scene until
    // they open it again.
    ReactiveButton? Component { get; }

sealed class WristButton : WristItem

sealed class WristSwitch : WristItem
    // Setting it from code does not run onChange.
    bool Value { get; set; }
```

[Source](../csharp/H3Lib/src/WristMenu.cs) · [Top](#functions)

### WristPage

A page of settings on the wrist menu. The player opens it with its button at the top of the Mods page, in every scene.

```csharp
WristPage page = WristMenu.Page("My Mod");
page.Text("Changes are saved at once.");
WristSwitch low = page.Switch("Low gravity", "low", false);
WristNumber pull = page.Number("Gravity", 0, 2, "gravity", 1, v => ..., step: 0.1f);
pull.ShownWhen = () => low.Value;
page.Choice("Speed", ["Slow", "Normal", "Fast"], "speed", "Normal");
page.Button("Start over", () => ...);
```

Rows stand under each other in the order you add them. Add them once, OnLoad is fine. Those with a key save themselves in
&lt;ModData&gt;/&lt;mod id&gt;.cfg, and follow that file when it changes. Your function runs on Unity's thread. New in 0.17.

```csharp
sealed class WristPage
    string Title { get; }

    // Without its button the player can't get to the page.
    bool Visible { get; set; }

    // TextMeshPro rich text; see VendoText.Plain for text from elsewhere. Long text wraps.
    WristText Text(string text)

    // Asked again twice a second while the player can see it.
    WristText Text(Func<string> text)

    // A line above the rows that belong together.
    WristText Heading(string text)
    WristButton Button(string label, Action onClick)
    WristSwitch Switch(string label, bool value, Action<bool>? onChange = null)
    WristSwitch Switch(string label, string key, bool def, Action<bool>? onChange = null)

    // A number with - and + beside it. step: how much one press changes; without it, a tenth of the way from min to max.
    // format: how the player reads it, such as v => $"{v * 100:0} %".
    WristNumber Number(string label, float min, float max, float value, Action<float>? onChange = null, float step = 0, Func<float, string>? format = null)
    WristNumber Number(string label, float min, float max, string key, float def, Action<float>? onChange = null, float step = 0, Func<float, string>? format = null)

    // One of a few, with < and > beside it. onChange gets its place in options, from 0.
    WristChoice Choice(string label, string[] options, int index, Action<int>? onChange = null)

    // The file has the option's text, so def is one of options.
    WristChoice Choice(string label, string[] options, string key, string def, Action<int>? onChange = null)

static class WristMenu

// A line of text or a heading on a page. Label is its text.
sealed class WristText : WristItem

// A value with a button on each side. Change it from any thread.
abstract class WristStepper : WristItem

sealed class WristNumber : WristStepper
    float Min { get; }
    float Max { get; }
    float StepSize { get; }

    // Setting it from code does not run onChange.
    float Value { get; set; }

sealed class WristChoice : WristStepper
    // Setting it from code does not run onChange.
    int Index { get; set; }
    string Value { get; }
```

[Source](../csharp/H3Lib/src/WristPage.cs) · [Top](#functions)

### GameMessage

Shows the player a message wherever they are, as the pop-up the game uses for unlocks and rewards.

```csharp
GameMessage.Show("Low ammo", "Only 5 rounds left.");
```

Messages wait for each other. Nothing is saved: the message isn't in the player's list of activities.
Works from any thread; before there is a player it waits for one.

```csharp
static class GameMessage
    // fanfare: with the sound of winning something. TextMeshPro tags such as <b> work; use VendoText.Plain
    // for text that isn't yours.
    static void Show(string title, string text, bool fanfare = false)
```

[Source](../csharp/H3Lib/src/GameMessage.cs) · [Top](#functions)

### ModPages

A page of your mod for the player to read, on the board right of the stairs in the hub. For what your mod does, its
buttons, or how things stand:

```csharp
ModPages.Add("TUNR", "Hold a gun and open TUNR on the vendo.");
ModPages.Add("Kills", () => $"Sosigs killed: <b>{kills}</b>");      // asked again while somebody is near
ModPage page = ModPages.Add("News", "...");   page.Text = "...";   page.Picture = path;   page.Remove();
```

Text can have TextMeshPro's tags, such as &lt;b&gt; and &lt;color=#ff8800&gt;; put text from a file or a player through
VendoText.Plain. Long text is made smaller to fit. For things to press, make a VendoApp.

From anywhere, OnLoad included. Only mods that share H3Lib (the mod h3lib.qmod) have the board; in one with the library
compiled into it this does nothing. New in 0.14, so it may still change.

```csharp
static class ModPages
    static ModPage Add(string title, string text)
    static ModPage Add(string title, Func<string> text)

sealed class ModPage
    string Title { get; set; }

    // Setting it also ends a text that is asked for again and again.
    string Text { get; set; }

    // A PNG or JPG file, which fills the page instead of the text.
    string? Picture { get; set; }
    void Remove()
```

[Source](../csharp/H3Lib/src/ModPages.cs) · [Top](#functions)

## Guns, items and Sosigs

### GameGuns

The game's guns.

```csharp
GameGuns.WhenFired((gun, held) => ...);      // from anywhere, OnLoad included; so are the other When...
GameGuns.WhenAppears(gun => ...);   GameGuns.WhenMagazineIn((gun, magazine) => ...);
FirearmBase? gun = GameGuns.Held(ControllerHand.Right);   GameGuns.Of(thing);
GameGuns.FillUp(gun);   GameGuns.SetInfiniteAmmo(gun, true);
GameGuns.SetFireRate(gun, 2);   GameGuns.SetRecoil(gun, 0.5f);   GameGuns.Restore(gun);
```

The rest is for Unity's thread only. Changes are for that one gun and are gone when it is.

```csharp
// Fire is for guns without a choice, such as bolt actions.
enum FireMode { Safe, Fire, SemiAuto, FullAuto, Burst }

static class GameGuns
    // The gun in that hand, also when the hand is on a part of it, such as a grip.
    static FirearmBase? Held(ControllerHand hand)

    // The gun that a thing is, or is a part of. Null for anything else. A gun with something on it, such as a magazine, can
    // hang below a joined object that holds both, and a hand then holds that one: it counts as the gun too.
    static FirearmBase? Of(GameObject thing)

    // For each shot of any gun, with whether the player holds it. At most a frame after the shot; for a gun
    // that has only just appeared, at most 40.
    static void WhenFired(Action<FirearmBase, bool> action)

    // For each new gun: spawned, or in the scene when it loads. Also for those that are there already. Up to 40 frames
    // late. One in a closed locker or the like is switched off, and counts from when it is first switched on.
    static GameListener WhenAppears(Action<FirearmBase> action)

    // A magazine clicked into place in a gun, by hand or by code. Not for the one a new gun comes with, nor in the
    // first 40 frames of a gun, nor for rounds put in a gun one by one.
    static GameListener WhenMagazineIn(Action<FirearmBase, Magazine> action)

    // It is out of the gun.
    static GameListener WhenMagazineOut(Action<FirearmBase, Magazine> action)

    // Whether a round that can be fired is in the chamber (for a revolver, in any).
    static bool IsLoaded(FirearmBase gun)

    // How many it can still fire: in the magazine and the chamber. While the bolt moves, the round that is
    // on its way between them isn't counted.
    static int Rounds(FirearmBase gun)

    // What it fires next: the round in the chamber, or else in the magazine. Null when it is empty.
    // GameItems.NameOf gives its name.
    static ItemDef? Round(FirearmBase gun)

    // Fills the magazine and the chamber, and gives how many rounds that took. round: which kind, else the
    // kind that is in the gun or that the game gives it. Rounds that don't fit the gun aren't loaded, and
    // those already in it stay. The chamber is left alone while the action is open. It doesn't cock the gun:
    // gun.SetHammerCocked(true) does.
    static int FillUp(FirearmBase gun, ItemDef? round = null)

    // Fills one that isn't in a gun, or is: with this kind, else the kind in it or its usual one.
    static int FillUp(Magazine magazine, ItemDef? round = null)

    // Pulls the bolt all the way back, as a player does with the handle, and its spring closes it in the next
    // moments: that throws out what is in the chamber, takes a round from the magazine and cocks the gun. False for
    // guns without such a bolt.
    static bool Rack(FirearmBase gun)

    // Puts an empty magazine that fits into a gun that has none. Null if the game has no such magazine or it
    // can't go in. FillUp fills it.
    static Magazine? AddMagazine(FirearmBase gun)

    // This one. Null if there is no empty place for a magazine or it doesn't fit.
    static Magazine? AddMagazine(FirearmBase gun, ItemDef item)

    // Fills it now and after every shot, so the magazine never runs out. The gun still works as always: a
    // bolt has to be worked, and a gun that takes magazines needs one in it. In guns without a magazine, such
    // as revolvers, the spent case becomes a new round.
    static void SetInfiniteAmmo(FirearmBase gun, bool on)
    static bool HasInfiniteAmmo(FirearmBase gun)

    // How fast the gun's own mechanism runs: 2 is twice as fast as it was, 1 as it was. False for guns that
    // are worked by hand.
    static bool SetFireRate(FirearmBase gun, float times)

    // How hard it kicks: 0 not at all, 1 as it was.
    static bool SetRecoil(FirearmBase gun, float times)

    // The parts that work the gun, all compared to its own. A light bolt cycles faster and a heavy one slower; a stiff
    // spring closes faster. Without gas the bolt stays shut. False for guns that don't have the part.
    static bool SetBoltMass(FirearmBase gun, float times)
    static bool SetSpring(FirearmBase gun, float times)
    static bool SetGas(FirearmBase gun, float times)

    // Whether it has a bolt that works by itself.
    static bool HasBolt(FirearmBase gun)

    // Compared to how it was: 1 if nothing was changed.
    static float FireRate(FirearmBase gun)
    static float Recoil(FirearmBase gun)
    static float BoltMass(FirearmBase gun)
    static float Spring(FirearmBase gun)
    static float Gas(FirearmBase gun)

    // The positions of its selector: Safe, SemiAuto, Burst, FullAuto. Without one, only the mode it always has.
    static List<FireMode> Modes(FirearmBase gun)
    static FireMode Mode(FirearmBase gun)

    // As the player does with the selector, so only to one of Modes; false for others.
    static bool SetMode(FirearmBase gun, FireMode mode)

    // Undoes all the Set... functions above.
    static void Restore(FirearmBase gun)
```

[Source](../csharp/H3Lib/src/GameGuns.cs) · [Top](#functions)

### GameItems

The game's items: guns, magazines, rounds, clothes, junk.

```csharp
GameItems.SpawnInFront(GameItems.Find("AK74")!);
var guns = GameItems.With<ItemFirearmDef>();
ItemDef? held = GameItems.Held(ControllerHand.Right);
GameItems.WhenPickedUp((thing, hand) => ...);   // and WhenDropped; from anywhere, OnLoad included
```

The rest is for Unity's thread only.

```csharp
static class GameItems
    static IEnumerable<ItemDef> All { get; }

    // The items of a kind: ItemFirearmDef, ItemRoundDef, ItemMeleeWeaponDef, ItemWearableDef, ...
    static IEnumerable<ItemDef> With<T>() where T : ItemDefProperty, IWrapper<T>

    // By its id (extref://...), the game's name for it (AK74) or the one players see. Capitals don't matter.
    static ItemDef? Find(string name)

    // The name in the game's item spawner; items that aren't in it only have the game's own.
    static string NameOf(ItemDef item)

    // The first time takes a moment, while the game loads the item.
    static GameObject? Spawn(ItemDef item, Vector3 position)
    static GameObject? Spawn(ItemDef item, Vector3 position, Quaternion rotation)

    // At arm's length in front of the player's chest. Null while there is no player.
    static GameObject? SpawnInFront(ItemDef item, float distance = 0.5f)

    // The game puts what lies around in the hub into the player's storage, so what a mod spawns there can end up in
    // the save. This keeps a thing out of it.
    static void KeepOutOfStorage(GameObject thing)

    // Which item an object in the world is, or is a part of. Null for scenery.
    static ItemDef? Of(GameObject thing)

    // The object the game copies to make this item. Look at it, but don't change it: every new one would have the change.
    // The first time the game may have to load it, and it stays loaded.
    static GameObject? Prefab(ItemDef item)

    // What the player has in that hand. Null for nothing, and for things that aren't items, such as a lever.
    static ItemDef? Held(ControllerHand hand)

    // Each time a hand takes something, by the player or by the game. Also a second hand on the same thing, and things
    // that aren't items, such as a door handle: Of(thing) tells which item it is. For a gun held by a part of it, the
    // thing is that part, and for one with something on it the joined object above both: GameGuns.Of(thing) is the gun.
    static GameListener WhenPickedUp(Action<GameObject, ControllerHand> action)

    // The same for letting go, also into a pocket.
    static GameListener WhenDropped(Action<GameObject, ControllerHand> action)
```

[Source](../csharp/H3Lib/src/GameItems.cs) · [Top](#functions)

### GameSosigs

The game's Sosigs.

```csharp
GameSosigs.WhenAppears(sosig => ...);      // these two from anywhere, OnLoad included
GameSosigs.WhenDies(sosig => ...);
Sosig? s = GameSosigs.Spawn(GameSosigs.Find("...")!, position, AIManager_Team.Hostile);
GameSosigs.SetSkill(s!, SosigStats.Grit, 10);
```

The rest is for Unity's thread only.

```csharp
static class GameSosigs
    // The ones that are in the scene now, dead bodies included. A new one joins in the frame after.
    static IEnumerable<Sosig> All { get; }
    static List<SosigProfile> Profiles { get; }

    // By its id (extref://...), the game's name for it or the one players see. Capitals don't matter.
    static SosigProfile? Find(string name)

    // loot: whether it has things to take when it is dead. facing: the way it looks, such as GamePlayer.Position -
    // position; without it, along the world's z. Null where the scene can't have Sosigs.
    static Sosig? Spawn(SosigProfile profile, Vector3 position, AIManager_Team team, bool loot = true, Vector3? facing = null)

    // Alacrity, Brawn, Perception, Reflex, Coordination, Grit or Nerve; the game's go from 1 to 10. Only for this Sosig,
    // until you stop the listener. Setting the same skill again counts from then on.
    static GameListener SetSkill(Sosig sosig, SosigStats skill, int value)

    // The same for every Sosig of a kind, those that are here and those that come later. The kind itself stays as it is.
    static GameListener SetSkill(SosigProfile kind, SosigStats skill, int value)

    // For each new one: spawned, or placed in the scene like the ones in the hub. Also for those that are
    // there already.
    static GameListener WhenAppears(Action<Sosig> action)
    static GameListener WhenDies(Action<Sosig> action)
```

[Source](../csharp/H3Lib/src/GameSosigs.cs) · [Top](#functions)

### GameWeenies

The game's weenies: the small drones that fly around, warn Sosigs, ram you or blow up.

```csharp
GameWeenies.WhenAppears(weenie => ...);      // these two from anywhere, OnLoad included
GameWeenies.WhenDies(weenie => ...);
Weenie? w = GameWeenies.Spawn(GameWeenies.Kinds.First(), position, AIManager_Team.Hostile);
GameWeenies.SetSpeed(w!, 2);
GameWeenies.SetTeam(w!, AIManager_Team.Friendly);      // now it is on the player's side
GameWeenies.HelpPlayer(w!);                            // and it follows the player and heals them, or whatever its kind does
```

The rest is for Unity's thread only. What isn't here is in Weenie itself, such as weenie.SetGuardPoint(place).

```csharp
static class GameWeenies
    // The ones that are in the scene now. Slow, so not every frame.
    static IEnumerable<Weenie> All { get; }

    // Every kind there is, as items. item.GetProperty<ItemWeenieDef>() has its class and tier.
    static List<ItemDef> Kinds { get; }

    // By its id (extref://...), the game's name for it or the one players see. Capitals don't matter.
    static ItemDef? Find(string name)

    // Which kind one is.
    static ItemDef? KindOf(Weenie weenie)

    // facing: the way it looks, such as GamePlayer.Position - position; without it, along the world's z.
    // Null for an item that isn't a weenie.
    static Weenie? Spawn(ItemDef kind, Vector3 position, AIManager_Team team, Vector3? facing = null)

    // Makes one change sides. It forgets whom it was after.
    static void SetTeam(Weenie weenie, AIManager_Team team)

    // How much damage it takes before it is destroyed. The damage it already has stays.
    static void SetHealth(Weenie weenie, float health)

    // 2 is twice as fast as the game made it, 1 is normal again. For flying, following, ramming, fleeing and turning.
    static void SetSpeed(Weenie weenie, float times)

    // For each new one, once it has started: spawned or placed by a level. Also for those that are there already.
    static GameListener WhenAppears(Action<Weenie> action)

    // For each one that is destroyed, at most a frame later. Not for those that go because the scene does. It can be gone
    // from the scene by then: read its fields, but ask IsAlive() before you use its place or its parts.
    static GameListener WhenDies(Action<Weenie> action)
```

[Source](../csharp/H3Lib/src/GameWeenies.cs) · [Top](#functions)

### WeenieHelp

```csharp
// In the game a healer, shield, ammo or juicer weenie only helps Sosigs. This is the same for the player.
static class GameWeenies
    // Makes a weenie the player's own: friendly, it stays near them, and jumps to them when it is stuck. While it is
    // within its reach (10 m) it helps them as its kind helps Sosigs. The healer heals 5 health a second, the shield halves damage, the ammo one keeps the guns in the
    // player's hands full, and the juicers make the player walk 30% faster and hold guns steadier. The other kinds
    // only come along, and go for enemies as they always do.
    // strength: 2 heals twice as fast, gives twice the speed and doubles the shield. Only 1 was tried in the game.
    // Stop() ends the help, and the weenie stays friendly. It ends by itself with the weenie.
    static GameListener HelpPlayer(Weenie weenie, float strength = 1)
```

[Source](../csharp/H3Lib/src/WeenieHelp.cs) · [Top](#functions)

### GameContent

Everything the game defines as content, by kind: ItemDef, SosigProfile, SceneDef, GameModeDef, ...

```csharp
foreach (SceneDef scene in GameContent.All<SceneDef>()) Log.Info(scene.Name!);
```

Goes through all of it, so keep the result instead of asking every frame. On Unity's thread only.

```csharp
static class GameContent
    static List<T> All<T>() where T : ReferencableAsset, IWrapper<T>

    // By id, such as extref://footlong.base/SceneDef_Hub. Null if there is none, or if it is another kind.
    static T? Find<T>(string id) where T : ReferencableAsset, IWrapper<T>

    // What an InternalReference points at. The game keeps models and pictures that way, and wrappers show it as a nint:
    //   GameObject? glove = GameContent.Load<GameObject>(item.GetProperty<ItemWearableDef>()!.gloveWornPrefab);
    // Waits while the game loads it, and it stays loaded until the game closes. Null for an empty one or another kind.
    static T? Load<T>(nint internalReference) where T : H3Game.UnityEngine.Object, IWrapper<T>
```

[Source](../csharp/H3Lib/src/GameContent.cs) · [Top](#functions)

## Player, controllers and world

### GamePlayer

The player: health, place, walking speed, money.

```csharp
GamePlayer.WhenHurt(damage => Log.Info($"ouch, {damage.amount}"));   // these four from anywhere,
GamePlayer.WhenDies(_ => ...);                                       // OnLoad included
GamePlayer.Invincible = true;
GamePlayer.SpeedScale = 2;

GamePlayer.Heal();
GamePlayer.Teleport(GamePlayer.Position + GamePlayer.Facing * 3);
```

The rest is for Unity's thread only. While there is no player, numbers are 0 and actions do nothing.
For anything else there is the game's own Player.I.

```csharp
static class GamePlayer
    // Setting it makes no sound and doesn't count as being hurt or healed.
    static float Health { get; set; }
    static float MaxHealth { get; }
    static bool IsAlive { get; }

    // All the way, or by an amount, which the game counts as healing.
    static void Heal()
    static void Heal(float amount)

    // As if something hit the player, with the game's sound and red flash. Armour and difficulty don't change
    // the amount. It can kill, and the game adds it to the saved "damage taken" number.
    static void Hurt(float amount)

    // Stays on in the next scenes, until you turn it off. It takes effect in the next frame.
    static bool Invincible { get; set; }
    static void WhenHurt(Action<DamageSummary> action)

    // With what did it.
    static void WhenDies(Action<DamageSummary> action)

    // What the player wears, with the place it is worn. Gloves can be there twice, the left one first.
    static List<(ItemWearableDef_Slot Place, ItemDef Item)> Worn

    // Where the player stands: at their feet.
    static Vector3 Position { get; }
    static Transform? Head { get; }
    static Transform? Hand(ControllerHand hand)

    // The way the player faces, level with the ground and 1 long.
    static Vector3 Facing { get; }

    // Puts the player's feet there at once, with their hands and what they hold. See GameWorld.StandingPlace
    // for a good spot.
    static void Teleport(Vector3 position)
    static void Teleport(Vector3 position, Vector3 facing)

    // Walking and running: 1 is the game's own, 2 twice as fast. Stays in the next scenes. Several mods can do
    // this at once: 2 and 3 give 6.
    static float SpeedScale { get; set; }
    static int Money { get; }
    static void GiveMoney(int amount)

    // False, and nothing is taken, if they don't have that much.
    static bool TakeMoney(int amount)
    static int Experience { get; }
    static int Level { get; }
    static void GiveExperience(int amount)

    // Gives the player a power-up's effect for some seconds, false if there is no player. strength is the game's
    // "magnitude": what it means differs per effect. For LowGravity it is how much of the gravity goes away.
    static bool AddEffect(PlayerEffect effect, float seconds, float strength = 1)
    static bool HasEffect(PlayerEffect effect)

// The effects of the game's power-ups. The one for slow motion doesn't slow anything by itself:
// GameWorld.SlowMotion does.
enum PlayerEffect { DamageResist, Ghost, Healing, InfiniteAmmo, LowGravity, MuscleMeat, QuadDamage }
```

[Source](../csharp/H3Lib/src/GamePlayer.cs) · [Top](#functions)

### Controls

The player's controllers, with the button changes made in the game's settings.

```csharp
Controls.WhenPressed(ControllerHand.Left, ControllerButton.Primary, () => ...);   // from anywhere
Controls.IsHeld(...), Controls.Stick(hand), Controls.Trigger(hand), Controls.Buzz(hand, 0.5f, 0.1f)
```

The game still does its own thing with the button. The others are for Unity's thread, as in
GameLoop.EveryFrame, and give nothing while the game has no controllers.

```csharp
enum ControllerHand { Left, Right }

// Primary is A or X, Secondary is B or Y. StickLeft and so on: the stick pushed that way.
enum ControllerButton { Primary, Secondary, StickClick = 3, Trigger, Grip, Menu, StickLeft, StickRight, StickUp, StickDown, }

static class Controls
    static GameListener WhenPressed(ControllerHand hand, ControllerButton button, Action action)
    static GameListener WhenReleased(ControllerHand hand, ControllerButton button, Action action)
    static bool IsHeld(ControllerHand hand, ControllerButton button)

    // -1 to 1, right and up are positive.
    static Vector2 Stick(ControllerHand hand)

    // How far it is pulled, 0 to 1.
    static float Trigger(ControllerHand hand)
    static float Grip(ControllerHand hand)

    // Vibration: strength 0 to 1.
    static void Buzz(ControllerHand hand, float strength, float seconds)
```

[Source](../csharp/H3Lib/src/Controls.cs) · [Top](#functions)

### GameWorld

The world around the player.

```csharp
WorldHit? seen = GameWorld.LookingAt();          // or PointingAt(ControllerHand.Right)
if (seen?.Sosig is { } sosig) ...
GameWorld.SlowMotion(0.3f, 5);
GameWorld.GravityScale = 0.17f;                  // the moon; from OnLoad too
GameWorld.LoadScene(GameWorld.FindScene("Hub")!);
```

Except for GravityScale, on Unity's thread only.

```csharp
static class GameWorld
    // The first thing in the middle of the player's view. Null for nothing within that many metres.
    static WorldHit? LookingAt(float within = 100)

    // The first thing straight ahead of that hand.
    static WorldHit? PointingAt(ControllerHand hand, float within = 100)

    // Goes through the player's own body and what they hold.
    static WorldHit? Ray(Vector3 from, Vector3 direction, float within = 100)

    // The solid objects that touch a ball around that point, nearest first, the player's own too. One thing is
    // often made of several objects.
    static List<GameObject> Near(Vector3 point, float radius)

    // Those of a kind: Near<FirearmBase>(GamePlayer.Position, 3). Each one once.
    static List<T> Near<T>(Vector3 point, float radius) where T : Component, IWrapper<T>

    // The nearest place to stand, from where Sosigs can walk. Null if there is none within that many metres, or
    // if the scene has no map of walkable ground.
    static Vector3? StandingPlace(Vector3 near, float within = 2)

    // Whether that is such a place itself, give or take a hand's width.
    static bool CanStand(Vector3 position)

    // For the player and for things: 1 is the game's own, 0 none, below 0 is up. Stays in the next scenes; set
    // it to 1 to go back. Takes effect in the next frame. Other mods and the game's own effects still count too.
    static float GravityScale { get; set; }

    // How fast time goes now, all slow motion together. 1 is normal.
    static float TimeScale { get; }

    // The game's own slow motion: 0.3 is about a third of the speed. The seconds are real ones. The player walks
    // at their normal speed unless slowPlayer. Calling it again replaces the last one.
    static void SlowMotion(float speed, float seconds, bool slowPlayer = false)

    // Ends yours early. The game's own and other mods' go on.
    static void StopSlowMotion()

    // By the name players see, the game's own or its id. Capitals don't matter. GameContent.All<SceneDef>() has all.
    static SceneDef? FindScene(string name)

    // Goes to another scene, as the game does it: with its loading screen, in the background. keepItems takes along what
    // the player wears and has on the sling, also from the hub into the sandbox, where the game itself doesn't let it.
    // Without it, the player gets the usual gear of that place; the hub gives back what they had there. The Facility
    // needs a run first: see StartFacility. False if the game is already loading one. GameLoop.WhenSceneChanges tells
    // when you are there.
    static bool LoadScene(SceneDef scene, bool keepItems = true, bool keepHealth = false)

    // Starts a Facility run as free play does: one level, which earns nothing and isn't saved. The scene alone would
    // be empty. What you leave out is the game's choice: the level and weather by chance, the seed (the same one makes the same
    // rooms) a new one, and the first loadout. GameContent.All<FacilityLevel>() and so on list what there is.
    // Untested: whether a campaign run the player had going survives this. False if the game is already loading a scene.
    // The rooms take a while: wait until Facility.I?.State is Facility_GameState.Playing.
    static bool StartFacility(FacilityLevel? level = null, int? seed = null, FacilityLoadout? loadout = null, FacilityWeatherDef? weather = null)

    // Sets off a grenade there, a tenth of a second later: one of the game's (GameItems.With<ItemExplosiveDef>()),
    // or a usual one that does damage. It hurts Sosigs and the player as always. The first time takes a moment.
    static void Explode(Vector3 position, ItemDef? grenade = null)

    // Hits a Sosig's body as the pressure of an explosion does, with the game's own sums for its toughness.
    static void Hurt(Sosig sosig, float amount)

// What GameWorld.LookingAt and so on found. Object is the part that was hit, Point where, and Normal points
// straight away from its surface.
sealed record WorldHit(GameObject Object, Vector3 Point, Vector3 Normal, float Distance)
    // The item or Sosig that the object is a part of. Null for scenery.
    ItemDef? Item { get; }
    Sosig? Sosig { get; }
```

[Source](../csharp/H3Lib/src/GameWorld.cs) · [Top](#functions)

## Time and waiting

### GameLoop

Runs your code on Unity's thread at the right moment. Call these from anywhere, OnLoad included.

```csharp
GameLoop.EveryFrame(() => ...);
GameLoop.WhenPlayerAppears(player => player.ListenOnTakeDamage(...));
GameLoop.WhenSceneChanges(scene => Log.Info(scene.Name!));
GameTimer t = GameLoop.Every(5, () => ...);   // seconds; After(5, ...) does it once
GameLoop.Run(() => ...);                      // once, in the next frame
```

What they return has a Stop().

All of it needs a player to be there, as there is in every scene you can stand in. An exception is
logged; a function that runs again and again is stopped by it, so it can't fill the log.

```csharp
static class GameLoop
    static GameListener EveryFrame(Action action)

    // For each new player object: when the game starts and usually after loading another scene. What you
    // listened to on the old one is gone, so this is the place to listen to a player's events. Don't call
    // the other GameLoop or Controls functions in it: those stay, and you would get one more each time.
    static GameListener WhenPlayerAppears(Action<Player> action)

    // With the scene the player is in now, also for the first one.
    static GameListener WhenSceneChanges(Action<SceneDef> action)

    // Seconds of game time: it stands still while the game is paused. Counts from the next frame.
    static GameTimer After(float seconds, Action action)
    static GameTimer Every(float seconds, Action action)
    static GameTimer Run(Action action)

// From GameLoop.After, Every and Run.
sealed class GameTimer
    void Stop()
```

[Source](../csharp/H3Lib/src/GameLoop.cs) · [Top](#functions)

### GameTask

Waiting in the middle of a function, with async and await. What comes after an await runs on Unity's
thread, so it may use the game.

```csharp
static async GameTask Countdown()
{
    for (int i = 3; i > 0; i--)
    {
        GameMessage.Show($"{i}", "");
        await GameTask.Seconds(1);
    }
    await GameTask.Until(() => Controls.IsHeld(ControllerHand.Right, ControllerButton.Trigger));
    string text = await GameTask.InBackground(() => File.ReadAllText(path));     // no game things in there
    GameObject? gun = await GameTask.For<GameObject>(Items.SpawnItemAsync(ak));  // the game's own Awaitables
}

GameTask.Run(Countdown);                                    // from anywhere, OnLoad included
GameTaskRun r = GameTask.Run(Countdown, untilSceneChanges: true);   // the next await then ends it, and
r.Stop();                                                   // so does this. A finally in it still runs.
```

Give your functions "async GameTask" or "async GameTask&lt;int&gt;", not "async void". An exception in one that
nobody awaits is logged.

Like GameLoop it needs a player to be there: while a scene loads, everything waits.

```csharp
class GameTask
    // Finished, also when by an exception or by Stop.
    bool IsDone { get; }
    GameTaskAwaiter GetAwaiter()

    // Game time, which stands still while the game is paused. With evenPaused, seconds of the clock.
    static GameTask Seconds(float seconds, bool evenPaused = false)
    static GameTask NextFrame()
    static GameTask Frames(int count)

    // Asks every frame. Gives true, or false if it took longer than so many seconds of game time.
    static GameTask<bool> Until(Func<bool> condition, float orSeconds = float.PositiveInfinity)

    // Does slow work, such as reading a big file, without holding up the game. The work must not touch the
    // game or Unity in any way; do that with what it returns.
    static GameTask InBackground(Action work)
    static GameTask<T> InBackground<T>(Func<T> work)
    static GameTask All(params GameTask[] tasks)

    // Something the game itself does in its own time: what its functions that return an Awaitable (a wrapper,
    // or an nint for those with a result) gave you. Only once for each, and only for one that you started: the
    // game uses the object again afterwards. An exception in there comes out here. Stop doesn't stop the game's work.
    static GameTask For(nint awaitable)
    static GameTask<T?> For<T>(nint awaitable) where T : class, IWrapper<T>

    // The same for a number, a bool or a struct.
    static GameTask<T> ForValue<T>(nint awaitable) where T : unmanaged

    // For other things that can be cancelled, inside a function given to Run: Task.Delay(100, GameTask.StopToken).
    static CancellationToken StopToken { get; }

    // Starts it at once, or in the next frame when this isn't Unity's thread.
    static GameTaskRun Run(Func<GameTask> function, bool untilSceneChanges = false)

    // Any use of GameTask does this. After it, "async void" functions that begin on Unity's thread are safe too.
    static void Start()

// The same, with a result.
sealed class GameTask<T> : GameTask
    GameTaskAwaiter<T> GetAwaiter()

// From GameTask.Run.
sealed class GameTaskRun : GameTask
    // Ends it where it awaits something of GameTask's, in the next frame.
    void Stop()

struct GameTaskAwaiter : ICriticalNotifyCompletion
    bool IsCompleted { get; }
    void GetResult()
    void OnCompleted(Action continuation)
    void UnsafeOnCompleted(Action continuation)

struct GameTaskAwaiter<T> : ICriticalNotifyCompletion
    bool IsCompleted { get; }
    T GetResult()
    void OnCompleted(Action continuation)
    void UnsafeOnCompleted(Action continuation)

// .NET's own builder, started with the way back to Unity's thread in place.
struct GameTaskBuilder
    static GameTaskBuilder Create()
    GameTask Task { get; }
    void Start<M>(ref M machine) where M : IAsyncStateMachine
    void SetStateMachine(IAsyncStateMachine machine)
    void SetResult()
    void SetException(Exception e)
    void AwaitOnCompleted<A, M>(ref A awaiter, ref M machine) where A : INotifyCompletion where M : IAsyncStateMachine
    void AwaitUnsafeOnCompleted<A, M>(ref A awaiter, ref M machine) where A : ICriticalNotifyCompletion where M : IAsyncStateMachine

struct GameTaskBuilder<T>
    static GameTaskBuilder<T> Create()
    GameTask<T> Task { get; }
    void Start<M>(ref M machine) where M : IAsyncStateMachine
    void SetStateMachine(IAsyncStateMachine machine)
    void SetResult(T result)
    void SetException(Exception e)
    void AwaitOnCompleted<A, M>(ref A awaiter, ref M machine) where A : INotifyCompletion where M : IAsyncStateMachine
    void AwaitUnsafeOnCompleted<A, M>(ref A awaiter, ref M machine) where A : ICriticalNotifyCompletion where M : IAsyncStateMachine
```

[Source](../csharp/H3Lib/src/GameTask.cs) · [Top](#functions)

### GameJob

Long work beside the game, such as reading or converting many files. The game goes on meanwhile, and you can show how far
it is:

```csharp
GameJob job = GameJob.Start("Counting words", job =>
{
    for (int i = 0; i < files.Length; i++)
    {
        job.Report((float)i / files.Length, Path.GetFileName(files[i]));
        words += File.ReadAllText(files[i]).Split(' ').Length;
    }
}, () => GameMessage.Show("Done", $"{words} words."));

page.Text(() => job.Status);     // on a WristPage or in ModPages: "Counting words: notes.txt, 42%"
```

The work must not touch the game or Unity in any way, and not Config.Shared either. What comes after it (onDone, onFailed)
runs on Unity's thread and may. For short waits in the middle of a function there is GameTask. New in 0.17.

```csharp
sealed class GameJob
    string Name { get; }
    GameJobState State { get; }
    bool IsDone { get; }

    // From 0 to 1, as the work last said, and what it was busy with.
    float Progress { get; }
    string Step { get; }

    // What went wrong; empty if nothing did.
    string Error { get; }

    // One line for the player: "Reading the maps: textures, 42%".
    string Status { get; }

    // onFailed gets the exception. It is in the log too.
    static GameJob Start(string name, Action<GameJob> work, Action? onDone = null, Action<Exception>? onFailed = null)

    // Work to do only once, not every time the game starts. It puts its files in the folder it gets, and onDone gets the folder
    // they are in: at once if they were made before. Raise version when the work makes something else than it used to, and it is
    // done again.
    //
    //   GameJob.Once("Making thumbnails", "thumbnails", 1,
    //       (job, folder) => File.WriteAllText(folder + "/a.txt", "..."),
    //       folder => Log.Info(File.ReadAllText(folder + "/a.txt")));
    //
    // The files are in <ModData>/<mod id>/cache/<cache>. If the game stops halfway nothing is kept and the next start does it
    // again, so what onDone finds is always whole. Work that failed is tried again at the next start too.
    static GameJob Once(string name, string cache, int version, Action<GameJob, string> work, Action<string>? onDone = null, Action<Exception>? onFailed = null)

    // Call this in the work, as often as you like: the log gets a line every few seconds at most. It is also where Stop ends the
    // work.
    void Report(float progress, string step = "")

    // Ends it at its next Report. Neither onDone nor onFailed runs.
    void Stop()

enum GameJobState { Running, Done, Failed, Stopped }
```

[Source](../csharp/H3Lib/src/GameJob.cs) · [Top](#functions)

## Sounds, models and pictures

### GameSound

Plays your own sound files (.wav, .ogg, .mp3) through the game's sound engine, FMOD, and the game's
own sounds.

```csharp
GameSound beep = GameSound.Load(ModData.Combine("Mods/mymod/beep.wav"));   // from OnLoad too
beep.Play(0.5f);                                 // in both ears, wherever the player is
beep.PlayAt(position);                           // from a place in the world
PlayingSound hum = beep.PlayOn(gun, loop: true); // from a thing, wherever it goes
hum.Pitch = 1.5f;
hum.Stop();

GameSound bang = GameSound.BuiltIn("bang.wav");  // sounds/bang.wav in the mod's folder

GameSound.PlayGameSound("event:/...", position); // GameSound.GameSounds lists the names
GameSound.WhenGameSoundStarts(s => { if (s.Name == "event:/...") { s.Silence(); beep.PlayAt(s.Position); } });
```

Your own sounds don't follow the game's volume settings (multiply by GameVolume for that), go through walls and go on while the game is
paused; the game's own do as they do in the game. On Unity's thread only.

```csharp
sealed class GameSound
    // Loads the whole file into memory. Throws if FMOD can't. In OnLoad the game's sound engine isn't there
    // yet: then FMOD gets it as it is first played, and that throws.
    static GameSound Load(string path)

    // From the mod's sounds folder: BuiltIn("beep.wav") is sounds/beep.wav. Throws if there is none.
    static GameSound BuiltIn(string name)

    // What is in a .wav, .ogg or .mp3 file. name is for errors.
    static GameSound FromBytes(byte[] file, string name = "sound")

    // How loud the player has the game's sound effects, 0 to 1. Your own sounds follow it if you multiply by it:
    // beep.Play(0.5f * GameSound.GameVolume). 1 while the game has no sound yet.
    static float GameVolume { get; }

    // In both ears. volume: 0 to 1. pitch: 2 is twice as fast and an octave higher.
    PlayingSound Play(float volume = 1, float pitch = 1, bool loop = false)

    // From a place in the world. Up to near metres away it is at full volume; it fades to nothing at far.
    // It ends when the scene changes.
    PlayingSound PlayAt(Vector3 position, float volume = 1, float pitch = 1, bool loop = false, float near = 1, float far = 50)

    // The same, following a thing. When that is destroyed a loop stops, and any other sound ends where it was.
    PlayingSound PlayOn(Component thing, float volume = 1, float pitch = 1, bool loop = false, float near = 1, float far = 50)
    PlayingSound PlayOn(GameObject thing, float volume = 1, float pitch = 1, bool loop = false, float near = 1, float far = 50)

    // Whether the last one you started still plays.
    bool IsPlaying { get; }

    // One of GameSounds by name, or what a wrapper gives you, such as atm.errorSound. The game treats it like
    // its own: volume settings, walls, echo, pausing. How far it is heard is up to the sound.
    static PlayingSound PlayGameSound(string name, Vector3 position)
    static PlayingSound PlayGameSound(string name, Component on)
    static PlayingSound PlayGameSound(EventReference sound, Vector3 position)
    static PlayingSound PlayGameSound(EventReference sound, Component on)

    // The names of all that are loaded now.
    static List<string> GameSounds { get; }
    static EventReference FindGameSound(string name)

    // Each time the game starts one of its sounds, before it is heard; also those of PlayGameSound, so don't play
    // the same one from here. From anywhere, OnLoad included. There can be many in a frame: be quick.
    static GameListener WhenGameSoundStarts(Action<StartingSound> action)

    // Writes a .wav of one tone, for beeps.
    static void WriteTone(string path, float hertz, float seconds)

// One of the game's own that is about to be heard, see GameSound.WhenGameSoundStarts. Only for use right there.
sealed class StartingSound
    string Name { get; }
    SoundParams Params { get; }

    // The thing it is on, if any.
    Transform? On { get; }
    Vector3 Position { get; }

    // Nobody hears it. For the game it still plays, so Sosigs do notice it.
    void Silence()

// A sound that was started. Changing one that has ended does nothing.
abstract class PlayingSound
    abstract bool IsPlaying { get; }
    abstract float Volume { get; set; }
    abstract float Pitch { get; set; }
    abstract bool Paused { get; set; }

    // Where it is heard from. Setting it makes a sound that follows a thing stay there.
    abstract Vector3 Position { get; set; }
    abstract void Stop()
```

[Source](../csharp/H3Lib/src/GameSound.cs) · [Top](#functions)

### GameModel

Your own 3D models in the game.

```csharp
static readonly GameModel crate = GameModel.BuiltIn("crate");   // models/crate.obj in the mod's folder
crate.PlaceInFront();                                           // or Place(position, rotation, solid: true)
crate.SpawnGrabbable(position);                                 // as an item, to pick up and throw
crate.Dress(gun);                                               // makes a gun look like a crate

GameModel ball = GameModel.Ball(0.1f, new Color(1, 0, 0));      // no file needed; also Box and Cylinder
```

Files are Wavefront .obj, which every 3D program can export, with their .mtl and PNG, JPG or .ktx textures: map_Kd, and
norm (or map_Bump), map_Pr and map_Pm for bumps, roughness and metal; see GameTexture. The build puts all of the mod's models folder into the mod; GameModel.Load reads one from disk instead. y is up
and a model's front is where z points; 1 is a metre, see Fit.

Loading and changing a model works on any thread, OnLoad included; showing it only on Unity's. Load each
one once and place it as often as you like. What you place goes when the game changes scenes, the model
stays until Dispose.

```csharp
sealed class GameModel : IDisposable
    string Name { get; }

    // One for each material. Change what you like, and call Refresh if the model is already in the scene.
    List<ModelPart> Parts { get; }

    // Empty: fill it with AddPart.
    GameModel(string name = "model")

    // From the mod's models folder: BuiltIn("crate") is models/crate.obj. Throws if there is none.
    static GameModel BuiltIn(string name)

    // An .obj file on disk, with its .mtl and textures beside it. Throws if it can't be read.
    static GameModel Load(string path)

    // In metres, around its middle.
    static GameModel Box(Vector3 size, Color color)
    static GameModel Ball(float diameter, Color color)
    static GameModel Cylinder(float diameter, float height, Color color)
    ModelPart AddPart(Color color, UnityEngine.Texture2D? texture = null)

    // Some of its parts as a model of their own, for something that moves by itself. The pictures stay with this one, which
    // must live as long.
    GameModel Take(string name, IEnumerable<ModelPart> parts)
    Vector3 Size { get; }

    // Makes the longest side this many metres and puts the middle at 0, 0, 0. For models in some other unit.
    GameModel Fit(float longest)

    // solid: things and bullets hit it. It doesn't move by itself.
    UnityEngine.GameObject Place(Vector3 position, bool solid = false)
    UnityEngine.GameObject Place(Vector3 position, Quaternion rotation, bool solid = false)

    // At arm's length in front of the player's chest, facing them. Null while there is no player.
    UnityEngine.GameObject? PlaceInFront(float distance = 0.5f, bool solid = false)

    // As one of the game's items, dressed up: the player can pick it up, throw it and put it away. It keeps
    // the item's weight and sound, and the game still takes it for that item. Without like, it is the
    // piece of junk that is nearest in size. Null if the game can't make the item. For a real item of your own, one the
    // game knows by its own name, use the mod Toppings.
    UnityEngine.GameObject? SpawnGrabbable(Vector3 position, ItemDef? like = null)

    // Shows the model instead of what an item looks like, and gives it the model's shape to bump into
    // things unless solid is false. The hand holds it at inHand, a place on the model. Doing it again
    // changes the model.
    void Dress(UnityEngine.GameObject item, Vector3 inHand = default, bool solid = true)

    // Shows changes in Parts, on everything of this model that is in the scene.
    void Refresh()

    // Frees the memory, and takes away everything that shows this model. Items it was put on become
    // invisible, so remove those yourself.
    void Dispose()
```

[Source](../csharp/H3Lib/src/GameModel.cs) · [Top](#functions)

### ModelPart

The triangles of a GameModel that have one material. Build them from shapes:

```csharp
ModelPart wood = model.AddPart(new Color(0.6f, 0.4f, 0.2f));
wood.AddBox(new Vector3(0, 0.05f, 0), new Vector3(0.3f, 0.1f, 0.2f));   // middle and size, in metres
```

or one by one with AddTriangle and AddQuad, or by filling Points and Triangles yourself. x is right, y up
and z forward. Works on any thread. After changing a model that is in the scene, call its Refresh.

```csharp
sealed class ModelPart
    string Name
    Color Color
    UnityEngine.Texture2D? Texture

    // Its bumps, and red: shade, green: roughness, blue: metal; from GameTexture with a TextureKind. The picture's roughness and
    // metal are multiplied by the two below.
    UnityEngine.Texture2D? NormalMap, RoughMetalMap
    float Roughness
    float Metal
    Color Glow
    bool BothSides

    // Triangles has three numbers for each: which Points, clockwise when you look at the front. Normals and
    // Uvs, where they are given, have one for each point.
    List<Vector3> Points
    List<Vector3> Normals
    List<Vector2> Uvs
    List<int> Triangles
    ModelPart(Color color, string name = "part")
    int AddPoint(Vector3 at, Vector3 normal, Vector2 uv)

    // Clockwise when you look at the front.
    void AddTriangle(Vector3 a, Vector3 b, Vector3 c)

    // Seen from the front: bottom left, top left, top right, bottom right. A texture fills it.
    void AddQuad(Vector3 bottomLeft, Vector3 topLeft, Vector3 topRight, Vector3 bottomRight)

    // A texture is on each side.
    void AddBox(Vector3 center, Vector3 size)

    // A texture goes once around it.
    void AddBall(Vector3 center, float diameter)

    // Standing up. A texture goes once around it, and is on both ends.
    void AddCylinder(Vector3 center, float diameter, float height)
```

[Source](../csharp/H3Lib/src/ModelPart.cs) · [Top](#functions)

### GameMaterial

Materials that look right in this game, in your colour or with your picture on them.

```csharp
renderer.material = GameMaterial.New(new Color(1, 0.8f, 0.2f), roughness: 0.3f, metal: 1);   // gold
```

They are copies of one that the game uses for its own things. They stay until GameMaterial.Free, so make
one of each and use it again. On Unity's thread only.

```csharp
static class GameMaterial
    // roughness: 0 is like a mirror, 1 is matt. metal: 0 or 1. The texture is multiplied by the colour.
    static UnityEngine.Material New(Color color, UnityEngine.Texture2D? texture = null, float roughness = 0.8f, float metal = 0)

    // Changes one that New made. glow: the colour it gives off by itself, black for none.
    static void Set(UnityEngine.Material material, Color color, UnityEngine.Texture2D? texture = null, float roughness = 0.8f, float metal = 0, Color glow = default, bool bothSides = false)

    // Bumps, and how rough and metal it is from place to place; null for neither. From GameTexture with TextureKind.Normal and
    // RoughMetal. Call it after Set, whose roughness and metal are multiplied by what is in the picture: give 1 and 1.
    // The mesh needs tangents for the bumps, which GameModel makes.
    static void SetMaps(UnityEngine.Material material, UnityEngine.Texture2D? normal, UnityEngine.Texture2D? roughMetal)
    static void Free(UnityEngine.Material material)
```

[Source](../csharp/H3Lib/src/GameMaterial.cs) · [Top](#functions)

### GameTexture

```csharp
// Your own pictures on things in the game.
//
//   UnityEngine.Texture2D wood = GameTexture.Load(ModData.Combine("mymod/wood.png"));   // PNG or JPG
//   UnityEngine.Texture2D wood = GameTexture.BuiltIn("wood.png");                       // models/wood.png in the mod's folder
//   renderer.material = GameMaterial.New(new Color(1, 1, 1), wood);
//
// They stay until GameTexture.Free, so load each once. One of 1024 x 1024 takes about 5 MB.
// The game's materials don't use a picture's alpha to see through it but for how rough it is: 255 is
// matt, 0 is shiny. solid: true makes all of it matt.
//
// For the maps of a material, see GameMaterial.SetMaps:
//
//   GameTexture.Load(path, TextureKind.Normal);       // a normal map as Blender and glTF have them, with y up
//   GameTexture.Load(path, TextureKind.RoughMetal);   // red: shade, green: roughness, blue: metal, as in glTF
//
// Besides PNG and JPG it reads .ktx (version 1) with ASTC in it, which the game's own pictures are: a sixth of the
// memory or less. The bottom row comes first in it, and a normal map must have x in alpha and y in the rest already.
//
// On Unity's thread only.
enum TextureKind { Color, Normal, RoughMetal }

static class GameTexture
    static UnityEngine.Texture2D Load(string path, TextureKind kind)
    static UnityEngine.Texture2D BuiltIn(string name, TextureKind kind)
    static UnityEngine.Texture2D FromBytes(byte[] file, TextureKind kind, string name = "texture")
    static UnityEngine.Texture2D Load(string path, bool solid = false)
    static UnityEngine.Texture2D BuiltIn(string name, bool solid = false)

    // The contents of a PNG or JPG file.
    static UnityEngine.Texture2D FromBytes(byte[] file, bool solid = false, string name = "texture")

    // From your own pixels, row by row from the bottom.
    static UnityEngine.Texture2D FromPixels(int width, int height, ReadOnlySpan<Color32> pixels, string name = "texture")

    // Whatever still uses it turns white.
    static void Free(UnityEngine.Texture2D texture)
```

[Source](../csharp/H3Lib/src/GameTexture.cs) · [Top](#functions)

## Hooks and events

### Hook

Runs your code when the game calls one of its methods. Take the object it runs on (unless the method is
static) and as many of its parameters as you need, with their types written out:

```csharp
Hook.After(VendOS.Methods.Start, (VendOS os) => Log.Info($"{os.name} started"));
HookListener l = Hook.Before(Transform.Methods.SetParent, (Transform child, Transform? parent) => ...);
l.Stop();
```

To change something, take a HookArg&lt;T&gt; for a parameter, or a HookCall after the parameters:

```csharp
Hook.Before(Thing.Methods.AddRecoil, (Thing thing, HookArg<float> amount) => amount.Value *= 0.5f);
Hook.Before(Thing.Methods.Explode, (Thing thing, HookCall call) => call.Skip());
Hook.After(Thing.Methods.GetDamage, (Thing thing, HookCall<float> call) => call.Result *= 2);
```

Objects come as their wrapper or nint, structs and enums as the generated ones. If a type is wrong, or the
method can't be hooked, you get an exception that says so and nothing has changed. Several functions on one
method run in the order they were added. An exception in one is logged, and the rest still runs; one in the
game's method is logged too, its caller gets 0, false or null, and the functions after it don't run.
Calling the same method from your function runs your function again, so change arguments with HookArg
instead. Each call costs a little (a wrapper or two, and a box in the game for a number or struct it gives
back): fine for things that run each frame, not for a method called thousands of times in one.

Methods of generic classes, and some rare kinds of parameters, only work with Hook.Install below or not
at all.

What gets caught: hooking swaps the code pointer in the method's MethodInfo (methodPointer, and
virtualMethodPointer when it was the same). Calls the game makes through il2cpp (Unity messages
like Start and Update, runtime_invoke, virtual and interface calls) then go to your function.

Virtual calls are caught whenever you install the hook, for the class itself and for subclasses that
don't override the method; hook an override separately.

It does NOT catch calls compiled code makes directly to the method (a non-virtual C# call inside
the game, e.g. MainMenu code calling SaveSlotButtonNew.Redraw): those jump straight to the
original. Hook something Unity calls if you need to see every call.

Hook.Install is the same without the comfort, for when you need the speed: your function is called directly.
Hooks chain: each mod keeps the pointer it replaced and calls it, so the original still runs once.

```csharp
static delegate* unmanaged<nint, nint, void> origStart;

[UnmanagedCallersOnly]
static void StartHook(nint self, nint method)
{
    try { ... } catch (Exception e) { Log.Error("StartHook", e); }   // never let one escape
    origStart(self, method);
}

Hook.Install(VendOS.Methods.Start, (delegate* unmanaged<nint, nint, void>)&StartHook,
    o => origStart = (delegate* unmanaged<nint, nint, void>)o);
```

The hook's signature is the method's as compiled: self first (instance methods), then the
parameters (objects as nint, value types as themselves), then the MethodInfo* as the last nint.
An exception escaping an [UnmanagedCallersOnly] method kills the game, so catch everything.

If the game's method throws when you call it like this, its exception jumps over your C# code. .NET doesn't
know, and the game may crash much later. For a method that can throw use Hook.Before and Hook.After, which
catch it.

```csharp
static class Hook
    // Installs the hook. keepOriginal gets the code pointer it replaces, before the hook can run: cast
    // it to your function pointer type and call it to run the original (and any hooks installed before yours).
    static void Install(Il2CppMethod method, void* replacement, Action<nint> keepOriginal)

    // The same, returning the code pointer it replaced. The game may call your hook before you have
    // stored that, so only use it where the method can't be running yet.
    static nint Install(Il2CppMethod method, void* replacement)
```

[Source](../csharp/H3Lib/src/Hook.cs) · [Top](#functions)

### HookCall

The call that is going on. Take one as an extra parameter, after the ones you need:

```csharp
Hook.Before(Player.Methods.Update, (Player player, HookCall call) => call.Skip());
```

```csharp
// Your function on a game method. Keep it if you want to stop listening.
sealed class HookListener
    // From any thread, also from inside your function.
    void Stop()

struct HookCall : IHookPart
    // Don't run the game's method. If it gives something back that is 0, false or null then; take a
    // HookCall<T> to choose it. Only for Hook.Before.
    void Skip()

    // Whether someone skipped the game's method. Your other functions still run then.
    bool Skipped { get; }

// The same for a method that gives back a T.
//
//   Hook.After(Thing.Methods.GetDamage, (Thing thing, HookCall<float> call) => call.Result *= 2);
//   Hook.Before(Thing.Methods.CanFire, (Thing thing, HookCall<bool> call) => call.Skip(true));
struct HookCall<T> : IHookPart
    // What the method gives back. Set it after the method has run; before, use Skip(result).
    T Result { get; set; }

    // Don't run the game's method, and give back this instead. Only for Hook.Before.
    void Skip(T result)
    bool Skipped { get; }

// A parameter that you can change before the method runs. Take HookArg<float> where the method takes a float:
//
//   Hook.Before(Thing.Methods.AddRecoil, (Thing thing, HookArg<float> amount) => amount.Value *= 0.5f);
//
// Works for objects and strings too. A ref or out parameter can also be changed after the method.
struct HookArg<T> : IHookPart
    T Value { get; set; }
```

[Source](../csharp/H3Lib/src/HookCall.cs) · [Top](#functions)

### GameEvent


```csharp
// Listening to the game's own events. The generated wrappers have a Listen method for each:
//
//   player.ListenOnTakeDamage(damage => Log.Info("ouch"));
//   GameListener l = gun.ListenOnGrab(hand => ...);
//   l.Stop();
//
// Your function runs on whatever thread the game raises the event on, nearly always Unity's. An
// exception in it is logged, not passed on. It is kept until Stop, also when the game object is gone,
// so for things that come and go keep the function small or call Stop.
sealed class GameListener
    void Stop()

static class GameEvent
    delegate void Handler(ref EventValues values)

    // owner: the object, or 0 for a static event. name: the event (add_name) or the field with the delegate.
    // signature: what the handler expects, as Signature gives it. A game update can change an event, and reading
    // the wrong types would crash, so then this throws. The generated wrappers pass it.
    static GameListener Listen(Il2CppClass type, nint owner, string name, Handler handler, string? signature = null)

// A value that an event lets you change: sosig.ListenModifySpeed(speed => speed.Value *= 2).
// Only use it inside your function; the value is gone afterwards.
struct Changeable<T> where T : unmanaged
    ref T Value { get; }

// What an event was raised with, read in order. The generator picks the call for each parameter by
// arm64's rules for passing arguments.
struct EventValues
    // Objects, whole numbers, enums, bools, and structs up to 16 bytes that aren't all floats.
    T Whole<T>(GameItem<T> item)

    // Structs over 16 bytes: a pointer to them.
    T Pointed<T>(GameItem<T> item)

    // A float, or a struct of up to four of them such as Vector3: one register each.
    T Floats<T>(GameItem<T> item)

    // A value the listener may change.
    Changeable<T> Changeable<T>() where T : unmanaged
    double Double()
```

[Source](../csharp/H3Lib/src/GameEvent.cs) · [Top](#functions)

## Game objects and lists

### GameObjects

Unity's generic functions, which the game's code doesn't have for every type:

```csharp
FirearmBase? gun = thing.GetComponent<FirearmBase>();
FirearmBase[] guns = GameObjects.All<FirearmBase>();
ItemFirearmDef? def = item.GetProperty<ItemFirearmDef>();
```

On Unity's thread only.

```csharp
static class GameObjects
    // Every one in the loaded scenes. Slow, so not every frame.
    static T[] All<T>(bool includeInactive = false) where T : Object, IWrapper<T>
    static T? GetComponent<T>(this GameObject o) where T : Component, IWrapper<T>
    static T? GetComponent<T>(this Component c) where T : Component, IWrapper<T>

    // Whether it is there and not destroyed. Unity's == null says that too, but ours only compares pointers.
    // For objects you have kept: a script (MonoBehaviour) can be asked as long as its scene is there. Others, and scripts after
    // that, need a GcHandle: the game uses the memory of what it cleared up again, and asking that can crash.
    static bool IsAlive(this Object? o)

    // On the object itself or the first one below it.
    static T? GetComponentInChildren<T>(this GameObject o, bool includeInactive = false) where T : Component, IWrapper<T>
    static T? GetComponentInChildren<T>(this Component c, bool includeInactive = false) where T : Component, IWrapper<T>

    // On the object itself or the nearest one above it.
    static T? GetComponentInParent<T>(this GameObject o, bool includeInactive = false) where T : Component, IWrapper<T>
    static T? GetComponentInParent<T>(this Component c, bool includeInactive = false) where T : Component, IWrapper<T>
    static T AddComponent<T>(this GameObject o) where T : Component, IWrapper<T>
    static bool HasProperty<T>(this ItemDef item) where T : ItemDefProperty, IWrapper<T>
    static T? GetProperty<T>(this ItemDef item) where T : ItemDefProperty, IWrapper<T>
```

[Source](../csharp/H3Lib/src/GameObjects.cs) · [Top](#functions)

### GameSingleton

Behind the generated X.I of the game's managers (Player.I, Input.I, Items.I, ...): the one object of
that class, null while there is none. On Unity's thread only.

```csharp
static class GameSingleton<T> where T : Il2CppObject, IWrapper<T>
    static T? Get()
```

[Source](../csharp/H3Lib/src/GameSingleton.cs) · [Top](#functions)

### GameRef

The game's ExternalReference&lt;T&gt;: how it points at items, rounds, scenes and other content by id,
without loading them.

```csharp
ItemDef? item = loadout.Primary.Asset;
loadout.Primary = GameRef<ItemDef>.To(other.RefId.RefId);
```

It is a struct: to change one inside another object, set the whole field.

```csharp
// Every generated wrapper class can be made from a pointer, also where its type is a type parameter.
interface IWrapper<T> where T : class

struct GameRef<T> where T : Il2CppObject, IWrapper<T>
    // The same without the type; the generic one has the same fields.
    ExternalReference Plain
    static GameRef<T> To(string refId)
    string? RefId { get; }
    bool IsEmpty { get; }

    // What it points at. The game looks it up the first time.
    T? Asset { get; }
```

[Source](../csharp/H3Lib/src/GameRef.cs) · [Top](#functions)

### GameList

A List&lt;T&gt;. Adding and removing call the list's own methods.

```csharp
// An array (T[]). Its length can't change: put a longer one in its place, see Resized.
sealed class GameArray<T> : Il2CppObject, IReadOnlyList<T>
    // From a pointer: GameArray<int>.From(p, GameItem.Value<int>()), null for 0.
    static GameArray<T>? From(nint p, GameItem<T> item)
    int Length { get; }
    int Count { get; }
    T this[int index] { get; set; }

    // A new array of the same kind with the same items, cut off or with empty ones at the end.
    GameArray<T> Resized(int length)
    IEnumerator<T> GetEnumerator()

// New arrays from C# values. Nothing keeps a new one alive until the game has it: hand it over right
// away, or hold a GcHandle.
static class GameArray
    // GameArray.Of<Color32>(Il2CppClass.Find("UnityEngine", "Color32"), pixels)
    static GameArray<T> Of<T>(Il2CppClass itemClass, ReadOnlySpan<T> values) where T : unmanaged

    // GameArray.Of(Transform.GameClass, Transform.From, transforms)
    static GameArray<T?> Of<T>(Il2CppClass itemClass, Func<nint, T?> from, IReadOnlyList<T?> objects) where T : Il2CppObject
    static GameArray<string?> Strings(IReadOnlyList<string> strings)

sealed class GameList<T> : Il2CppObject, IReadOnlyList<T>
    static GameList<T>? From(nint p, GameItem<T> item)
    int Count { get; }
    T this[int index] { get; set; }
    void Add(T value)
    void Insert(int index, T value)
    void RemoveAt(int index)
    void Clear()
    IEnumerator<T> GetEnumerator()

// How the items of an array or list are stored. The generated wrappers pick the right one.
abstract class GameItem<T>

static class GameItem
    // Numbers, enums and structs without objects in them.
    static GameItem<T> Value<T>() where T : unmanaged

    // Structs that have objects (or strings, arrays...) in them.
    static GameItem<T> Struct<T>() where T : unmanaged

    // Wrapped classes: GameItem.Object(Transform.From).
    static GameItem<T?> Object<T>(Func<nint, T?> from) where T : Il2CppObject
    static GameItem<string?> String

    // Objects without a wrapper, as their pointer.
    static GameItem<nint> Pointer
```

[Source](../csharp/H3Lib/src/GameList.cs) · [Top](#functions)

### GameDictionary

A Dictionary&lt;K, V&gt;.

```csharp
sealed class GameDictionary<K, V> : Il2CppObject, IReadOnlyDictionary<K, V>
    static GameDictionary<K, V>? From(nint p, GameItem<K> key, GameItem<V> value)
    int Count { get; }

    // Reading a key that isn't there throws; see TryGetValue.
    V this[K key] { get; set; }
    bool TryGetValue(K key, out V value)
    bool ContainsKey(K key)
    bool Remove(K key)
    void Clear()
    IEnumerable<K> Keys { get; }
    IEnumerable<V> Values { get; }
    IEnumerator<KeyValuePair<K, V>> GetEnumerator()

// A HashSet<T>.
sealed class GameSet<T> : Il2CppObject, IReadOnlyCollection<T>
    static GameSet<T>? From(nint p, GameItem<T> item)
    int Count { get; }
    bool Contains(T item)

    // False if it was there already.
    bool Add(T item)
    bool Remove(T item)
    void Clear()
    IEnumerator<T> GetEnumerator()
```

[Source](../csharp/H3Lib/src/GameDictionary.cs) · [Top](#functions)

### GcHandle

Keeps a game object alive and findable across frames: the game's garbage collector doesn't see
the nint pointers a mod holds, but it does see a GC handle. Dispose frees the handle.

```csharp
var keep = new GcHandle(sprite);   ...   nint s = keep.Target;   ...   keep.Dispose();
```

For an object the mod needs for the rest of the game, GcHandle.KeepForever(obj).

```csharp
sealed class GcHandle : IDisposable
    GcHandle(nint obj, bool pinned = false)

    // Remembers the object without keeping it alive: Target becomes 0 once the game has collected it.
    static GcHandle Weak(nint obj)

    // The object, or 0 once freed.
    nint Target { get; }
    void Dispose()
    static nint KeepForever(nint obj)
```

[Source](../csharp/H3Lib/src/GcHandle.cs) · [Top](#functions)

## Low level

### VendoApps

Adding apps to a vendo (Footlong.VendOS). The same steps as h3lib's C++ h3lib::vendo.

An app is a copy of the FivR app (the simplest one) with its App fields changed: name, colour,
icon. Its view keeps FivR's Background, hides FivR's Image and reuses FivR's "Text (TMP)" for a
text page. Swapping the component or adding new UI crashed VendOS.Start.

Call these from a VendOS.Start hook, BEFORE calling the original: VendOS picks the app up with the
others while it starts.

```csharp
VendoApps.Add(new VendOS(self), new AppSpec("MYAPP", new Color(0.2f, 0.6f, 0.3f), icon, "Hello"));
origStart(self, method);
```

Game exceptions come out as Il2CppException, so call from inside the hook's try block.

```csharp
// What VendoApps.Add makes. Icon null keeps FivR's; Text (TextMeshPro rich text) null or empty
// leaves FivR's page alone.
sealed record AppSpec(string Name, Color Color, UnityEngine.Sprite? Icon = null, string? Text = null)

static class VendoApps
    // Optional: finds the classes used below, so that a missing one throws in OnLoad, not in the hook.
    static void Init()

    // All the steps in one go. Null if it failed (logged) or an app with that name is already there.
    static App? Add(VendOS vendos, AppSpec spec)

    // VendOS._appContainer, the parent of every app; logs if null.
    static UnityEngine.Transform? Container(VendOS vendos)

    // The direct child of the container with that name, or null.
    static UnityEngine.Transform? Find(UnityEngine.Transform container, string name)

    // Copies FivR under its own parent, right after it, and names the GameObject.
    static App? CopyFivR(UnityEngine.Transform container, string name)

    // App._appName (the string is kept alive) and App._appColor.
    static void SetNameColor(App app, string name, Color color)

    // Hides the view's Image, disables FivR's HighFiveCounter and slap detection, and stretches the reused text over the
    // view with a 5% margin: white, top-left, in the size of the vendo's first text (6 if none).
    // Returns that font size.
    static float SetTextPage(VendOS vendos, App app, string text)

    // A Sprite from RGBA pixels, bottom row first (Unity's order). The texture is RGBA32 with mipmaps
    // and its CPU copy is dropped after upload, like the game's own icons: a readable single-mip ARGB32
    // texture crashed Unity when used as an app icon. Width and height should be powers of two.
    // The texture and sprite are kept for the rest of the game. Null on failure (logged).
    static UnityEngine.Sprite? MakeSprite(int width, int height, ReadOnlySpan<Color32> pixels)
```

[Source](../csharp/H3Lib/src/VendoApps.cs) · [Top](#functions)

### GameDelegate

Turns C# functions into delegates the game can call, for events such as Button.onClick.

```csharp
button.onClick!.AddListener(GameDelegate.UnityAction(button, () => Log.Info("clicked")));
GameDelegate.Listen<float>(slider.onValueChanged!, slider, v => Log.Info($"{v}"));
```

target is any live game object that lives as long as the delegate is used, such as the button.
The C# function is kept for the rest of the game. An exception in it is logged, not passed on.


```csharp
static class GameDelegate
    static UnityAction UnityAction(nint target, Action action)

    // A System.Action, for the game's functions that ask for one, such as NPCDialogBox.AddDialogButton.
    static nint Action(nint target, Action action)

    // Listens to a UnityEvent<T> (or a class made from one, like SliderEvent). T: bool, int or float.
    static void Listen<T>(nint unityEvent, nint target, Action<T> action) where T : unmanaged

    // A System.Func<float>; type is that class, e.g. from the field it goes in (Il2CppField.Class).
    static nint FloatFunc(Il2CppClass type, nint target, Func<float> function)
```

[Source](../csharp/H3Lib/src/GameDelegate.cs) · [Top](#functions)

### Il2Cpp

The game's il2cpp runtime, through the C API libil2cpp.so exports (found with dlsym).
ModHost calls Init before the mod's OnLoad; everything else here needs it to have succeeded.

Pointers to game objects (nint) are not seen by the game's garbage collector: like a raw pointer
in C++, one kept across frames can be freed under you. The game's own scripts (MonoBehaviours, such as Player or
FirearmBase) stay as long as they are in the scene. For anything else, also a GameObject or Transform,
hold a GcHandle or ask for it again.

```csharp
static class Il2Cpp
    static bool Ready { get; }
    static bool Init()

    // New game (System.String) string.
    static nint String(string s)

    // C# copy of a game string; null for a null pointer.
    static string? ToManaged(nint il2cppString)
    static Il2CppClass ClassOf(nint obj)

    // Pointer to a boxed value's data (the object pointer itself is the box header).
    static void* Unbox(nint boxed)
    static T Unbox<T>(nint boxed) where T : unmanaged

    // Game array data starts 32 bytes in (klass, monitor, bounds, length on 64-bit).
    static T* ArrayData<T>(nint array) where T : unmanaged
    static long ArrayLength(nint array)

    // Stores an object in a game array of objects. Don't write to ArrayData<nint> yourself: the game's
    // garbage collector has to be told.
    static void SetArrayItem(nint array, int index, nint item)

    // New game string[], as a pointer. GameArray.Strings gives a typed one.
    static nint StringArray(IReadOnlyList<string> strings)

// An exception thrown by game code called through Il2CppMethod.Invoke.
sealed class Il2CppException(string message, nint exception) : Exception(message)
    nint GameException { get; }
```

[Source](../csharp/H3Lib/src/Il2Cpp.cs) · [Top](#functions)

### Il2CppClass

A game class (Il2CppClass*). Find with Il2CppClass.Find("Footlong.VendOS", "VendOS").

```csharp
struct Il2CppClass(nint ptr) : IEquatable<Il2CppClass>
    nint Ptr { get; }
    bool IsNull { get; }
    string Name { get; }
    string Namespace { get; }
    string FullName { get; }
    Il2CppClass Parent { get; }

    // Whether it is that class or comes from it.
    bool Is(Il2CppClass other)

    // The class's System.Type object, for game methods that take a Type (GetComponent(Type), ...).
    nint TypeObject { get; }

    // Searches every loaded assembly. Returns a null class (and logs) if there is none.
    static Il2CppClass TryFind(string ns, string name)

    // A class nested in this one (Outer/Inner), or a null class (logged).
    Il2CppClass TryNested(string name)
    Il2CppClass Nested(string name)

    // Like TryFind, but throws when the class is missing.
    static Il2CppClass Find(string ns, string name)

    // The non-generic method declared on this class (not inherited) with this name and these exact
    // parameter types, as il2cpp names them: "System.Boolean", "UnityEngine.Vector3",
    // "System.Collections.Generic.List<UnityEngine.GameObject>". No parameters = no types.
    // On failure logs every overload with that name, so the right spelling is in the log.
    Il2CppMethod TryMethod(string name, params string[] paramTypes)
    Il2CppMethod Method(string name, params string[] paramTypes)
    List<Il2CppMethod> Methods()
    Il2CppField TryField(string name)
    Il2CppField Field(string name)

    // A new, unconstructed instance (no constructor runs).
    nint New()
    bool Equals(Il2CppClass other)
```

[Source](../csharp/H3Lib/src/Il2CppClass.cs) · [Top](#functions)

### Il2CppMethod

A game method (MethodInfo*). Find with klass.Method("set_InHubMode", "System.Boolean").

Two ways to call it:
 - Call / CallVoid / CallStatic / CallStaticVoid jump straight to the compiled code, like the

```csharp
 game's own calls. Fast, but a C# exception thrown inside the game method is not caught: it
 crashes the game. Fine for getters, setters and Unity calls that don't throw.
 Arguments: objects as nint, value types as themselves (bool, int, float, Vector3...).
```

 - Invoke goes through il2cpp_runtime_invoke, which catches game exceptions and rethrows them

```csharp
 here as Il2CppException. Slower; use it for game code that may throw.
```

Both go through the method's current code pointer, so they run any hooks installed on it.

```csharp
struct Il2CppMethod(nint ptr)
    nint Ptr { get; }
    bool IsNull { get; }

    // MethodInfo starts with the compiled code pointer (methodPointer), then virtualMethodPointer.
    // 0 on Mono, which has the code somewhere else.
    nint CodePointer { get; }
    string Name { get; }
    bool IsGeneric { get; }
    int ParamCount { get; }
    Il2CppClass DeclaringClass { get; }
    string ParamTypeName(int i)
    R Call<R>(nint self) where R : unmanaged
    R Call<A, R>(nint self, A a) where A : unmanaged where R : unmanaged
    R Call<A, B, R>(nint self, A a, B b) where A : unmanaged where B : unmanaged where R : unmanaged
    void CallVoid(nint self)
    void CallVoid<A>(nint self, A a) where A : unmanaged
    void CallVoid<A, B>(nint self, A a, B b) where A : unmanaged where B : unmanaged
    R CallStatic<R>() where R : unmanaged
    R CallStatic<A, R>(A a) where A : unmanaged where R : unmanaged
    R CallStatic<A, B, R>(A a, B b) where A : unmanaged where B : unmanaged where R : unmanaged
    void CallStaticVoid<A>(A a) where A : unmanaged
    void CallStaticVoid<A, B>(A a, B b) where A : unmanaged where B : unmanaged

    // The override that obj's class actually runs (virtual and interface methods); itself otherwise.
    // Direct calls and runtime_invoke both run exactly the MethodInfo given, so resolve first.
    Il2CppMethod ForObject(nint obj)

    // runtime_invoke with arguments already laid out (see Invoke); no allocation. Used by the
    // generated wrappers.
    nint InvokeRaw(nint self, nint* args)

    // Calls through il2cpp_runtime_invoke. self is 0 for a static method. Each argument is passed
    // the way il2cpp wants it: an object as its pointer, a value type as a POINTER TO the value
    // (Arg.Of(&myVector)). Returns the result as an object: the object itself for reference types,
    // a box for value types (Il2Cpp.Unbox<T>), 0 for void. Game exceptions become Il2CppException.
    nint Invoke(nint self, params nint[] args)

// Helpers for Il2CppMethod.Invoke arguments.
static class Arg
    // A value-type argument: pass the address of a local (Arg.Of(&v)); il2cpp copies it.
    static nint Of<T>(T* value) where T : unmanaged
```

[Source](../csharp/H3Lib/src/Il2CppMethod.cs) · [Top](#functions)

### Il2CppField

A field of a game class (FieldInfo*). Find with klass.Field("_vendOS").

il2cpp's field_set_value takes a reference-type value as the object pointer itself but a value
type as a pointer to the value; passing &obj for an object field crashed MODR 0.1.1-0.1.8.
So there are two pairs here: GetObject/SetObject for fields that hold objects (classes, strings,
arrays) and Get&lt;T&gt;/Set&lt;T&gt; for value-type fields (int, bool, float, Vector3, enums as their int).

```csharp
struct Il2CppField(nint ptr)
    nint Ptr { get; }
    bool IsNull { get; }

    // The class of what the field holds.
    Il2CppClass Class { get; }
    nint GetObject(nint obj)
    void SetObject(nint obj, nint value)
    T Get<T>(nint obj) where T : unmanaged
    void Set<T>(nint obj, T value) where T : unmanaged

    // Static fields: same split between objects and value types.
    nint GetStaticObject()
    void SetStaticObject(nint value)
    T GetStatic<T>() where T : unmanaged
    void SetStatic<T>(T value) where T : unmanaged

    // Byte offset of the field inside an instance (including the 16-byte object header).
    nuint Offset { get; }
```

[Source](../csharp/H3Lib/src/Il2CppField.cs) · [Top](#functions)

### Il2CppObject

Base of the typed wrappers (H3Game.UnityEngine.Transform, H3Game.Footlong.VendOS, ...): a game
object pointer plus C# properties and methods that call the game. Wrappers are cheap and made on
demand; two wrappers of the same object are equal (==). Wrap a pointer with X.From(ptr), which
gives null for 0.

A wrapper does not keep its object alive (see GcHandle) and does not check that the pointer
really is that class: wrapping the wrong object calls the wrong code.

```csharp
abstract class Il2CppObject(nint ptr) : IEquatable<Il2CppObject>
    nint Ptr { get; }
    Il2CppClass Class { get; }
    bool Equals(Il2CppObject? other)
```

[Source](../csharp/H3Lib/src/Il2CppObject.cs) · [Top](#functions)
