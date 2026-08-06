param(
    [switch]$ServerOnly,
    [switch]$NoBrowser
)

$ErrorActionPreference = "Stop"

$forgeRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$appVersion = "0.2.3"
$artifactPrefix = "ForgeCoreFoundry-v$appVersion"
$solutionRoot = $forgeRoot
$serverProject = Join-Path $solutionRoot "src\Lcc.ForgeCore.Server\Lcc.ForgeCore.Server.csproj"
$desktopProject = Join-Path $solutionRoot "src\Lcc.App\Lcc.App.csproj"
$logDirectory = Join-Path $forgeRoot "artifacts\development-logs"
$serverOutLog = Join-Path $logDirectory "$artifactPrefix-forgecore-server.out.log"
$serverErrorLog = Join-Path $logDirectory "$artifactPrefix-forgecore-server.err.log"

function Test-ForgeCoreHealth {
    try {
        $response = Invoke-RestMethod -Uri "http://127.0.0.1:5271/health" -TimeoutSec 2
        return $response.service -eq "ForgeCore Foundry"
    }
    catch {
        return $false
    }
}

if (-not (Test-Path -LiteralPath $serverProject)) {
    throw "ForgeCore server project was not found: $serverProject"
}

if (-not (Test-Path -LiteralPath $desktopProject)) {
    throw "LLM Control Center project was not found: $desktopProject"
}

if (-not (Test-ForgeCoreHealth)) {
    New-Item -ItemType Directory -Path $logDirectory -Force | Out-Null
    Write-Host "Starting ForgeCore Server..."
    $serverProcess = Start-Process `
        -FilePath "dotnet" `
        -ArgumentList @("run", "--project", "`"$serverProject`"", "-c", "Debug", "--no-launch-profile") `
        -WorkingDirectory $solutionRoot `
        -WindowStyle Hidden `
        -RedirectStandardOutput $serverOutLog `
        -RedirectStandardError $serverErrorLog `
        -PassThru

    $serverReady = $false
    for ($attempt = 0; $attempt -lt 30; $attempt++) {
        Start-Sleep -Milliseconds 500
        if (Test-ForgeCoreHealth) {
            $serverReady = $true
            break
        }
        if ($serverProcess.HasExited) {
            break
        }
    }

    if (-not $serverReady) {
        $serverError = if (Test-Path -LiteralPath $serverErrorLog) {
            Get-Content -LiteralPath $serverErrorLog -Raw
        }
        throw "ForgeCore Server did not start. $serverError"
    }
}

Write-Host "ForgeCore Server: http://127.0.0.1:5271"
if ($ServerOnly) {
    exit 0
}

Write-Host "Starting ForgeCore Foundry v$appVersion..."
if (-not $NoBrowser) {
    Start-Process "http://127.0.0.1:5271"
}

Push-Location $solutionRoot
try {
    & dotnet run --project $desktopProject -c Debug
    if ($LASTEXITCODE -ne 0) {
        throw "LLM Control Center exited with code $LASTEXITCODE."
    }
}
finally {
    Pop-Location
}
