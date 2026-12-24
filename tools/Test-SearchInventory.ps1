<#
.SYNOPSIS
    Lists every button, setting and menu item in TrayTrigger that neither Search everything nor Smart Search reaches.

.DESCRIPTION
    Runs the Debug build's --test-search-coverage inventory. It opens every page and tab, Game Details (each tab and
    Settings section) and Edit Tool, and lists each control a person can use; then it adds every control written in the
    Views' XAML (every dialog, every right-click menu, and controls a page shows only in some states). It asks both
    searches for each by its label.

    Left out of the result, each for its reason:
    - Page tools, not things to search for: filter and search boxes, sort buttons and arrows, view buttons the view-mode
      settings cover, column sizing, Save, Cancel, Browse, "More ..." menus, tab buttons, Clear filters or selection.
    - One game's or tool's settings and actions (Game Details, Edit Game, Copy Settings, Edit Tool, the game and tool right-click menus):
      they need its name ("admin witcher"), and AskGameSettingLandingTests checks where each lands.
    - One entry's actions (an Activity row, a collection's menu).
    - The steps inside a dialog that is itself found (Edit Theme, Check for Updates, Scan for Games, Add Game, the
      pickers): its Use, Select All, Randomize.
    - Help buttons ("How ... works", "About ..."): Help is searched itself.
    - Fullscreen mode's Power menu (Sleep, Restart, Shut Down): a search box shouldn't turn the PC off.
    - The side bar's page buttons and links to a page: pages are found by their names.
    Run before each release, with TrayTrigger closed. Exits 1 when something is left that no search reaches.
#>
param(
    [string]$Exe = (Join-Path $PSScriptRoot '..\bin\Debug\net10.0-windows\win-x64\TrayTrigger.exe'),
    [string]$Out = (Join-Path $PSScriptRoot '..\bin\shots\search-inventory.tsv')
)

New-Item -ItemType Directory -Force (Split-Path $Out) | Out-Null
& $Exe --test-search-coverage inventory $Out | Out-Null
$proc = Get-Process TrayTrigger -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq (Resolve-Path $Exe).Path }
if ($proc) { $proc | Wait-Process -Timeout 600 }
if (-not (Test-Path $Out)) { Write-Error "No inventory written to $Out"; exit 2 }

$pageTools = '^(Filter |Search |Reverse the sort|Sort by |Previous |Next |More |_Save|_Cancel|Browse |Show All|Show \d+ More|Clear hotkey|Identify|' +
    'Clear Filters|Clear selection|Reset Column|Size (All )?Columns? to Fit|Full Screen|How |About (?!TrayTrigger))' +
    '|view$|^Show poster details on hover|^(Overview|Key Features|Feedback|All|Identity & Library|Display & Sound|Year|All Time|SteamDB|Open all news|Where this info comes from)$'
$fullscreenPower = '^(Sleep|Restart|Shut Down\.*|Switch to Desktop Mode)$'
$oneItem = '^(Game Details|GameDetailsDialog|CopySettingsDialog|GameEditPanel|LibraryView\.Menus|Edit Tool|ToolEditDialog|ToolsView \W|ActivityView \W ActivityRowContextMenu|SearchResultMenus)'
$dialogSteps = '^(CropArtDialog|FolderBatchImportDialog|GameCandidatePickerDialog|GameMatchPickerDialog|LauncherDetectionDialog|QuickInputDialog|' +
    'ScriptTestResultDialog|UpdateDialog|WelcomeDialog|WhatsNewDialog|ModernDialog|CollectionsDialog|ThemeEditDialog|ColorPickerPanel|FilterFlyout|AskPanel|MainWindow)'
# Found by other words or by the row they act on: System shows Display Settings and Get Driver only in some states, and
# each is answered by its subject ("display settings", "driver"); a collection is deleted from its own menu; See All
# Changes opens What's New, which is what Smart Search answers it with.
$otherWords = '^(Display Settings|Get Driver|Open Activity & History|Delete Collection|Show in Log|See All Changes)$'

$rows = Import-Csv $Out -Delimiter "`t" -Encoding UTF8
$missed = $rows | Where-Object {
    $_.smart -eq 'NO' -and $_.everything -eq 'NO' -and $_.label.Trim() -ne '' -and
    $_.label -notmatch $pageTools -and $_.label -notmatch $fullscreenPower -and $_.label -notmatch $otherWords -and
    $_.where -notmatch $oneItem -and $_.where -notmatch $dialogSteps
}
Write-Host "$($rows.Count) controls checked; $(@($missed).Count) reached by neither search."
$missed | Sort-Object where, label -Unique | Format-Table where, label, kind -AutoSize
if (@($missed).Count -gt 0) { exit 1 }
