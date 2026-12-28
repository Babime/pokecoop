# Compile le programme DS du Rassemblement et d'Unstuck vers src/PokeCoop.Pokemon/Voyage/ireo.bin.
# Demande arm-none-eabi-gcc (GNU Arm Embedded ou xPack). -Gcc : dossier « bin » s'il n'est pas dans le PATH.
param([string]$Gcc = "")
$ErrorActionPreference = "Stop"
$out = Join-Path $PSScriptRoot "..\..\src\PokeCoop.Pokemon\Voyage\ireo.bin"; $tmp = Join-Path ([IO.Path]::GetTempPath()) ("voyage-nds-" + [guid]::NewGuid()); New-Item -ItemType Directory $tmp | Out-Null
$pre = if ($Gcc) { Join-Path $Gcc "arm-none-eabi-" } else { "arm-none-eabi-" }
$flags = "-mthumb -mcpu=arm946e-s -mthumb-interwork -mlong-calls -Os -ffreestanding -fno-builtin -fno-tree-loop-distribute-patterns -fno-common -fno-jump-tables -Wall -Wextra -Werror".Split(" ")
try {
    & "${pre}gcc" @flags -c "$PSScriptRoot\voyage.c" -o "$tmp\voyage.o"; if ($LASTEXITCODE) { throw "compilation" }
    & "${pre}gcc" @flags -nostdlib "-Wl,--no-warn-rwx-segments" "-Wl,-e,0" -T "$PSScriptRoot\ireo.ld" "$tmp\voyage.o" -lgcc -o "$tmp\voyage.elf"; if ($LASTEXITCODE) { throw "édition des liens" }
    & "${pre}objcopy" -O binary "$tmp\voyage.elf" $out; if ($LASTEXITCODE) { throw "extraction" }
    Write-Output "ireo.bin : $((Get-Item $out).Length) octets"
} finally { Remove-Item -Recurse -Force $tmp }
