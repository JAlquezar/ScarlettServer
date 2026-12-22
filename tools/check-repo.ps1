# Reglas del repositorio que se comprueban en CI:
#  - ningun .cs de producto pasa de 400 lineas (tests excluidos)
#  - no hay artefactos de compilacion nativa versionados
param([int]$MaxLines = 400)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$failures = @()
$tracked = @(git -C $root ls-files)
if ($LASTEXITCODE -ne 0) { throw 'git ls-files failed' }
foreach ($file in $tracked) {
    if ($file -match '\.(obj|pdb|ilk|exp)$') { $failures += "Compiled artifact is versioned: $file"; continue }
    if ($file -notmatch '\.cs$' -or $file -match '(^|/)tests/') { continue }
    $path = Join-Path $root $file
    if (-not (Test-Path -LiteralPath $path)) { continue }
    $count = [System.IO.File]::ReadAllLines($path).Length
    if ($count -gt $MaxLines) { $failures += "$file has $count lines (max $MaxLines)" }
}
if ($failures.Count -gt 0) {
    $failures | ForEach-Object { Write-Host "FAIL $_" }
    exit 1
}
Write-Host "Repository rules OK ($($tracked.Count) tracked files)"
