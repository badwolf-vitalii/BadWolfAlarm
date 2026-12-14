[CmdletBinding()]
param(
    [ValidatePattern('^[0-9A-Fa-f]{40}$')]
    [string]$CertificateThumbprint,
    [switch]$RegisterForDevelopment
)
$ErrorActionPreference = 'Stop'
if ($RegisterForDevelopment -and $CertificateThumbprint) {
    throw 'Choose signed MSIX packaging or loose development registration, not both.'
}
$project = Join-Path $PSScriptRoot '..\BadWolfAlarm\BadWolfAlarm.csproj'
$root = Join-Path $PSScriptRoot '..\BadWolfAlarm\bin\notification-package'
$build = Join-Path $root ([Guid]::NewGuid().ToString('N'))
$layout = Join-Path $build 'layout'
$assets = Join-Path $layout 'PackageAssets'
$sdkRoot = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
$sdk = Get-ChildItem $sdkRoot -Directory | Where-Object {
    $_.Name -match '^10\.\d+\.\d+\.\d+$' -and (Test-Path (Join-Path $_.FullName 'x64\makeappx.exe'))
} | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
if (-not $sdk) { throw 'Install a Windows SDK containing MakeAppx.exe.' }
$makeAppx = Join-Path $sdk.FullName 'x64\makeappx.exe'
$signTool = Join-Path $sdk.FullName 'x64\signtool.exe'
[xml]$projectXml = Get-Content $project -Raw
$version = [version]($projectXml.Project.PropertyGroup.Version)
$packageVersion = '{0}.{1}.{2}.{3}' -f $version.Major, $version.Minor, [Math]::Max(0,$version.Build), [Math]::Max(0,$version.Revision)
[xml]$manifest = Get-Content (Join-Path $PSScriptRoot 'AppxManifest.xml') -Raw
$manifest.Package.Identity.Version = $packageVersion
if ($CertificateThumbprint) {
    $cert = Get-Item "Cert:\CurrentUser\My\$CertificateThumbprint"
    if (-not $cert.HasPrivateKey) { throw 'The signing certificate must have a private key.' }
    if (-not (Test-Path $signTool)) { throw 'Install SignTool.exe from the Windows SDK.' }
    $manifest.Package.Identity.Publisher = $cert.Subject
}
New-Item $layout -ItemType Directory -Force | Out-Null
& dotnet publish $project -c Release -r win-x64 --self-contained true -o $layout
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)." }
New-Item $assets -ItemType Directory -Force | Out-Null
Add-Type -AssemblyName System.Drawing
$iconPath = Join-Path $PSScriptRoot '..\BadWolfAlarm\Assets\Alarm.ico'
$icon = New-Object System.Drawing.Icon -ArgumentList $iconPath,256,256
try {
    $source = $icon.ToBitmap()
    try {
        foreach ($logo in @(@('StoreLogo.png',50), @('Square150x150Logo.png',150), @('Square44x44Logo.png',44))) {
            $size = [int]$logo[1]
            $bitmap = New-Object System.Drawing.Bitmap -ArgumentList $size,$size
            try {
                $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
                try {
                    $graphics.Clear([System.Drawing.Color]::Transparent)
                    $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                    $graphics.DrawImage($source, 0, 0, $size, $size)
                    $bitmap.Save((Join-Path $assets $logo[0]), [System.Drawing.Imaging.ImageFormat]::Png)
                } finally { $graphics.Dispose() }
            } finally { $bitmap.Dispose() }
        }
    } finally { $source.Dispose() }
} finally { $icon.Dispose() }
$manifestPath = Join-Path $layout 'AppxManifest.xml'
$manifest.Save($manifestPath)
$package = Join-Path $build "BadWolfAlarm-$packageVersion-x64.msix"
& $makeAppx pack /d $layout /p $package /o
if ($LASTEXITCODE -ne 0) { throw "MakeAppx failed ($LASTEXITCODE)." }
if ($CertificateThumbprint) {
    & $signTool sign /fd SHA256 /sha1 $CertificateThumbprint $package
    if ($LASTEXITCODE -ne 0) { throw "SignTool failed ($LASTEXITCODE)." }
    Write-Host "Signed package: $package"
} else {
    Write-Host "Unsigned package: $package"
}
if ($RegisterForDevelopment) {
    # Explicit opt-in; this does not change device policy or enable Developer Mode.
    Add-AppxPackage -Register $manifestPath
    Write-Host 'Launch BadWolfAlarm from the Start menu. Keep the registered layout directory.'
}
