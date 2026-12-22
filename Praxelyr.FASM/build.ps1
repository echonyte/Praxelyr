param(
    [string]$FasmDir = $env:FASM_DIR
)

$ErrorActionPreference = 'Stop'

$fasmExe = $null
if ($FasmDir -and (Test-Path (Join-Path $FasmDir 'FASM.EXE'))) {
    $fasmExe = Join-Path $FasmDir 'FASM.EXE'
    $env:INCLUDE = Join-Path $FasmDir 'INCLUDE'
} else {
    $cmd = Get-Command fasm.exe -ErrorAction SilentlyContinue
    if ($cmd) {
        $fasmExe = $cmd.Source
        if (-not $env:INCLUDE) {
            $env:INCLUDE = Join-Path (Split-Path $fasmExe -Parent) 'INCLUDE'
        }
    }
}

if (-not $fasmExe) {
    Write-Error 'fasm.exe not found. Add it to PATH or pass -FasmDir <path>.'
    exit 1
}

Push-Location $PSScriptRoot
try {
    & $fasmExe 'praxelyr.asm' 'praxelyr.exe'
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    $size = (Get-Item 'praxelyr.exe').Length
    Write-Host "Built praxelyr.exe ($size bytes / $([Math]::Round($size / 1024, 1)) KB)"
} finally {
    Pop-Location
}
