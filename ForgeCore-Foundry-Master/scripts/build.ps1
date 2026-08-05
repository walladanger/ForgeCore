param(
    [string]$Version
)

# Root of the repository
$root = Split-Path -Parent $PSScriptRoot

# Ensure we are in the root folder
Set-Location $root

# Build solution in Release mode
Write-Host "Building solution..."
dotnet build "$root\\src\\Lcc.sln" -c Release
if ($LASTEXITCODE -ne 0) {
    Write-Error "Build failed. Aborting script."
    exit $LASTEXITCODE
}

# Determine output directory of the main app
$outDir = Join-Path $root "src\Lcc.App\bin\Release\net8.0"
if (-not (Test-Path $outDir)) {
    Write-Error "Output directory not found: $outDir"
    exit 1
}

# Resolve version if not supplied
if (-not $Version) {
    # Find latest tag that matches vX.Y.Z pattern
    $tags = git tag -l 'v*' | Sort-Object
    if ($tags.Count -gt 0) {
        $lastTag = $tags[-1]
        $parts = $lastTag.TrimStart('v').Split('.')
        if ($parts.Length -eq 3) {
            $patch = [int]$parts[2] + 1
            $Version = "$($parts[0]).$($parts[1]).$patch"
        } else {
            $Version = "0.0.1"
        }
    } else {
        $Version = "0.0.1"
    }
}
Write-Host "Using version: $Version"

# Destination folder for artifacts
$dest = Join-Path $root "Builds\$Version"
New-Item -ItemType Directory -Force -Path $dest | Out-Null
Copy-Item -Recurse -Force -Path "$outDir\*" -Destination $dest
Write-Host "Copied build output to $dest"

# Create ISO if oscdimg.exe is available (Windows ADK)
$oscdimg = Get-Command oscdimg.exe -ErrorAction SilentlyContinue
if ($null -ne $oscdimg) {
    $isoFolder = Join-Path $root "ISO"
    New-Item -ItemType Directory -Force -Path $isoFolder | Out-Null
    $isoPath = Join-Path $isoFolder "$Version.iso"
    Write-Host "Creating ISO at $isoPath"
    & $oscdimg.Path -n -m -o "$dest" "$isoPath"
} else {
    Write-Warning "oscdimg.exe not found. Skipping ISO creation."
}

# Create or update desktop shortcut to the new build's executable
$desktop = [Environment]::GetFolderPath('Desktop')
$linkName = "LLM Control Center.lnk"
$shortcutPath = Join-Path $desktop $linkName
if (Test-Path $shortcutPath) { Remove-Item $shortcutPath -Force }
$WshShell = New-Object -ComObject WScript.Shell
$shortcut = $WshShell.CreateShortcut($shortcutPath)
# Assuming the exe is named Lcc.App.exe and resides in the destination folder
$exePath = Join-Path $dest "Lcc.App.exe"
if (-not (Test-Path $exePath)) {
    # Fallback: find any .exe in dest
    $exeCandidates = Get-ChildItem -Recurse -Filter *.exe -Path $dest
    if ($exeCandidates.Count -gt 0) { $exePath = $exeCandidates[0].FullName }
}
$shortcut.TargetPath = $exePath
$shortcut.WorkingDirectory = $dest
# Optional: set an icon if available in the output assets
$iconCandidate = Get-ChildItem -Recurse -Filter *.ico -Path $outDir | Select-Object -First 1
if ($iconCandidate) { $shortcut.IconLocation = "$($iconCandidate.FullName),0" }
$shortcut.Save()
Write-Host "Desktop shortcut created at $shortcutPath pointing to $exePath"

# Commit changes, tag and push
git add .
git commit -m "Release version $Version"
git tag "v$Version"
# Push tags and changes
git push --tags
Write-Host "Pushed commit and tag v$Version to remote."
