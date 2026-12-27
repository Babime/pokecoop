# Prépare une version que PokeCoop sait installer tout seul, puis la publie sur GitHub si on le demande.
#   powershell -ExecutionPolicy Bypass -File tools\livrer.ps1             teste et fabrique dans dist\Livraison
#   powershell -ExecutionPolicy Bypass -File tools\livrer.ps1 -Publier    fait la même chose, puis met en ligne pour tout le monde
# Avant : changer <Version> dans Directory.Build.props et écrire les nouveautés dans docs\versions\<version>.md.
param([switch]$Publier)
$ErrorActionPreference = 'Stop'
$racine = Split-Path $PSScriptRoot -Parent; Set-Location $racine
$depot = 'https://github.com/Babime/pokecoop'; $sortie = "$racine\dist\Livraison"
$version = ([xml](Get-Content "$racine\Directory.Build.props")).Project.PropertyGroup.Version; $notes = "$racine\docs\versions\$version.md"
if (-not (Test-Path $notes)) { throw "Écris d'abord les nouveautés dans $notes." }

if ($Publier) {
    # Ce qui part en ligne doit être exactement le code de master : la licence GPL demande que chacun puisse l'obtenir.
    if (git status --porcelain) { throw 'Des fichiers ne sont pas enregistrés dans git.' }
    git fetch -q origin; $commit = git rev-parse HEAD
    if ($commit -ne (git rev-parse origin/master)) { throw 'Publie depuis la dernière version de master.' }
    if (git ls-remote --tags origin "v$version") { throw "La version $version est déjà publiée. Change <Version> dans Directory.Build.props." }
}

Write-Host "PokeCoop $version : tests"
dotnet build "$racine\PokeCoop.sln" -v q --nologo; if ($LASTEXITCODE) { throw 'La compilation a échoué.' }
$essais = Get-ChildItem "$racine\tests\*\*.csproj" | ForEach-Object { Start-Job -ArgumentList $_.FullName { param($p) $texte = dotnet test $p --no-build --nologo -v q | Out-String; [pscustomobject]@{ Projet = Split-Path $p -Leaf; Code = $LASTEXITCODE; Texte = $texte } } }
$resultats = $essais | Receive-Job -Wait -AutoRemoveJob
$resultats | ForEach-Object { Write-Host $_.Texte.Trim() }
if (@($resultats).Count -ne @($essais).Count -or ($resultats | Where-Object Code)) { throw 'Des tests ont échoué : rien n''est publié.' }

& "$PSScriptRoot\publier.ps1"
$prive = Get-ChildItem "$racine\dist\PokeCoop" -Recurse -File | Where-Object { $_.Extension -in '.gba', '.gb', '.gbc', '.nds', '.sav', '.dsv', '.state', '.pdb' }
if ($prive) { throw "Des fichiers personnels sont dans le programme : $($prive.Name -join ', ')" }

dotnet tool restore --verbosity quiet; if ($LASTEXITCODE) { throw 'L''outil de publication (vpk) n''a pas pu être installé.' }
if (Test-Path $sortie) { Remove-Item -Recurse -Force $sortie }
# La version précédente permet de ne faire télécharger que les différences. La toute première n'en a pas.
if (git ls-remote --tags origin 'v*') { dotnet vpk download github --repoUrl $depot -o $sortie; if ($LASTEXITCODE) { throw 'La version précédente n''a pas pu être téléchargée.' } }
# « PokeCoopApp » et non « PokeCoop » : le programme s'installe dans %LOCALAPPDATA%\<nom>, et %LOCALAPPDATA%\PokeCoop contient les parties.
dotnet vpk pack --packId PokeCoopApp --packTitle PokeCoop --packAuthors PokeCoop --packVersion $version --runtime win-x64 --packDir "$racine\dist\PokeCoop" --mainExe PokeCoop.exe --icon "$racine\src\PokeCoop.App\Assets\pokecoop.ico" --releaseNotes $notes -o $sortie
if ($LASTEXITCODE) { throw 'La fabrication de l''installeur a échoué.' }
if (-not $Publier) { Write-Host "Prêt dans $sortie. Rien n'est en ligne : ajoute -Publier pour mettre à jour tout le monde."; return }

$env:VPK_TOKEN = gh auth token
try { dotnet vpk upload github --repoUrl $depot -o $sortie --publish --releaseName "PokeCoop $version" --tag "v$version" --targetCommitish $commit; if ($LASTEXITCODE) { throw 'La mise en ligne a échoué.' } }
finally { Remove-Item Env:VPK_TOKEN -ErrorAction SilentlyContinue }
Write-Host "En ligne : $depot/releases/tag/v$version"
