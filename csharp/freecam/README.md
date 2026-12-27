# Test: free camera (TEST ONLY)

Shows a test run in a window on the PC, from a camera that you fly around yourself. The game doesn't get your keys and the player isn't
moved. `tools/freecam.ps1` installs it for a run, opens the window and takes it out again, in every run without `-NoFreecam`.

It draws 854 x 480 up to 15 times a second, and only while the window is open and not minimised. Drawing does cost the game some time, so leave
it out of runs that measure the frame rate.
