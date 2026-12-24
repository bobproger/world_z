#!/bin/bash
# usage: run.sh out start end fps
cd "$(dirname "$0")"; mkdir -p parts; for i in 0 1 2 3; do node render.js parts/$1 $2 $3 $4 $i 4 & done; wait
for i in 0 1 2 3; do echo "file '$PWD/parts/$1_$i.mp4'"; done > parts/$1.txt; ffmpeg -v error -y -f concat -safe 0 -i parts/$1.txt -c copy parts/$1.mp4; ffprobe -v error -show_entries format=duration -of csv=p=0 parts/$1.mp4
