# Test: vendo apps

Test mod for H3Lib's `VendoApp`, and a small example of one (`DemoApp` in `src/AppTestMod.cs`).
Not for players.

It adds a TESTR app to every vendo, then on the first one clicks the launcher, clicks a button, presses
one that throws, goes home and opens the app again. Clicks go through the vendo's own "shoot the
screen" code, so they pass the canvas and raycaster like a real one; VR hands and pointers use another
raycaster, which this does not test.

It also photographs the vendo with a second camera: `<ModData>/apptest-home.png`, `-app.png`,
`-pressed.png`. Handy for looking at any vendo mod without a person in the headset.

Pass: `after clicking the launcher: open True`, `after clicking the button: pressed 1`, one
`in a game event: ... on purpose` error, and `app test done` with no other errors.
