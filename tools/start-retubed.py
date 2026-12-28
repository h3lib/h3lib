"""Starts RETUBED with mods, as its launcher does. XR_RUNTIME_JSON says which headset. Used by test-retubed.ps1.
python start-retubed.py <RETUBED's app folder> [options for its launch.py]"""
import os, subprocess, sys

app = os.path.abspath(sys.argv[1])
data, game = os.path.join(app, 'recompdata'), os.path.join(app, 'recompdata', 'game')
sys.path[:0] = [os.path.join(app, 'app', 'converter', 'recomp', 'release')]
import mods  # RETUBED's own

os.environ[mods.NO_CONSOLE_ENV] = '1'
arguments = mods.start(data, game, print)
if not arguments:
    sys.exit('mods are off in RETUBED')
sys.exit(subprocess.run([sys.executable, os.path.join(game, 'launch.py'), '--no-sound', *sys.argv[2:], '--', *arguments,
                         '-screen-fullscreen', '0', '-screen-width', '1280', '-screen-height', '720']).returncode)
