# Builds ready-to-copy Alite releases.
#   .\publish.ps1                  -> Distro\        (Windows x64)
#   .\publish.ps1 -Platform linux  -> Distro-linux\  (Linux x64)
#   .\publish.ps1 -Platform all    -> both
# Framework-dependent: players need the .NET 10 Runtime installed (it is not bundled).
param(
    [ValidateSet('win', 'linux', 'all')]
    [string]$Platform = 'win'
)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

function Publish-One([string]$rid, [string]$outDir) {
    if (Get-Process Alite -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$PSScriptRoot\$outDir\*" }) {
        throw "Alite is running from $outDir - close it first."
    }
    if (Test-Path $outDir) { Remove-Item $outDir -Recurse -Force }
    dotnet publish Alite.csproj -c Release -r $rid --self-contained false `
        -p:DebugType=None -p:DebugSymbols=false -o $outDir
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish for $rid failed ($LASTEXITCODE)" }

    # No per-machine settings in a fresh distro: it starts with the defaults (remastered ships, realistic space)
    Remove-Item (Join-Path $outDir 'settings.json') -ErrorAction SilentlyContinue

    if ($rid -like 'linux-*') {
        # Files copied from Windows lose the executable bit, so ship a launcher that works either way:
        #   sh run.sh     (or chmod +x Alite run.sh, then ./run.sh)
        $launcher = @'
#!/bin/sh
# Alite launcher - needs the .NET 10 Runtime (https://dotnet.microsoft.com/download/dotnet/10.0)
cd "$(dirname "$0")" || exit 1
if [ -x ./Alite ]; then exec ./Alite "$@"; fi
exec dotnet Alite.dll "$@"
'@
        # Unix line endings, no BOM - a CRLF shebang breaks sh
        [System.IO.File]::WriteAllText((Join-Path (Resolve-Path $outDir) 'run.sh'), ($launcher -replace "`r`n", "`n"), [System.Text.UTF8Encoding]::new($false))
    }
    Write-Host "Ready: $(Join-Path $PSScriptRoot $outDir)"
}

if ($Platform -in 'win', 'all')   { Publish-One 'win-x64'   'Distro' }
if ($Platform -in 'linux', 'all') { Publish-One 'linux-x64' 'Distro-linux' }
