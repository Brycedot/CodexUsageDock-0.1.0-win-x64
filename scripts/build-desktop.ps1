param()

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

Push-Location $root
try {
    dotnet build '.\desktop\CodexUsageDock\CodexUsageDock.csproj' -c Release
    dotnet run --project '.\desktop\CodexUsageDock.SmokeTests\CodexUsageDock.SmokeTests.csproj' -c Release
    dotnet publish '.\desktop\CodexUsageDock\CodexUsageDock.csproj' -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o '.\artifacts\desktop'

    $nativeCodex = Get-ChildItem '.\node_modules' -Filter 'codex.exe' -File -Recurse |
        Where-Object { $_.FullName -match 'win32-x64' } |
        Select-Object -First 1
    if (-not $nativeCodex) {
        throw 'The official Windows Codex CLI was not found. Run pnpm install first.'
    }

    $toolsDir = Join-Path $root 'artifacts\desktop\tools'
    New-Item -ItemType Directory -Path $toolsDir -Force | Out-Null
    Copy-Item -LiteralPath $nativeCodex.FullName -Destination (Join-Path $toolsDir 'codex.exe') -Force
} finally {
    Pop-Location
}

Write-Output 'Desktop build completed successfully.'
