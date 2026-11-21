# Makes the release zip, publish\DOG.ai-win-x64.zip, from a fresh publish (M26 step 3).
#
#   dotnet publish src/DogAI.App -p:PublishProfile=win-x64
#   pwsh tools/make-zip.ps1
#
# The zip holds exactly what the install page says: DOG.ai.exe (the launcher), portable.txt and app\ (the program, with
# app\licenses: the licences of what it carries from others). Never the whole publish folder: publish\win-x64 also keeps
# files of older publishes, and data\ or models\ when a copy was run there. The script refuses an app\ older than the
# newest commit's sources, a missing licence file, and any data\ or models\ path in what it zips; it prints the size and
# the SHA-256 for the release's text.
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$publish = Join-Path $repo 'publish\win-x64'
$zip = Join-Path $repo 'publish\DOG.ai-win-x64.zip'
foreach ($need in 'DOG.ai.exe', 'portable.txt', 'app\DOG.ai.exe', 'app\licenses\THIRD-PARTY-NOTICES.txt',
                  'app\licenses\dotnet-THIRD-PARTY-NOTICES.txt', 'app\licenses\webview2-NOTICE.txt') {
    if (-not (Test-Path (Join-Path $publish $need))) { throw "Not in $publish`: $need. Publish first." }
}
$built = (Get-Item (Join-Path $publish 'app\DOG.ai.dll')).LastWriteTime
$committed = [DateTime]::Parse((git -C $repo log -1 --format=%cI -- src))
if ($built -lt $committed) { throw "app\ was published before the newest commit to src ($committed). Publish again." }

$files = @(
    Get-Item (Join-Path $publish 'DOG.ai.exe'), (Join-Path $publish 'portable.txt')
    Get-ChildItem (Join-Path $publish 'app') -Recurse -File
)
$bad = $files | Where-Object { $_.FullName.Substring($publish.Length + 1) -match '^(data|models)\\|\\(data|models)\\' }
if ($bad) { throw "Refused: $($bad[0].FullName)" }

Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
if (Test-Path $zip) { Remove-Item $zip }
$archive = [IO.Compression.ZipFile]::Open($zip, 'Create')
try {
    foreach ($f in $files) {
        $entry = $f.FullName.Substring($publish.Length + 1).Replace('\', '/')
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $f.FullName, $entry, 'Optimal')
    }
} finally { $archive.Dispose() }
$z = Get-Item $zip
"{0}: {1} files, {2:0.0} MB" -f $z.Name, $files.Count, ($z.Length / 1MB)
"SHA-256: " + (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
