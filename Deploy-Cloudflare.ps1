param(
    [Parameter(Mandatory = $true)][string]$DatabaseId,
    [Parameter(Mandatory = $true)][string]$ServerData,
    [Parameter(Mandatory = $true)][string]$Compiler,
    [Parameter(Mandatory = $true)][string]$Destination,
    [string]$Application
)
$ErrorActionPreference = 'Stop'
$guid = [guid]::Parse($DatabaseId).ToString('D')
$database = (Resolve-Path -LiteralPath (Join-Path $ServerData 'licenses.sqlite')).Path
$privateKey = (Resolve-Path -LiteralPath (Join-Path $ServerData 'signing-key.pem')).Path
$publicKey = Join-Path $PSScriptRoot 'LicensePublicKey.xml'
$suffix = (Get-FileHash -LiteralPath $publicKey -Algorithm SHA256).Hash.Substring(0, 10).ToLowerInvariant()
$workerName = "itsnico-licenses-$suffix"
$workspace = Join-Path (Split-Path -Parent $database) 'cloudflare-deploy'
New-Item -ItemType Directory -Force -Path $workspace | Out-Null
$sql = Join-Path $workspace ('d1-import-' + [guid]::NewGuid().ToString('N') + '.sql')
$config = Join-Path $workspace 'wrangler.json'
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'cloud-license-worker.mjs') -Destination $workspace -Force
@{
    name = $workerName
    main = 'cloud-license-worker.mjs'
    compatibility_date = '2026-04-01'
    workers_dev = $true
    preview_urls = $false
    d1_databases = @(@{ binding = 'LICENSES'; database_name = 'itsnico-licenses'; database_id = $guid })
    ratelimits = @(@{ name = 'ACTIVATION_LIMIT'; namespace_id = '176105'; simple = @{ limit = 60; period = 60 } })
} | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $config -Encoding utf8

try {
    & node (Join-Path $PSScriptRoot 'export-license-d1.mjs') $database $sql
    if ($LASTEXITCODE -ne 0) { throw 'Lizenzdatenbank konnte nicht exportiert werden.' }
    & npx.cmd --yes wrangler@4 d1 execute LICENSES --config $config --remote --file $sql --yes
    if ($LASTEXITCODE -ne 0) { throw 'Import in D1 fehlgeschlagen.' }
    $deployment = & npx.cmd --yes wrangler@4 deploy --config $config
    if ($LASTEXITCODE -ne 0) { throw 'Der Worker konnte nicht veröffentlicht werden.' }
    $deployment | Write-Host
    Get-Content -LiteralPath $privateKey -Raw | & npx.cmd --yes wrangler@4 secret put LICENSE_SIGNING_KEY --config $config
    if ($LASTEXITCODE -ne 0) { throw 'Der private Schlüssel konnte nicht als Worker-Secret gespeichert werden.' }
    $url = [regex]::Match(($deployment -join [Environment]::NewLine),
        ('https://' + [regex]::Escape($workerName) + '\.[a-z0-9-]+\.workers\.dev\b')).Value
    if (!$url) { throw 'Wrangler hat keine workers.dev-Adresse ausgegeben.' }
    & (Join-Path $PSScriptRoot 'Build-Setup.ps1') -Compiler $Compiler -Destination $Destination -Application $Application -LicenseEndpoint ($url + '/activate')
    Set-Content -LiteralPath (Join-Path $workspace 'Kunden-Adresse.txt') -Value ($url + '/activate') -Encoding utf8
}
finally {
    if (Test-Path -LiteralPath $sql -PathType Leaf) { Remove-Item -LiteralPath $sql }
}
