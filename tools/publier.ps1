# Fabrique le programme prêt à l'emploi dans dist\PokeCoop.
#   powershell -ExecutionPolicy Bypass -File tools\publier.ps1            application Windows
#   powershell -ExecutionPolicy Bypass -File tools\publier.ps1 -Relais    relais dédié (Windows et Linux)
param([switch]$Relais, [string]$Travail = (Join-Path $env:TEMP 'pokecoop-publication'))
$ErrorActionPreference = 'Stop'
$racine = Split-Path $PSScriptRoot -Parent; $moteurs = Join-Path $racine 'moteurs'

if ($Relais) {
    foreach ($rid in 'win-x64', 'linux-x64') {
        dotnet publish "$racine\src\PokeCoop.Relay" -c Release -r $rid --self-contained -p:PublishSingleFile=true -p:PublishTrimmed=false -p:EnableCompressionInSingleFile=true -p:DebugType=none --artifacts-path $Travail -o "$racine\dist\Relais-$rid" -v q --nologo
        if ($LASTEXITCODE) { throw "La publication du relais a échoué ($rid)." }
    }
    Write-Host "Relais prêt dans $racine\dist"; return
}

# Les moteurs libretro ne sont pas dans le dépôt : on les prend chez leur éditeur s'ils manquent.
New-Item -ItemType Directory -Force $moteurs | Out-Null
foreach ($nom in 'mgba', 'gpsp', 'DoubleCherryGB', 'desmume', 'melondsds') {
    $dll = "${nom}_libretro.dll"; if (Test-Path "$moteurs\$dll") { continue }
    Write-Host "Téléchargement de $dll"; $zip = Join-Path $env:TEMP "$dll.zip"
    Invoke-WebRequest -UseBasicParsing "https://buildbot.libretro.com/nightly/windows/x86_64/latest/$dll.zip" -OutFile $zip
    Expand-Archive $zip $moteurs -Force; Remove-Item $zip
}

$sortie = "$racine\dist\PokeCoop"
if (Test-Path "$sortie\Données") { throw "Un dossier « Données » se trouve dans $sortie : déplace-le avant de publier, il contient des parties." }
if (Test-Path $sortie) { Remove-Item -Recurse -Force $sortie }
dotnet publish "$racine\src\PokeCoop.App" -c Release -r win-x64 --self-contained -p:PublishReadyToRun=true -p:DebugType=none --artifacts-path $Travail -o $sortie -v q --nologo
if ($LASTEXITCODE) { throw 'La publication a échoué.' }
New-Item -ItemType Directory -Force "$sortie\moteurs" | Out-Null
Copy-Item "$moteurs\*_libretro.dll" "$sortie\moteurs"
Get-ChildItem "$sortie\moteurs\*.dll" | Get-FileHash -Algorithm SHA256 | ForEach-Object { "$($_.Hash.ToLower())  $(Split-Path $_.Path -Leaf)" } | Set-Content -Encoding ascii "$sortie\moteurs\SHA256.txt"
Copy-Item "$racine\LICENSE" "$sortie\LICENCE.txt"; Copy-Item "$racine\docs\LICENCES-TIERCES.txt" $sortie; Copy-Item "$racine\src\PokeCoop.App\Assets\Jersey15-OFL.txt" $sortie
$taille = (Get-ChildItem $sortie -Recurse -File | Measure-Object Length -Sum).Sum / 1MB
Write-Host ("Prêt : {0}\PokeCoop.exe ({1:0} Mo)" -f $sortie, $taille)
