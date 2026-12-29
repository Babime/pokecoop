# Lance le relais Cloudflare en local (deux fois : plafond normal, puis tout petit) et le fait essayer par le vrai client C#.
#   powershell -ExecutionPolicy Bypass -File relais-cloudflare\essais.ps1
param([string]$Filtre = 'FullyQualifiedName~WorkerTests')
$ErrorActionPreference = 'Stop'; $racine = Split-Path $PSScriptRoot -Parent; $etat = Join-Path $env:TEMP "pokecoop-relais-$PID"
$node = (Get-Command node).Source; $wrangler = "$PSScriptRoot\node_modules\wrangler\bin\wrangler.js"
if (-not (Test-Path $wrangler)) { throw 'Lance d''abord « npm install » dans relais-cloudflare.' }
$env:WRANGLER_SEND_METRICS = 'false'; $env:CI = '1'
$lances = @()
try {
    foreach ($r in @(@{ port = 8791; plus = '' }, @{ port = 8792; plus = ' --var PLAFOND:300' })) {
        $d = "$etat-$($r.port)"; New-Item -ItemType Directory -Force $d | Out-Null
        $lances += Start-Process $node -ArgumentList "`"$wrangler`" dev --port $($r.port) --ip 127.0.0.1 --inspector-port $($r.port + 100) --persist-to `"$d`" --var CLE:cle-d-essai$($r.plus)" -WorkingDirectory $PSScriptRoot -WindowStyle Hidden -PassThru -RedirectStandardOutput "$d\sortie.txt" -RedirectStandardError "$d\erreurs.txt"
    }
    foreach ($port in 8791, 8792) {
        $pret = $false
        for ($i = 0; $i -lt 60 -and -not $pret; $i++) { try { $pret = (Invoke-RestMethod "http://127.0.0.1:$port/health" -TimeoutSec 2).app -eq 'pokecoop' } catch { Start-Sleep -Milliseconds 500 } }
        if (-not $pret) { Get-Content "$etat-$port\*.txt"; throw "Le relais local ne répond pas sur le port $port." }
    }
    $env:POKECOOP_WORKER = 'ws://127.0.0.1:8791/ws'; $env:POKECOOP_WORKER_COURT = 'ws://127.0.0.1:8792/ws'
    dotnet test "$racine\tests\PokeCoop.Tests" --nologo --filter $Filtre; $code = $LASTEXITCODE
}
finally {
    $env:POKECOOP_WORKER = $env:POKECOOP_WORKER_COURT = $null
    foreach ($p in $lances) { taskkill /PID $p.Id /T /F | Out-Null }
    Remove-Item -Recurse -Force "$etat-*" -ErrorAction SilentlyContinue
}
exit $code
