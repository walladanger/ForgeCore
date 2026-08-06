param(
    [switch]$SkipBlender,
    [switch]$SkipPhp,
    [switch]$SkipPhoronix
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$externalRoot = Join-Path $repoRoot "tools\external"
$phoronixRoot = Join-Path $externalRoot "phoronix-test-suite"

New-Item -ItemType Directory -Path $externalRoot -Force | Out-Null

if (-not $SkipPhp) {
    Write-Host "Installing PHP CLI for Phoronix..."
    winget install --id PHP.PHP.8.4 --source winget --accept-package-agreements --accept-source-agreements --disable-interactivity
}

if (-not $SkipPhoronix) {
    Write-Host "Installing/updating Phoronix Test Suite from GitHub..."
    if (Test-Path -LiteralPath $phoronixRoot) {
        git -C $phoronixRoot fetch --depth=1 origin master
        git -C $phoronixRoot checkout -B master FETCH_HEAD
    }
    else {
        git clone --depth 1 https://github.com/phoronix-test-suite/phoronix-test-suite.git $phoronixRoot
    }
}

if (-not $SkipBlender) {
    Write-Host "Installing Blender..."
    winget install --id BlenderFoundation.Blender --source winget --accept-package-agreements --accept-source-agreements --disable-interactivity
    if ($LASTEXITCODE -ne 0) {
        Write-Warning "Latest Blender package failed. Trying Blender LTS 4.5."
        winget install --id BlenderFoundation.Blender.LTS.4.5 --source winget --accept-package-agreements --accept-source-agreements --disable-interactivity
    }
}

Write-Host ""
Write-Host "Optional provider setup attempted."
Write-Host "Run ForgeCore Bench doctor next to confirm readiness:"
Write-Host "  cd $repoRoot\tools\forgecore-bench-0.1.0-llm-handoff\forgecore-bench"
Write-Host "  `$env:PYTHONPATH='src'; py -m forgecore_bench doctor"
