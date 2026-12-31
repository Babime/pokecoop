# Programme de Radical Red. Passer le dossier bin de GNU Arm Embedded dans -Gcc.
param([string]$Gcc = "")
$ErrorActionPreference = "Stop"
$here = $PSScriptRoot; $out = Join-Path $here "..\..\src\PokeCoop.Pokemon\Jeux"; $tmp = Join-Path ([IO.Path]::GetTempPath()) ("radical-red-" + [guid]::NewGuid()); New-Item -ItemType Directory $tmp | Out-Null
$pre = if ($Gcc) { Join-Path $Gcc "arm-none-eabi-" } else { "arm-none-eabi-" }
$flags = "-mthumb -mcpu=arm7tdmi -mthumb-interwork -mlong-calls -Os -ffreestanding -fno-builtin -fno-tree-loop-distribute-patterns -fno-common -Wall -Wextra -Wno-unused-parameter -Wno-builtin-declaration-mismatch".Split(" ")
try {
    & "${pre}gcc" @flags -c "$here\programme.c" -o "$tmp\programme.o"; if ($LASTEXITCODE) { throw "compilation" }
    & "${pre}gcc" @flags -nostdlib "-Wl,--no-warn-rwx-segments" "-Wl,-e,0" -T "$here\programme.ld" "$tmp\programme.o" -lgcc -o "$tmp\rr.elf"
    if ($LASTEXITCODE) { throw "édition des liens" }
    & "${pre}objcopy" -O binary "$tmp\rr.elf" "$out\radical-red-gba.bin"
    if ($LASTEXITCODE) { throw "extraction" }
} finally { Remove-Item -Recurse -Force -LiteralPath $tmp }
