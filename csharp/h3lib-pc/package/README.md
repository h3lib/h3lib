# H3Lib for RETUBED

Runs mods made with H3Lib: the same `.qmod` files as in the Quest version of H3VR2.

1. In RETUBED, open **Mods**, turn mods on, press **Install from PC** and choose this zip.
2. Put the mods' `.qmod` files in `recompdata\mods\BepInEx\plugins`, in RETUBED's `app` folder.
3. Start the game. The board right of the stairs in the hub has `<` and `>` now, and a page that lists your mods.

Keep the `.qmod` files out of H3Lib's own folder: an update replaces that. Only mods made with the shared H3Lib work, not every Quest mod.

Settings are in `recompdata\mods\BepInEx\config\H3Lib`. Problems: https://github.com/h3lib/h3lib/issues, with `recompdata\mods\BepInEx\LogOutput.log`.

H3Lib has the MIT licence (`LICENSE.txt`). The folder `dotnet` holds Microsoft's .NET 10, unchanged but without some files that aren't needed. It has its
own terms, in `dotnet\LICENSE.txt` and `dotnet\ThirdPartyNotices.txt`; by using or sharing this you agree to those too. Made by fans; not affiliated with
the game's developers, RETUBED or Microsoft.
