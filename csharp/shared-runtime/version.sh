# version.sh <run> <game folder> [qmod...]: waits for the game to be free, runs the test there with these mods as well, prints the main lines.
# H3MP2 stays offline: its settings are replaced for the run.
run=$1; game=$2; shift 2
B='D:\H3VR2\test-backup'; L=/d/H3VR2/test-backup/run$run
[ -f $L.log ] && { echo "run $run exists already"; exit; }
mods="'$(cygpath -w $PWD/build/sharedrt.qmod)','D:\\H3VR2\\tools\\test-autohub\\build\\testautohub.qmod'"
for m in "$@"; do mods="$mods,'$(cygpath -w $m)'"; done
for i in $(seq 1 80); do
  tasklist | grep -qi -E "venture|Holster" && { sleep 5; continue; }
  sleep 10; tasklist | grep -qi -E "venture|Holster" && continue
  powershell -NoProfile -ExecutionPolicy Bypass -Command "& '..\\..\\tools\\test-version.ps1' -Game $game -Run $run -Backup '$B' -Folders '$(cygpath -w $PWD/build/h3rt)' -StopOn '[SharedRt] all done' -Limit 220 -Files @{'h3mp2.cfg'='mode=off'} -Install $mods" > $L.out.txt 2>&1
  break
done
cat $L.out.txt
echo "== loader"; grep -E "\[Holster\]|\[H3MP2\] +early" $L.log | grep -v -E "opening|setup\(\)" | cut -c14-170 | head -40
echo "== shared"; grep -E "SharedRt|Fatal|SIGS|Terminal guest" $L.log | grep -v -E "watching|starts a thread|Mod[AB]|virtual hook| from " | cut -c1-250 | head -70
echo "== frames"; grep "Frames submitted" $L.log | sed 's/.*Frames submitted=\([0-9]*\).*submission_fps=\([0-9.]*\).*worst_frame_ms=\([0-9.]*\).*/\1 frames, \2 fps, worst \3 ms/'
echo "== errors"; grep -E " E \[" $L.log | sed 's/^ *[0-9.]* *[0-9]* //' | sort | uniq -c | sort -rn | head -6 | cut -c1-220
