# Runs the checks in Venture, without the game.  venture.sh <folder for the log>   First: build.ps1 -Venture. No other Venture may be open.
here=$(cygpath -w "$(cd "$(dirname "$0")" && pwd)"); out=$(cygpath -w "$1")
rm -f "$1/guest.log"
timeout 200 /d/H3VR2/test-backup/venture/venture-runtime.exe --run-guest-test "$here\\build\\venture\\libquestcheck.so" --test-dir "$out\\guest" --log "$out\\guest.log" > "$1/guest.out" 2>&1
echo "exit $?"
grep -a -E "\[(QuestCheck|H3Lib)\]|Fatal|SIG|guest test" "$1/guest.log" | cut -c1-280
