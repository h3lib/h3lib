# The guide to the game's classes

For mods in C# with [H3Lib](../../csharp/H3Lib/README.md); all code in it is C#. How to do common things is in the [recipes](recipes.md).

One page with every class of H3VR2's own code: what it is for, its members, its name in H3Lib, the
events you can listen to, and which classes use it. Make it, then double-click `index.html`; it works
offline.

```powershell
python tools\gen_guide.py metadata\h3dump.json
```

It needs only Python and the `h3dump.json` that the H3Dump mod writes. The page isn't in git: make it
again when the notes, the game or `tools/gen_wrappers.py` change. `--notes` and `--out` take other places.

Search with `/`. Links go by the address: `index.html#Footlong.Player` opens a class,
`#Footlong.Player:OnDie` one of its members.

## Notes

`notes/*.json`, one or more files for each area. All of them end up in the page:

```json
{
  "Footlong.Player": {
    "area": "Player",
    "summary": "What it is and what a modder does with it.",
    "sure": "clear",
    "use": "Player.I?.ListenOnDie(d => Log.Info(\"died\"));",
    "members": { "OnDie": { "note": "Raised when the player dies.", "sure": "clear" } }
  }
}
```

- Classes go by their full name in the dump, nested ones as `Namespace.Outer/Inner`. Members go without
  parameters, so a note covers all overloads.
- `sure`: `tested` (seen working in our tests or mods), `clear` (the name and types leave no real doubt) or
  `guess`. The page shows it next to each note.
- Notes are plain text. Put code in backticks; a class name in them, such as `` `Footlong.Player` `` or
  `` `Footlong.Player:OnDie` ``, becomes a link.
- The script warns about classes and members the dump doesn't have, and about two notes for the same thing
  (the first file's is kept).
