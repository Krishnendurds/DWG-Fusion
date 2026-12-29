# Installs the Single DWG add-in for every Revit version (2019 and newer) found on this PC.
# Use -Uninstall to remove it. -Target is only for testing.
param([switch]$Uninstall, [string]$Target = "$env:APPDATA\Autodesk\Revit\Addins")
$here = Split-Path $MyInvocation.MyCommand.Path
Get-ChildItem $here -Recurse -File | Unblock-File
$found = 0
foreach ($year in 2019..2030) {
    if (-not (Test-Path "$env:ProgramFiles\Autodesk\Revit $year\Revit.exe")) { continue }
    $dir = Join-Path $Target $year
    if ($Uninstall) { Remove-Item "$dir\SingleDwg.addin", "$dir\SingleDwg" -Recurse -Force -ErrorAction SilentlyContinue; "Removed from Revit $year"; continue }
    try {
        New-Item -ItemType Directory -Force "$dir\SingleDwg" | Out-Null
        Copy-Item (Join-Path $here ($(if ($year -le 2024) { "net472" } else { "net8" }) + "\SingleDwg.dll")) "$dir\SingleDwg" -Force -ErrorAction Stop
        Copy-Item "$here\SingleDwg.addin" $dir -Force -ErrorAction Stop
        "Installed for Revit $year"; $found++
    } catch { "Revit $year : close Revit and run again ($($_.Exception.Message))" }
}
if (-not $Uninstall -and $found -eq 0) { "No Revit 2019 or newer was installed." }
