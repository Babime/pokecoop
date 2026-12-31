# Compile les programmes GBA de Rouge Feu et Vert Feuille vers src/PokeCoop.Pokemon/Jeux/kanto-*.bin.
# Demande GNU Arm Embedded. -Gcc désigne le dossier bin si les outils ne sont pas dans le PATH.
# Après un changement, reporte les sommes affichées par « lab kanto-sommes » dans KantoRom.cs.
param([string]$Gcc = "", [string[]]$Programs = @("repel", "travel", "experience"))
$ErrorActionPreference = "Stop"
$Prefix = if ($Gcc) { Join-Path $Gcc "arm-none-eabi-" } else { "arm-none-eabi-" }
$Output = Join-Path $PSScriptRoot "../../src/PokeCoop.Pokemon/Jeux"
$Work = Join-Path ([IO.Path]::GetTempPath()) ("pokecoop-kanto-" + [guid]::NewGuid())
New-Item -ItemType Directory $Work | Out-Null
$Flags = "-mthumb -mcpu=arm7tdmi -mthumb-interwork -mlong-calls -Os -ffreestanding -fno-builtin -fno-tree-loop-distribute-patterns -fno-common -Wall -Wextra".Split(" ")
try {
    foreach ($Name in $Programs) {
        & "${Prefix}gcc" @Flags -c "$PSScriptRoot/$Name.c" -o "$Work/$Name.o"
        if ($LASTEXITCODE) { throw "Compilation de $Name." }
        foreach ($Game in "bprf", "bpgf") {
            & "${Prefix}gcc" @Flags -nostdlib "-Wl,--no-warn-rwx-segments" "-Wl,-e,0" -T "$PSScriptRoot/$Name.ld" "$PSScriptRoot/jeux/$Name-$Game.ld" "$Work/$Name.o" -lgcc -o "$Work/$Name.elf"
            if ($LASTEXITCODE) { throw "Edition de liens de $Name pour $Game." }
            & "${Prefix}objcopy" -O binary "$Work/$Name.elf" "$Output/kanto-$Name-$Game.bin"
            if ($LASTEXITCODE) { throw "Extraction de $Name pour $Game." }
            Write-Output "kanto-$Name-$Game.bin : $((Get-Item "$Output/kanto-$Name-$Game.bin").Length) octets"
        }
    }
}
finally { Remove-Item -Recurse -Force -LiteralPath $Work }
