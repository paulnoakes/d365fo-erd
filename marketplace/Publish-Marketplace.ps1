<#
.SYNOPSIS
Builds the Release VSIX and publishes it to the Visual Studio Marketplace.

.DESCRIPTION
Before the first run:
1. Create a publisher at https://marketplace.visualstudio.com/manage.
   - Put its ID in publishManifest.json ("publisher").
   - Its display name must be the same as Publisher="..." in src\Waywo.Erd.Vsix\source.extension.vsixmanifest.
2. Create an Azure DevOps personal access token: Organization "All accessible organizations",
   scope Marketplace > Manage. Put it in the VSMARKETPLACE_PAT environment variable, or give -Token.

Use -Check to build and check everything without publishing.

.EXAMPLE
.\marketplace\Publish-Marketplace.ps1 -Check

.EXAMPLE
$env:VSMARKETPLACE_PAT = '<token>'; .\marketplace\Publish-Marketplace.ps1
#>
[CmdletBinding()]
param(
    [string]$Token = $env:VSMARKETPLACE_PAT,
    [switch]$Check,
    [switch]$SkipBuild,
    [switch]$OverviewOnly
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$manifestPath = Join-Path $PSScriptRoot 'publishManifest.json'
$vsixManifestPath = Join-Path $root 'src\Waywo.Erd.Vsix\source.extension.vsixmanifest'
$vsixPath = Join-Path $root 'src\Waywo.Erd.Vsix\bin\Release\net48\Waywo.Erd.Vsix.vsix'

function Find-VsTool([string]$relative) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    foreach ($vs in & $vswhere -products * -requires Microsoft.Component.MSBuild -property installationPath) {
        $p = Join-Path $vs $relative
        if (Test-Path $p) { return $p }
    }
    throw "Cannot find $relative in any Visual Studio installation."
}

# VsixPublisher 17.14 crashes at start: its config redirects System.Memory and System.Buffers
# to 4.0.5.0, but the DLLs it ships are 4.0.2.0. Run a copy whose redirects match the DLLs.
function Get-FixedVsixPublisher([string]$binDir) {
    $copy = Join-Path $env:LOCALAPPDATA 'Waywo\Erd\VsixPublisher'
    if (Test-Path $copy) { Remove-Item $copy -Recurse -Force }
    New-Item -ItemType Directory $copy | Out-Null
    Get-ChildItem $binDir -File | Copy-Item -Destination $copy
    Copy-Item (Join-Path $binDir 'lib') (Join-Path $copy 'lib') -Recurse

    $configPath = Join-Path $copy 'VsixPublisher.exe.config'
    [xml]$config = Get-Content $configPath -Raw
    $ns = New-Object Xml.XmlNamespaceManager $config.NameTable
    $ns.AddNamespace('a', 'urn:schemas-microsoft-com:asm.v1')
    foreach ($dep in $config.SelectNodes('//a:dependentAssembly', $ns)) {
        $name = $dep.SelectSingleNode('a:assemblyIdentity', $ns).name
        $dll = Get-ChildItem $copy -Recurse -Filter "$name.dll" | Select-Object -First 1
        if (-not $dll) { continue }
        $actual = [Reflection.AssemblyName]::GetAssemblyName($dll.FullName).Version.ToString()
        $redirect = $dep.SelectSingleNode('a:bindingRedirect', $ns)
        if ($redirect.newVersion -ne $actual) {
            Write-Host "Fixing VsixPublisher redirect: $name $($redirect.newVersion) -> $actual"
            $redirect.newVersion = $actual
        }
    }
    $config.Save($configPath)
    return (Join-Path $copy 'VsixPublisher.exe')
}

# The Marketplace page is made from README.md: the text before the first section, plus the sections
# below. Build, development and publishing sections are left out. Relative links are made absolute,
# and README images are mapped to the assets in publishManifest.json.
$overviewSections = @('What it does', 'Requirements', 'Use', 'Licence')
function Update-Overview([string]$readmePath, [string]$overviewPath, [string]$repoUrl) {
    $lines = [IO.File]::ReadAllLines($readmePath)
    $out = New-Object System.Collections.Generic.List[string]
    $keep = $true
    foreach ($line in $lines) {
        if ($line -match '^## (.+)$') { $keep = $overviewSections -contains $Matches[1].Trim() }
        if ($keep) { $out.Add($line) }
    }
    $text = ($out -join "`n").Trim() + "`n"
    $text = $text -replace '\]\(docs/images/', '](images/'
    $text = [regex]::Replace($text, '\]\((?!https?:|#|images/)([^)]+)\)', { param($m) "]($repoUrl/blob/main/$($m.Groups[1].Value))" })
    $header = "<!-- Made from README.md by Publish-Marketplace.ps1. Edit README.md, not this file. -->`n"
    [IO.File]::WriteAllText($overviewPath, $header + $text, (New-Object Text.UTF8Encoding $false))
}

# 1. Check the two manifests agree.
$publish = Get-Content $manifestPath -Raw | ConvertFrom-Json
[xml]$vsix = Get-Content $vsixManifestPath -Raw
$identity = $vsix.PackageManifest.Metadata.Identity
Write-Host "Extension : $($vsix.PackageManifest.Metadata.DisplayName) $($identity.Version)"
Write-Host "Publisher : $($publish.publisher) (display name in VSIX: $($identity.Publisher))"
Write-Host "Listing   : https://marketplace.visualstudio.com/items?itemName=$($publish.publisher).$($publish.identity.internalName)"
if ($publish.identity.internalName -match '[\s-]') { throw 'internalName cannot contain spaces or hyphens.' }
# The Marketplace splits <Tags> on semicolons, and each tag can have at most 50 characters.
foreach ($tag in ($vsix.PackageManifest.Metadata.Tags -split ';')) {
    if ($tag.Trim().Length -gt 50) { throw "Tag too long (max 50 characters, separate tags with ';'): $tag" }
}
foreach ($asset in $publish.assetFiles) {
    if (-not (Test-Path (Join-Path $PSScriptRoot $asset.pathOnDisk))) { throw "Missing asset file: $($asset.pathOnDisk)" }
}
Update-Overview (Join-Path $root 'README.md') (Join-Path $PSScriptRoot $publish.overview) $publish.repo
Write-Host "Overview  : $($publish.overview), made from README.md"
if ($OverviewOnly) { return }

# 2. Build the Release VSIX.
if (-not $SkipBuild) {
    # The VSSDK does not always rewrite its copy of the manifest in obj when the source changes,
    # so a new version or tag list can be lost. Delete the copy to make the build write it again.
    Remove-Item (Join-Path $root 'src\Waywo.Erd.Vsix\obj\Release\net48\extension.vsixmanifest') -ErrorAction SilentlyContinue
    $msbuild = Find-VsTool 'MSBuild\Current\Bin\MSBuild.exe'
    & $msbuild (Join-Path $root 'src\Waywo.Erd.Vsix\Waywo.Erd.Vsix.csproj') /restore /p:Configuration=Release /v:m /nologo
    if ($LASTEXITCODE -ne 0) { throw "The build failed (exit code $LASTEXITCODE)." }
}
if (-not (Test-Path $vsixPath)) { throw "No VSIX at $vsixPath." }
Write-Host "VSIX      : $vsixPath ($([math]::Round((Get-Item $vsixPath).Length / 1KB)) KB)"
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead($vsixPath)
try {
    $reader = New-Object IO.StreamReader($zip.GetEntry('extension.vsixmanifest').Open())
    [xml]$built = $reader.ReadToEnd()
    $reader.Close()
} finally { $zip.Dispose() }
$builtVersion = $built.PackageManifest.Metadata.Identity.Version
if ($builtVersion -ne $identity.Version) {
    throw "The VSIX has version $builtVersion, but source.extension.vsixmanifest has $($identity.Version). Build again without -SkipBuild."
}

if ($Check) {
    Write-Host 'Check done. Nothing was published.'
    return
}

# 3. Publish.
if (-not $Token) { throw 'No token. Set VSMARKETPLACE_PAT or give -Token.' }
$publisher = Get-FixedVsixPublisher (Split-Path (Find-VsTool 'VSSDK\VisualStudioIntegration\Tools\Bin\VsixPublisher.exe'))
& $publisher publish -payload $vsixPath -publishManifest $manifestPath -personalAccessToken $Token -ignoreWarnings 'VSIXValidatorWarning01,VSIXValidatorWarning02'
if ($LASTEXITCODE -ne 0) { throw "VsixPublisher failed (exit code $LASTEXITCODE)." }
Write-Host 'Published. The Marketplace checks the upload before the extension is visible.'
