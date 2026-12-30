# Compile le programme GBA du MultiXP et du plafond vers src/PokeCoop.Pokemon/Experience/bpe*.bin.
# Demande arm-none-eabi-gcc (GNU Arm Embedded ou xPack). -Gcc : dossier « bin » s'il n'est pas dans le PATH.
param([string]$Gcc = "")
$ErrorActionPreference = "Stop"
$here = $PSScriptRoot; $out = Join-Path $here "..\..\src\PokeCoop.Pokemon\Experience"; $tmp = Join-Path ([IO.Path]::GetTempPath()) ("experience-gba-" + [guid]::NewGuid()); New-Item -ItemType Directory $tmp | Out-Null
$pre = if ($Gcc) { Join-Path $Gcc "arm-none-eabi-" } else { "arm-none-eabi-" }
$flags = "-mthumb -mcpu=arm7tdmi -mthumb-interwork -mlong-calls -Os -ffreestanding -fno-builtin -fno-tree-loop-distribute-patterns -fno-common -Wall -Wextra -Wno-unused-parameter -Wno-builtin-declaration-mismatch".Split(" ")
try {
    & "${pre}gcc" @flags -c "$here\experience.c" -o "$tmp\experience.o"; if ($LASTEXITCODE) { throw "compilation" }
    foreach ($v in "bpef", "bpee") {
        & "${pre}gcc" @flags -nostdlib "-Wl,--no-warn-rwx-segments" "-Wl,-e,0" -T "$here\experience.ld" "$here\jeux\$v.ld" "$tmp\experience.o" -lgcc -o "$tmp\$v.elf"; if ($LASTEXITCODE) { throw "édition des liens $v" }
        & "${pre}objcopy" -O binary "$tmp\$v.elf" "$out\$v.bin"; if ($LASTEXITCODE) { throw "extraction $v" }
        Write-Output "$v.bin : $((Get-Item "$out\$v.bin").Length) octets"
    }
} finally { Remove-Item -Recurse -Force $tmp }
