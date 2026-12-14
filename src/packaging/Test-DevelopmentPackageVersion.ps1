$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'DevelopmentPackageVersion.ps1')
function Assert-Version([string]$Base, [string]$Installed, [string]$Expected) {
    $previous = if ($Installed) { [version]$Installed } else { $null }
    $actual = Get-DevelopmentPackageVersion -BaseVersion ([version]$Base) -InstalledVersion $previous
    if ($actual -ne [version]$Expected) {
        throw "Expected $Expected, got $actual for base $Base and installed $Installed."
    }
}
Assert-Version '0.2.1.0' '' '0.2.1.0'
Assert-Version '0.2.1.0' '0.2.0.5' '0.2.1.0'
Assert-Version '0.2.1.0' '0.2.1.0' '0.2.1.1'
Assert-Version '0.2.1.0' '0.2.1.12' '0.2.1.13'
Assert-Version '0.2.2.0' '0.2.1.65535' '0.2.2.0'
foreach ($installed in @('0.2.1.65535', '0.2.2.0')) {
    $rejected = $false
    try { Get-DevelopmentPackageVersion -BaseVersion ([version]'0.2.1.0') -InstalledVersion ([version]$installed) | Out-Null }
    catch { $rejected = $true }
    if (-not $rejected) { throw "Expected rejection for $installed." }
}
Write-Host 'Development MSIX version checks passed.'
