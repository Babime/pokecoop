# Compile le programme DS du Rassemblement et d'Unstuck vers src/PokeCoop.Pokemon/Voyage : un programme par jeu du dossier « jeux ».
# Demande arm-none-eabi-gcc (GNU Arm Embedded ou xPack). -Gcc : dossier « bin » s'il n'est pas dans le PATH.
# -Jeux : seulement ceux-là. Un autre compilateur change les octets sans changer le sens : ne remplace pas le programme d'un jeu déjà essayé pour rien.
param([string]$Gcc = "", [string[]]$Jeux = @("ireo", "irbf"))
$ErrorActionPreference = "Stop"
$dossier = Join-Path $PSScriptRoot "..\..\src\PokeCoop.Pokemon\Voyage"; $tmp = Join-Path ([IO.Path]::GetTempPath()) ("voyage-nds-" + [guid]::NewGuid()); New-Item -ItemType Directory $tmp | Out-Null
$pre = if ($Gcc) { Join-Path $Gcc "arm-none-eabi-" } else { "arm-none-eabi-" }
$flags = "-mthumb -mcpu=arm946e-s -mthumb-interwork -mlong-calls -Os -ffreestanding -fno-builtin -fno-tree-loop-distribute-patterns -fno-common -fno-jump-tables -Wall -Wextra -Werror".Split(" ")
try {
    & "${pre}gcc" @flags -c "$PSScriptRoot\voyage.c" -o "$tmp\voyage.o"; if ($LASTEXITCODE) { throw "compilation" }
    foreach ($jeu in $Jeux) {
        $out = Join-Path $dossier "$jeu.bin"
        & "${pre}gcc" @flags -nostdlib "-Wl,--no-warn-rwx-segments" "-Wl,-e,0" -T "$PSScriptRoot\voyage.ld" "$PSScriptRoot\jeux\$jeu.ld" "$tmp\voyage.o" -lgcc -o "$tmp\voyage.elf"; if ($LASTEXITCODE) { throw "édition des liens" }
        & "${pre}objcopy" -O binary "$tmp\voyage.elf" $out; if ($LASTEXITCODE) { throw "extraction" }
        Write-Output "$jeu.bin : $((Get-Item $out).Length) octets"
    }
} finally { Remove-Item -Recurse -Force $tmp }
