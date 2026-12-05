<#
.SYNOPSIS
  Builds the Microsoft Store package (user-trust.plan.md): a multi-file self-contained publish (PublishSingleFile isn't
  supported inside a package), tools/msix/AppxManifest.xml with its tokens filled, the logos, then makeappx.
.EXAMPLE
  tools/msix/pack.ps1 -Out out-msix                       # local identity, unsigned .msix (needs the Windows SDK's makeappx)
  tools/msix/pack.ps1 -Out out-msix -Register             # no .msix: registers the folder as a package (Windows 개발자 모드)
  tools/msix/pack.ps1 -Out out-msix -IdentityName X -Publisher "CN=…" -PublisherName Y   # the Store identity (release workflow)
#>
param(
    [Parameter(Mandatory)] [string] $Out,
    [string] $IdentityName = 'GaugeOverlay.Local',
    [string] $Publisher = 'CN=GaugeOverlay Local',
    [string] $PublisherName = 'GaugeOverlay',
    [string] $Version,          # X.Y.Z; default: the csproj's, without a -beta.N
    [switch] $Register
)
$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot/../.."
if (-not $Version) {
    $Version = (Select-String "$root/App/GaugeOverlay.App.csproj" -Pattern '<Version>(.+)</Version>').Matches[0].Groups[1].Value -replace '-.*'
}
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Version $Version is not X.Y.Z" }

New-Item -ItemType Directory -Force $Out | Out-Null
$layout = Join-Path (Resolve-Path $Out) 'layout'
if (Test-Path $layout) { Remove-Item $layout -Recurse -Force }
dotnet publish "$root/App" -c Release -r win-x64 --self-contained -p:PublishSingleFile=false -o $layout -nologo
if ($LASTEXITCODE -ne 0) { throw 'publish failed' }
Get-ChildItem $layout -Filter *.pdb | Remove-Item

Copy-Item "$PSScriptRoot/Assets" "$layout/Assets" -Recurse
$manifest = (Get-Content "$PSScriptRoot/AppxManifest.xml" -Raw -Encoding utf8).
    Replace('$IdentityName$', [Security.SecurityElement]::Escape($IdentityName)).
    Replace('$Publisher$', [Security.SecurityElement]::Escape($Publisher)).
    Replace('$PublisherName$', [Security.SecurityElement]::Escape($PublisherName)).
    Replace('$Version$', "$Version.0")
Set-Content "$layout/AppxManifest.xml" $manifest -Encoding utf8 -NoNewline

if ($Register) {
    # A loose package: needs Windows 개발자 모드 (설정 → 시스템 → 개발자용). Remove: Get-AppxPackage GaugeOverlay.Local | Remove-AppxPackage
    Add-AppxPackage -Register "$layout/AppxManifest.xml"
    "Registered $IdentityName $Version.0 from $layout"
    return
}
$makeappx = Get-ChildItem "${env:ProgramFiles(x86)}/Windows Kits/10/bin/*/x64/makeappx.exe" -ErrorAction SilentlyContinue |
    Sort-Object FullName -Descending | Select-Object -First 1
if (-not $makeappx) { throw 'makeappx.exe not found: install the Windows SDK, or use -Register' }
$msix = Join-Path (Resolve-Path $Out) "GaugeOverlay-v$Version.msix"
& $makeappx.FullName pack /d $layout /p $msix /o
if ($LASTEXITCODE -ne 0) { throw 'makeappx failed' }
$msix
