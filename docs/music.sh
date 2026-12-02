#!/bin/sh
# Original ambient background track for the PulseDash video, synthesized with SoX (no third-party music).
# Progression Am - F - C - G as soft pads plus a gentle plucked arpeggio, looped to the requested length.
set -e
LEN=${1:-150}
cd /work && mkdir -p music && cd music
rate="-r 44100 -c 2"
pad() { sox -n $rate "$1.wav" synth 4 sine "$2" sine "$3" sine "$4" sine "$5" tremolo 0.4 25 gain -21 fade q 1 4 1; }
pad p1 A2 C4 E4 A4
pad p2 F2 A3 C4 F4
pad p3 C3 G3 C4 E4
pad p4 G2 B3 D4 G4
sox p1.wav p2.wav p3.wav p4.wav pads.wav
note() { sox -n $rate "n$1.wav" synth 0.5 pluck "$2" gain -26 fade q 0.01 0.5 0.35; }
i=0
for n in A4 C5 E5 C5 A4 C5 E5 C5  F4 A4 C5 A4 F4 A4 C5 A4  C4 E4 G4 E4 C4 E4 G4 E4  G4 B4 D5 B4 G4 B4 D5 B4; do
  i=$((i + 1)); note "$(printf %02d $i)" "$n"
done
sox n*.wav arp.wav
sox -m pads.wav arp.wav bar.wav reverb 70 50 100
repeats=$(( LEN / 16 + 1 ))
sox bar.wav loop.wav repeat "$repeats"
sox loop.wav ../music.wav trim 0 "$LEN" fade t 3 "$LEN" 5 norm -16
echo "music.wav: $LEN s"
