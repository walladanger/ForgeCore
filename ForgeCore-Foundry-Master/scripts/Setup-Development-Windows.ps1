#requires -Version 5.1

[CmdletBinding()]
param(
    [bool]$InstallVisualStudio = $true,
    [bool]$InstallGit = $true,
    [bool]$InstallDotNet = $true,
    [bool]$InstallAvaloniaTemplates = $true
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"

$root = Split-Path $PSScriptRoot -Parent
$artifactDir = Join-Path $root "artifacts\setup"
New-Item -ItemType Directory -Force -Path $artifactDir | Out-Null
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$log = Join-Path $artifactDir "setup-$stamp.log"
$report = Join-Path $artifactDir "report-$stamp.txt"

Start-Transcript -Path $log -Force | Out-Null

function Test-Command([string]$Name) {
    return [bool](Get-Command $Name -ErrorAction SilentlyContinue)
}

function Update-Path {
    $machine = [Environment]::GetEnvironmentVariable("Path", "Machine")
    $user = [Environment]::GetEnvironmentVariable("Path", "User")
    
    $pathParts = @()
    if ($machine) { $pathParts += $machine }
    if ($user) { $pathParts += $user }
    
    $rawPath = $pathParts -join ";"
    $env:Path = [Environment]::ExpandEnvironmentVariables($rawPath)
}

function Install-Package([string]$Id, [string]$Name, [string]$Override = "") {
    if (-not (Test-Command "winget")) {
        throw "winget is not installed. Install or update Microsoft App Installer."
    }

    $packageArgs = @(
        "install", "--id", $Id, "--exact",
        "--accept-package-agreements",
        "--accept-source-agreements"
    )

    if ($Override) {
        $packageArgs += @("--override", $Override)
    }

    Write-Host "`nInstalling $Name..." -ForegroundColor Cyan
    & winget @packageArgs

    if ($LASTEXITCODE -ne 0) {
        Write-Warning "$Name returned exit code $LASTEXITCODE. Review the log."
    }
}

try {
    if ($InstallGit -and -not (Test-Command "git")) {
        Install-Package "Git.Git" "Git"
        Update-Path
    }

    $hasDotNet8 = $false
    if (Test-Command "dotnet") {
        $hasDotNet8 = [bool]((& dotnet --list-sdks) | Where-Object { $_ -match "^8\." })
    }

    if ($InstallDotNet -and -not $hasDotNet8) {
        Install-Package "Microsoft.DotNet.SDK.8" ".NET 8 SDK"
        Update-Path
    }

    if ($InstallVisualStudio) {
        $vsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
        if (-not (Test-Path $vsWhere)) {
            Install-Package `
                "Microsoft.VisualStudio.2022.Community" `
                "Visual Studio 2022 Community" `
                "--wait --passive --norestart --add Microsoft.VisualStudio.Workload.ManagedDesktop --includeRecommended"
        }
    }

    if ($InstallAvaloniaTemplates) {
        if (-not (Test-Command "dotnet")) {
            throw "dotnet is not available. Restart PowerShell and rerun."
        }

        & dotnet new install Avalonia.Templates
        if ($LASTEXITCODE -ne 0) {
            Write-Warning "Avalonia template installation failed."
        }
    }

    @(
        "LLM Control Center development setup report"
        "Generated: $(Get-Date -Format o)"
        ""
        "Git:"
        $(if (Test-Command "git") { & git --version } else { "Not detected" })
        ""
        ".NET SDKs:"
        $(if (Test-Command "dotnet") { & dotnet --list-sdks } else { "Not detected" })
        ""
        "NVIDIA:"
        $(if (Test-Command "nvidia-smi") {
            & nvidia-smi --query-gpu=index,name,memory.total,driver_version --format=csv,noheader
        } else {
            "nvidia-smi not detected"
        })
    ) | Set-Content -Path $report -Encoding UTF8

    Write-Host "`nDevelopment setup complete." -ForegroundColor Green
    Write-Host "Report: $report"
    Write-Host "Log: $log"
}
catch {
    Write-Host "`nSETUP FAILED: $($_.Exception.Message)" -ForegroundColor Red
    Write-Host "Log: $log" -ForegroundColor Yellow
    exit 1
}
finally {
    try { Stop-Transcript | Out-Null } catch {}
}
