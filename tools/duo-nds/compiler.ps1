# Compile le programme DS (génération 5) du combat à deux vers src/PokeCoop.Pokemon/Duo/*.bin.
# Demande arm-none-eabi-gcc (GNU Arm Embedded ou xPack). -Gcc : dossier « bin » s'il n'est pas dans le PATH.
# ireo-tous : Noir 2 avec les Pokémon de tous les jeux, le même programme à une autre place.
# -Jeux : seulement ceux-là. Un autre compilateur change les octets sans changer le sens : ne remplace pas le programme d'un jeu déjà essayé pour rien.
# -Essai dossier : y met le programme d'essai (ordres « trainer », « goto » et « talk » du banc duo5) au lieu de celui de PokeCoop.
param([string]$Gcc = "", [string[]]$Jeux = @("ireo", "irbf", "ireo-tous"), [string]$Essai = "")
$ErrorActionPreference = "Stop"
$here = $PSScriptRoot; $out = if ($Essai) { $Essai } else { Join-Path $here "..\..\src\PokeCoop.Pokemon\Duo" }; $tmp = Join-Path ([IO.Path]::GetTempPath()) ("duo-nds-" + [guid]::NewGuid()); New-Item -ItemType Directory $tmp | Out-Null
$pre = if ($Gcc) { Join-Path $Gcc "arm-none-eabi-" } else { "arm-none-eabi-" }
$flags = "-mthumb -mcpu=arm946e-s -mthumb-interwork -mlong-calls -Os -ffreestanding -fno-builtin -fno-tree-loop-distribute-patterns -fno-common -Wall -Wextra -Wno-unused-parameter".Split(" ")
try {
    foreach ($v in $Jeux) {
        $defs = @(); $carte = $v; $place = @(); if ($v -eq "ireo-tous") { $defs += "-DTOUS"; $carte = "ireo"; $place += "-Wl,--defsym=PLACE=0x023D6F00" }; if ($v -like "irb*") { $defs += "-DNOIR" }; if ($Essai) { $defs += "-DTEST" }
        & "${pre}gcc" @flags @defs -c "$here\duo.c" -o "$tmp\duo.o"; if ($LASTEXITCODE) { throw "compilation $v" }
        & "${pre}gcc" @flags -nostdlib "-Wl,--no-warn-rwx-segments" "-Wl,-e,0" @place -T "$here\duo.ld" "$here\jeux\$carte.ld" "$tmp\duo.o" -lgcc -o "$tmp\$v.elf"; if ($LASTEXITCODE) { throw "édition des liens $v" }
        & "${pre}objcopy" -O binary "$tmp\$v.elf" "$out\$v.bin"; if ($LASTEXITCODE) { throw "extraction $v" }
        Write-Output "$v.bin : $((Get-Item "$out\$v.bin").Length) octets"
    }
} finally { Remove-Item -Recurse -Force $tmp }
