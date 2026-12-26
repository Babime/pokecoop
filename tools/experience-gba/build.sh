#!/bin/sh
set -eu
cd "$(dirname "$0")"
prefix=${CROSS_COMPILE:-arm-none-eabi-}
out=../../src/PokeCoop.Pokemon/Experience/bpee.bin
build=../../obj/experience-gba
mkdir -p "$build"
"${prefix}gcc" -march=armv4t -mthumb -mthumb-interwork -mlong-calls -Os \
    -ffreestanding -fno-builtin -fno-common -Wall -Wextra -Werror -c experience.c -o "$build/experience.o"
"${prefix}gcc" -march=armv4t -mthumb -mthumb-interwork -nostdlib -Wl,-T,bpee.ld,-e,AwardExperience \
    "$build/experience.o" -lgcc -o "$build/experience.elf"
"${prefix}objcopy" -O binary "$build/experience.elf" "$out"
