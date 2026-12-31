# Demande GNU Arm Embedded. -Gcc désigne le dossier bin si les outils ne sont pas dans le PATH.
param([string]$Gcc = "")
$ErrorActionPreference = "Stop"
$Prefix = if ($Gcc) { Join-Path $Gcc "arm-none-eabi-" } else { "arm-none-eabi-" }
$Output = Join-Path $PSScriptRoot "../../src/PokeCoop.Pokemon/Jeux"
$Work = Join-Path ([IO.Path]::GetTempPath()) ("pokecoop-kanto-" + [guid]::NewGuid())
New-Item -ItemType Directory $Work | Out-Null
$Flags = @("-mthumb", "-mcpu=arm7tdmi", "-mthumb-interwork", "-mlong-calls", "-Os", "-ffreestanding", "-Wall", "-Wextra")
try {
    & "${Prefix}gcc" @Flags -c "$PSScriptRoot/repel.c" -o "$Work/repel.o"
    if ($LASTEXITCODE) { throw "Échec de compilation du Repousse." }
    foreach ($Game in @{bprf="0x08083131"; bpgf="0x08083105"}.GetEnumerator()) {
        & "${Prefix}gcc" @Flags -nostdlib "-Wl,-e,0" "-Wl,--defsym,IsWildLevelAllowedByRepel=$($Game.Value)" -T "$PSScriptRoot/repel.ld" "$Work/repel.o" -o "$Work/repel.elf"
        if ($LASTEXITCODE) { throw "Échec de l'édition de liens du Repousse." }
        & "${Prefix}objcopy" -O binary "$Work/repel.elf" "$Output/kanto-repel-$($Game.Key).bin"
        if ($LASTEXITCODE) { throw "Échec de l'extraction du programme." }
    }
}
finally {
    $ResolvedWork = (Resolve-Path -LiteralPath $Work).Path
    if ($ResolvedWork -eq $Work) { Remove-Item -LiteralPath $ResolvedWork -Recurse -Force }
}
