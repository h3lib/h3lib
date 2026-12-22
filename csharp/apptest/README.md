# Test: vendo apps

Test mod for H3Lib's `VendoApp`, and a small example of one (`DemoApp` in `src/AppTestMod.cs`).
Not for players.

It adds a TESTR app to every vendo, then on the first one clicks the launcher and the controls, scrolls,
visits a second page, checks the saved settings (`testr.cfg`, which it overwrites) and opens the app again. Clicks go through the vendo's own "shoot the
screen" code, so they pass the canvas and raycaster like a real one; VR hands and pointers use another
raycaster, which this does not test.

It also photographs the vendo with a second camera: `<ModData>/apptest-*.png`. Handy for looking at any vendo mod without a person in the headset.

`<ModData>/apptest.cfg` with `press=APP|step|step...` replaces the test: it opens that app (any mod's) and
does the steps, logging and photographing the app after each. A step is a text, to press the button in the
same row, or `text>number`, to move the slider with that label. `vendo=2` uses Sandbox Vendo's copy.

Pass: `app test done, 0 failed`, with one `in a game event: ... on purpose` error and no others. Look at
the pictures too: the checks missed a wrong number and a misplaced slider handle in run 44.
