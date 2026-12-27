# version.sh <run> <game folder> <text that ends it> [qmod...]: waits for a free game, runs it with these mods and the one that goes to the
# hub by itself, puts the data folder back, prints the main lines. CFG='only=hands' is apptest.cfg. H3MP2 stays offline.
run=$1; game=$2; stop=$3; shift 3
B='D:\H3VR2\test-backup'; L=/d/H3VR2/test-backup/run$run
[ -f $L.log ] && { echo "run $run exists already"; exit; }
mods="'D:\\H3VR2\\tools\\test-autohub\\build\\testautohub.qmod'"
for m in "$@"; do mods="$mods,'$(cygpath -w $(realpath $m))'"; done
for i in $(seq 1 80); do
  tasklist | grep -qi -E "venture|Holster" && { sleep 5; continue; }
  sleep 10; tasklist | grep -qi -E "venture|Holster" && continue
  powershell -NoProfile -ExecutionPolicy Bypass -Command "& '..\\..\\tools\\test-version.ps1' -Game $game -Run $run -Backup '$B' -StopOn '$stop' -Limit ${LIMIT:-240} -Cfg '$CFG' -Files @{'h3mp2.cfg'='mode=off'} -Install $mods" > $L.out.txt 2>&1
  break
done
cat $L.out.txt
echo "== H3Lib"; grep -E "\[H3Lib\]|Fatal|SIGS|Terminal guest" $L.log | cut -c15-260 | head -${LINES_MAX:-30}
echo "== frames"; grep "Frames submitted" $L.log | tail -5 | sed 's/.*submission_fps=\([0-9.]*\).*worst_frame_ms=\([0-9.]*\).*/\1 fps, worst \2 ms/'
