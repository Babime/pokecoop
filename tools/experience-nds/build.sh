#!/bin/sh
# One program per game of the « jeux » folder: sh build.sh [game…]. Another compiler changes the bytes, not the meaning:
# do not replace the program of a game that has already been tried for nothing.
set -eu
cd "$(dirname "$0")"
prefix=${CROSS_COMPILE:-arm-none-eabi-}
out=${OUT:-../../src/PokeCoop.Pokemon/Experience}
build=../../obj/experience-nds
mkdir -p "$build"
[ $# -gt 0 ] || set -- ireo irbf
"${prefix}gcc" -mcpu=arm946e-s -mthumb -mthumb-interwork -mlong-calls -Os \
    -ffreestanding -fno-builtin -fno-common -Wall -Wextra -Werror -c experience.c -o "$build/experience.o"
for game; do
    "${prefix}gcc" -mcpu=arm946e-s -mthumb -mthumb-interwork -nostdlib -Wl,-T,experience.ld,"jeux/$game.ld",-e,0 \
        "$build/experience.o" -o "$build/$game.elf"
    "${prefix}objcopy" -O binary "$build/$game.elf" "$out/$game.bin"
done
