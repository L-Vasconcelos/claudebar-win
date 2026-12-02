#requires -Version 7
# Release do ClaudeBar: versão no csproj -> publish -> instalador Inno -> (release no GitHub).
# Uso:  pwsh scripts/release.ps1 -Version 0.4.0
#       pwsh scripts/release.ps1 -Version 0.4.0 -Publish   (sobe a release no GitHub do repositório atual)
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string]$Version,
    [switch]$Publish   # sem esta flag nada é enviado ao GitHub
)
$ErrorActionPreference = 'Stop'
$repo   = Split-Path -Parent $PSScriptRoot
$csproj = Join-Path $repo "ClaudeBarWin.csproj"
$dist   = Join-Path $repo "dist"
$dotnet = if (Test-Path "$env:USERPROFILE\.dotnet\dotnet.exe") { "$env:USERPROFILE\.dotnet\dotnet.exe" } else { "dotnet" }

$iscc = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
    "C:\Program Files\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "ISCC.exe (Inno Setup 6) não encontrado." }

# 1) Versão no csproj
(Get-Content $csproj -Raw) -replace '<Version>[\d.]+</Version>', "<Version>$Version</Version>" |
    Set-Content $csproj -NoNewline
Write-Host "Versão -> $Version"

# 2) Publish self-contained, arquivo único
& $dotnet publish $csproj -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -o (Join-Path $repo "publish") --nologo -v minimal
if ($LASTEXITCODE) { throw "publish falhou" }

# 3) Instalador
New-Item -ItemType Directory -Force $dist | Out-Null
Get-ChildItem "$dist\*.exe" -ErrorAction SilentlyContinue | Remove-Item -Force
& $iscc (Join-Path $repo "installer\ClaudeBarWin.iss") "/DMyVersion=$Version"
if ($LASTEXITCODE) { throw "ISCC falhou" }
$setup = Join-Path $dist "ClaudeBarWin-Setup-$Version.exe"
Write-Host "OK -> $setup"

# 4) Release no GitHub (só com -Publish)
if ($Publish) {
    gh release create "v$Version" $setup --title "v$Version" --notes "ClaudeBar v$Version"
} else {
    Write-Host "DRY-RUN: nada enviado. Confira $dist e rode de novo com -Publish." -ForegroundColor Yellow
}
