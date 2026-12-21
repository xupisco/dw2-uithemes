# Lists the Steam Workshop mods whose content bundle the game skipped in its last session.
# When the game is started through the DW2 Mod Launcher, it mounts some Workshop mods twice
# ("A Virtual File Provider with the root path "/steam/<id>/" already exists" in SessionLog.txt), and part
# of those mods then lose their .bundle for that session. Mods without a bundle get the error with no effect.
# Usage: .\check-bundles.ps1 [-GameDir "..."] [-WorkshopDir "..."]
param(
    [string]$GameDir = 'D:\games\steam\steamapps\common\Distant Worlds 2',
    [string]$WorkshopDir = 'D:\games\steam\steamapps\workshop\content\1531540'
)
$ErrorActionPreference = 'Stop'

$log = Get-Content (Join-Path $GameDir 'data\Logs\SessionLog.txt') -Raw
Write-Host ($log -split "`n")[0].Trim()

# The mod list the game read: the profile named in currentProfile.txt, else mods.json.
$modsDir = Join-Path $GameDir 'mods'
$listFile = Join-Path $modsDir 'mods.json'
$profileFile = Join-Path $modsDir 'currentProfile.txt'
if (Test-Path $profileFile) {
    $name = (Get-Content $profileFile -Raw).Trim()
    $candidate = Join-Path $modsDir "mods.$name.json"
    if ($name -and (Test-Path $candidate)) { $listFile = $candidate }
}
$order = @((Get-Content $listFile -Raw | ConvertFrom-Json).order)
Write-Host "List: $(Split-Path $listFile -Leaf) ($($order.Count) mods)"

$loaded = [regex]::Matches($log, 'Loading Mod Content Bundle: [^\r\n]*?([^\\/\r\n]+\.bundle)') | ForEach-Object { $_.Groups[1].Value }
$ids = [regex]::Matches($log, 'root path "/steam/(\d+)/') | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique

$missing = 0
foreach ($id in $ids) {
    $folder = Join-Path $WorkshopDir $id
    $modJson = Join-Path $folder 'mod.json'
    $label = if (Test-Path $modJson) { (Get-Content $modJson -Raw | ConvertFrom-Json).displayName } else { $id }
    $position = [array]::IndexOf($order, "steam/$id") + 1
    # Name.<32 hex>.bundle files are parts of Name.bundle; only the main one is listed as loaded.
    $skipped = @(Get-ChildItem $folder -Filter *.bundle -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -notmatch '\.[0-9a-f]{32}\.bundle$' -and $loaded -notcontains $_.Name })
    if ($skipped.Count) {
        $missing++
        Write-Host ('{0,3}  MISSING  {1}  ({2})' -f $position, $label, ($skipped.Name -join ', ')) -ForegroundColor Red
    } else {
        Write-Host ('{0,3}  error    {1}' -f $position, $label) -ForegroundColor DarkGray
    }
}
Write-Host "Bundles loaded: $(@($loaded).Count) | mods mounted twice: $(@($ids).Count) | bundles skipped: $missing"
