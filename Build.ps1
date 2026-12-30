param([string]$Destination = (Join-Path $PSScriptRoot 'itsNico.exe'), [switch]$TestBuild)
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
$destinationPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
$sources = Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' | Where-Object { $TestBuild -or $_.Name -ne 'Checks.cs' } | Select-Object -ExpandProperty FullName
$flags = @()
if ($TestBuild) { $flags += '/define:TEST_BUILD' }
& $compiler /nologo /target:winexe /optimize+ /platform:anycpu $flags "/out:$destinationPath" "/win32manifest:$PSScriptRoot\Taktwerk.manifest" "/win32icon:$PSScriptRoot\itsNico.ico" "/resource:$PSScriptRoot\Katalog.txt,Katalog" "/resource:$PSScriptRoot\Systemkatalog.txt,Systemkatalog" "/resource:$PSScriptRoot\LicensePublicKey.xml,LicensePublicKey" /r:Microsoft.VisualBasic.dll /r:System.Management.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Xml.dll $sources
if ($LASTEXITCODE -ne 0) { throw 'Der Build ist fehlgeschlagen.' }


