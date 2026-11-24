# The labels on DOG.ai's screens, for ScreenNamesTests (M32 step 2): every name set apart in a help line, a warning, a
# note or an error must be the label of some control. This reads the LABELS part of each screen a guide walk saved
# (buttons, links, labels, options, headings, tabs, group names; not chats, messages, list rows or kept items) and writes
# them, one a line, into tests/DogAI.Tests/Wording/screen-labels.txt.
#
#   pwsh tools/guide-shots.ps1 -Prepare made-up -Links voice     the made-up folder (after a publish)
#   pwsh tools/guide-read.ps1 -Out <walk>                        the walk
#   pwsh tools/screen-labels.ps1 -From <walk>                    the list
#
# Walk the made-up folder only: never the owner's data. A label holding a path, the Windows user name, a figure that
# moves (memory, sizes, counts) or the name of one of this PC's sound devices is left out.
param([Parameter(Mandatory)][string]$From)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$repo = Split-Path $PSScriptRoot -Parent
$out = Join-Path $repo 'tests\DogAI.Tests\Wording\screen-labels.txt'
$user = $env:USERNAME
$labels = [Collections.Generic.SortedSet[string]]::new([StringComparer]::Ordinal)
$files = Get-ChildItem $From -Filter *.txt
foreach ($file in $files) {
    $text = Get-Content -Raw -Encoding utf8 $file.FullName
    $at = $text.IndexOf("`nLABELS:`n")
    if ($at -lt 0) { throw "$($file.Name) has no LABELS part: walk again with today's tools/guide-read.ps1" }
    foreach ($line in $text.Substring($at + 9) -split "`n") {
        $l = $line.Trim()
        if (-not $l -or $l.StartsWith('#')) { continue }
        if ($l -match ':\\|\\\\|/' -or ($user -and $l -match [regex]::Escape($user))) { continue }
        if ($l -match '\d') { continue }   # sizes, counts, times, versions: they move from run to run
        if ($l -match '^(Microphone|Speakers|Headphones|Headset|Line in|Realtek|Digital)\b.*\(') { continue }   # this PC's own sound devices
        [void]$labels.Add($l)
    }
}
$head = @(
    '# The labels on DOG.ai''s screens, read from a guide walk of the made-up folder by tools/screen-labels.ps1 (M32 step 2).',
    '# ScreenNamesTests: a name set apart in wording must be one of these, a literal label in a .razor file, a Settings or',
    '# Models name, or listed in ScreenNamesTests.Unwalked. Made again with the script; never edited by hand.'
)
$enc = [Text.UTF8Encoding]::new($false)
[IO.File]::WriteAllText($out, (($head + @($labels)) -join "`n") + "`n", $enc)
"$($labels.Count) labels from $($files.Count) screens -> $out"
