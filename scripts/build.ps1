param()

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$nodeCommand = Get-Command node -ErrorAction SilentlyContinue
$node = if ($nodeCommand) { $nodeCommand.Source } else { $null }
if (-not $node) {
    $bundledNode = Join-Path $env:USERPROFILE '.cache\codex-runtimes\codex-primary-runtime\dependencies\node\bin\node.exe'
    if (Test-Path -LiteralPath $bundledNode) { $node = $bundledNode }
}
if (-not $node) { throw 'Node.js was not found. Install Node.js or run this script from Codex Desktop.' }

Push-Location $root
try {
    & "$PSScriptRoot\generate-icons.ps1"
    & "$PSScriptRoot\build-desktop.ps1"
} finally {
    Pop-Location
}

Write-Output 'Desktop build completed successfully.'
