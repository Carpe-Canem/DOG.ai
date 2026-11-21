# Counts the words on every screen a guide walk saved (M28: the wording diet, before and after).
#
#   pwsh tools/guide-shots.ps1 -Prepare made-up -Links voice     the made-up folder, freshly prepared
#   pwsh tools/guide-read.ps1 -Out <folder>                      the walk: Workbench dark, 1,400 px (its defaults)
#   pwsh tools/word-count.ps1 -From <folder>                     one line a screen, then the total
#   pwsh tools/word-count.ps1 -From <after> -Before <before>     the same with the count before and the change
#
# What is counted: the VISIBLE part of each <screen>.txt (the page's innerText: what is on screen, closed folds, hidden
# Settings categories and hidden editor tabs left out), split on white space. Warnings are not told apart. M28 step 1
# took the count before on the published build of 030cfd8; step 6 counts again the same way.
param(
    [Parameter(Mandatory)][string]$From,
    [string]$Before = ''
)
$ErrorActionPreference = 'Stop'
function Count-Words($folder) {
    $counts = [ordered]@{}
    foreach ($f in Get-ChildItem $folder -Filter *.txt | Sort-Object Name) {
        $text = Get-Content $f.FullName -Raw
        $start = $text.IndexOf('VISIBLE:')
        $end = $text.IndexOf("`nALL TEXT:")
        if ($start -lt 0 -or $end -lt 0) { continue }
        $visible = $text.Substring($start + 8, $end - $start - 8)
        $counts[$f.BaseName] = @($visible -split '\s+' | Where-Object { $_ }).Count
    }
    $counts
}
$now = Count-Words $From
$then = if ($Before) { Count-Words $Before } else { $null }
$total = 0; $totalThen = 0
foreach ($name in $now.Keys) {
    $total += $now[$name]
    if ($then) {
        $was = $then[$name] ?? 0; $totalThen += $was
        $change = if ($was) { '{0:+0;-0}%' -f (100.0 * ($now[$name] - $was) / $was) } else { 'new' }
        '{0,-32} {1,6} {2,6} {3,7}' -f $name, $was, $now[$name], $change
    } else {
        '{0,-32} {1,6}' -f $name, $now[$name]
    }
}
if ($then) { '{0,-32} {1,6} {2,6} {3,7}' -f 'TOTAL', $totalThen, $total, ('{0:+0;-0}%' -f (100.0 * ($total - $totalThen) / $totalThen)) }
else { '{0,-32} {1,6}' -f "TOTAL ($($now.Count) screens)", $total }
