param(
    [Parameter(Mandatory = $true)][string]$Compiler,
    [string]$Destination = (Join-Path $PSScriptRoot 'itsNico-Setup.exe'),
    [string]$Application,
    [string]$LicenseEndpoint
)
$ErrorActionPreference = 'Stop'
$compilerPath = (Resolve-Path -LiteralPath $Compiler).Path
$destinationPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
if ($LicenseEndpoint) {
    & node (Join-Path $PSScriptRoot 'verify-license-host.mjs') $LicenseEndpoint
    if ($LASTEXITCODE -ne 0) { throw 'Der öffentliche Lizenzdienst konnte nicht bestätigt werden.' }
}
$buildFolder = Join-Path (Split-Path -Parent $destinationPath) ('itsnico-setup-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $buildFolder | Out-Null
$app = Join-Path $buildFolder 'itsNico.exe'
$compiledApp = $app
$sidebar = Join-Path $buildFolder 'sidebar.bmp'
$header = Join-Path $buildFolder 'header.bmp'
$configuration = Join-Path $buildFolder 'Lizenzserver.txt'
$licenseFlags = @()
$imagePath = Join-Path $PSScriptRoot 'Setup-Motiv.png'
try {
    if ($LicenseEndpoint) {
        Set-Content -LiteralPath $configuration -Value $LicenseEndpoint -Encoding utf8
        $licenseFlags += '/DUPDATE_ACTIVATION_ENDPOINT'
    }
    else { Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Lizenzserver.txt') -Destination $configuration }
    if ($Application) { $compiledApp = (Resolve-Path -LiteralPath $Application).Path }
    else { & (Join-Path $PSScriptRoot 'Build.ps1') -Destination $app }
    Add-Type -AssemblyName System.Drawing
    $image = [Drawing.Image]::FromFile($imagePath)
    try {
        function Save-InstallerBitmap([int]$width, [int]$height, [string]$path, [bool]$isHeader) {
            $bitmap = [Drawing.Bitmap]::new($width, $height, [Drawing.Imaging.PixelFormat]::Format24bppRgb)
            $canvas = [Drawing.Graphics]::FromImage($bitmap)
            try {
                $canvas.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                $canvas.Clear([Drawing.Color]::FromArgb(236, 247, 255))
                if ($isHeader) {
                    $sourceSide = [int]($image.Width * 0.9)
                    $source = [Drawing.Rectangle]::new([int](($image.Width - $sourceSide)/2), [int](($image.Height - $sourceSide)/2), $sourceSide, $sourceSide)
                    $canvas.DrawImage($image, [Drawing.Rectangle]::new(89, 4, 49, 49), $source, [Drawing.GraphicsUnit]::Pixel)
                }
                else {
                    $sourceWidth = [int]($image.Height * $width / $height)
                    $source = [Drawing.Rectangle]::new([int](($image.Width - $sourceWidth)/2), 0, $sourceWidth, $image.Height)
                    $canvas.DrawImage($image, [Drawing.Rectangle]::new(0, 0, $width, $height), $source, [Drawing.GraphicsUnit]::Pixel)
                }
                $bitmap.Save($path, [Drawing.Imaging.ImageFormat]::Bmp)
            }
            finally { $canvas.Dispose(); $bitmap.Dispose() }
        }
        Save-InstallerBitmap 164 314 $sidebar $false
        Save-InstallerBitmap 150 57 $header $true
    }
    finally { $image.Dispose() }

    & $compilerPath /INPUTCHARSET UTF8 $licenseFlags "/DAPP_FILE=$compiledApp" "/DSETUP_FILE=$destinationPath" "/DSIDEBAR_ART=$sidebar" "/DHEADER_ART=$header" "/DSETUP_ICON=$PSScriptRoot\itsNico.ico" "/DACTIVATION_ENDPOINT_FILE=$configuration" (Join-Path $PSScriptRoot 'Installer.nsi')
    if ($LASTEXITCODE -ne 0) { throw 'Der Installer-Build ist fehlgeschlagen.' }
}
finally {
    foreach ($artifact in @($app, $sidebar, $header, $configuration)) {
        if (Test-Path -LiteralPath $artifact -PathType Leaf) { Remove-Item -LiteralPath $artifact }
    }
    if ((Test-Path -LiteralPath $buildFolder -PathType Container) -and !(Get-ChildItem -LiteralPath $buildFolder -Force)) {
        Remove-Item -LiteralPath $buildFolder
    }
}
