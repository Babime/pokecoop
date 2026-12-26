#!/bin/sh
set -eu
cd "$(dirname "$0")"
prefix=${CROSS_COMPILE:-arm-none-eabi-}
out=../../src/PokeCoop.Pokemon/Experience/ireo.bin
build=../../obj/experience-nds
mkdir -p "$build"
"${prefix}gcc" -mcpu=arm946e-s -mthumb -mthumb-interwork -mlong-calls -Os \
    -ffreestanding -fno-builtin -fno-common -Wall -Wextra -Werror -c experience.c -o "$build/experience.o"
"${prefix}gcc" -mcpu=arm946e-s -mthumb -mthumb-interwork -nostdlib -Wl,-T,ireo.ld,-e,0 \
    "$build/experience.o" -o "$build/experience.elf"
"${prefix}objcopy" -O binary "$build/experience.elf" "$out"
