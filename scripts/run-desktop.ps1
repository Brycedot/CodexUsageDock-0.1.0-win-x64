param(
    [switch]$Demo
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'desktop\CodexUsageDock\CodexUsageDock.csproj'
$arguments = @('run','--project',$project)
if ($Demo) { $arguments += @('--','--demo') }
dotnet @arguments

