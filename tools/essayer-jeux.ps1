# Rejoue les scénarios de tools\PokeCoop.Lab\essais sur tes ROM et dit « OK » ou ce qui a raté. Rien n'est envoyé ni modifié : ROM lues, sauvegardes copiées.
#   powershell -ExecutionPolicy Bypass -File tools\essayer-jeux.ps1                      tous les jeux
#   powershell -ExecutionPolicy Bypass -File tools\essayer-jeux.ps1 -Jeu "Radical"       un seul jeu ; -Essai "Repousse" pour un seul essai
param([string]$Jeu = '', [string]$Essai = '', [string]$Roms = '', [int]$EnMemeTemps = 3, [string]$Garder = '', [switch]$Temps)
$ErrorActionPreference = 'Stop'
$racine = Split-Path $PSScriptRoot -Parent
if (-not $Roms) { $Roms = if ($env:POKECOOP_TEST_ROMS) { $env:POKECOOP_TEST_ROMS } else { Join-Path ([Environment]::GetFolderPath('Desktop')) 'ROMs' } }
if (-not (Test-Path $Roms)) { throw "Dossier de ROM introuvable : $Roms. Donne le tien avec -Roms ou la variable POKECOOP_TEST_ROMS." }
# Les moteurs et les sauvegardes ne sont pas dans git : depuis un autre worktree, ce sont ceux du dossier principal.
$principal = Split-Path (git -C $racine rev-parse --path-format=absolute --git-common-dir) -Parent
$moteurs, $sauvegardes = foreach ($nom in 'moteurs', 'sauvegardes-essais') { if (Test-Path "$racine\$nom") { "$racine\$nom" } else { Join-Path $principal $nom } }
[Console]::OutputEncoding = [Text.Encoding]::UTF8
foreach ($banc in 'PokeCoop.Lab', 'PokeCoop.UiLab') { $texte = dotnet build "$racine\tools\$banc" -c Release -v q --nologo | Out-String; if ($LASTEXITCODE) { Write-Host $texte; throw "La compilation de $banc a échoué." } }
$options = @('--roms', $Roms, '--saves', $sauvegardes, '--cores', $moteurs, '--deux', "$EnMemeTemps")
if ($Jeu) { $options += '--jeu', $Jeu }; if ($Essai) { $options += '--essai', $Essai }; if ($Garder) { $options += '--garder', $Garder }; if ($Temps) { $options += '--temps', '1' }
& "$racine\tools\PokeCoop.Lab\bin\Release\net8.0\PokeCoop.Lab.exe" essais @options
exit $LASTEXITCODE
