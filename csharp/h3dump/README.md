# H3Dump

Tool mod for [H3Lib](../H3Lib): writes the type information of every class the game has loaded
(fields, methods with parameter and return types, properties, enum values; not the .NET base
library) to `<ModData>/h3dump.json`, which `tools/gen_wrappers.py` turns into H3Lib's generated
wrappers. Not for normal play: install it, start the game to the start screen, remove it.

It dumps on the first `MainMenuController.Update`, not in `load()`: `load()` runs on a thread
il2cpp's GC doesn't know, and reading 19,500 classes there starts a collection that aborts the game.
`h3dump.cfg` with `trace=1` logs each class as it is read, for finding one that crashes il2cpp
(asking for the class of a by-ref or pointer type does; the dumper avoids that).

Game 20261221A: 19,539 classes, 47 MB, about 10 s under Venture. 20261210B had 19,520.
