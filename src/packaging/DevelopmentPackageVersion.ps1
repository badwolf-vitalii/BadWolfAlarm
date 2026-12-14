# Development-only revision; signed/release packages keep the project version.
function Get-DevelopmentPackageVersion {
    param([Parameter(Mandatory)][version]$BaseVersion, [version]$InstalledVersion)
    if ($null -eq $InstalledVersion -or $BaseVersion -gt $InstalledVersion) {
        return $BaseVersion
    }
    if ($BaseVersion.Major -ne $InstalledVersion.Major -or
        $BaseVersion.Minor -ne $InstalledVersion.Minor -or
        $BaseVersion.Build -ne $InstalledVersion.Build) {
        throw "Installed package $InstalledVersion is newer than project version $BaseVersion. Check out the correct source version."
    }
    if ($InstalledVersion.Revision -ge 65535) {
        throw 'Development package revision exhausted. Increase the project version.'
    }
    return [version]::new($BaseVersion.Major, $BaseVersion.Minor, $BaseVersion.Build, ($InstalledVersion.Revision + 1))
}
