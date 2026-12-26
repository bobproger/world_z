cd "$(dirname "$0")"; A=audio; [ "${VLANG:-ru}" = ru ] || A=audio/$VLANG
M=$(ffmpeg -v info -i $A/mix.wav -af loudnorm=I=-14:TP=-1.2:LRA=9:print_format=json -f null - 2>&1 | sed -n '/^{/,/^}/p'); g(){ echo "$M" | python3 -c "import json,sys;print(json.load(sys.stdin)['$1'])"; }
ffmpeg -v error -y -i $A/mix.wav -af "loudnorm=I=-14:TP=-1.5:LRA=9:measured_I=$(g input_i):measured_TP=$(g input_tp):measured_LRA=$(g input_lra):measured_thresh=$(g input_thresh):offset=$(g target_offset),aresample=48000" $A/master.wav
ffmpeg -v info -i $A/master.wav -af loudnorm=print_format=summary -f null - 2>&1 | egrep 'Input (Int|True|LRA)'
