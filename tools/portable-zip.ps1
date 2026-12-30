# Package only verified release files. Never copy a working desktop directory.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Package)
$ErrorActionPreference = 'Stop'
$directory = (Resolve-Path -LiteralPath $Package).Path
$root = Split-Path $PSScriptRoot
$version = ([xml](Get-Content -Raw -LiteralPath "$root/src/Trasto.Pet/Trasto.Pet.csproj")).Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Unexpected version' }
$exe = "Trasto-$version.exe"
$exePath = Join-Path $directory $exe
$hash = (Get-FileHash -LiteralPath $exePath -Algorithm SHA256).Hash.ToLowerInvariant()
if ((Get-Content -Raw -LiteralPath "$exePath.sha256").Trim() -cne "$hash  $exe") { throw 'Executable changed' }
if (!(Test-Path -LiteralPath "$directory/linux/Trasto.Agent" -PathType Leaf)) { throw 'Build with -WithFly' }
foreach ($lang in @('en','es')) {
    $folder = if ($lang -eq 'en') {'proof'} else {'proof-es'}
    $check = Get-Content -Raw -LiteralPath "$directory/$folder/check.json" | ConvertFrom-Json
    if ($check.totals.personalPins -or !$check.totals.synthetic -or $check.totals.language -ne $lang -or $check.placements -ne 600) { throw 'Verification incomplete' }
}
$localHash=(Get-FileHash -LiteralPath "$directory/Trasto.Local.exe" -Algorithm SHA256).Hash.ToLowerInvariant()
if ((Get-Content -Raw -LiteralPath "$directory/Trasto.Local.exe.sha256").Trim() -cne "$localHash  Trasto.Local.exe") {throw 'Receiver changed'}
$files = [ordered]@{
    'Trasto.Local.exe' = "$directory/Trasto.Local.exe"
    'Trasto.Local.exe.sha256' = "$directory/Trasto.Local.exe.sha256"
    'AGENT-SETUP.txt' = "$root/tools/agent-setup.txt"
    $exe = $exePath
    "$exe.sha256" = "$exePath.sha256"
    'START-HERE.txt' = "$root/tools/portable-start.txt"
    'NOTICE.md' = "$root/NOTICE.md"
}
foreach ($project in @('Agent','Pet')) {
    $assets = Get-Content -LiteralPath "$root/src/Trasto.$project/obj/project.assets.json" -Raw | ConvertFrom-Json -AsHashtable
    $runtimeFile = if ($project -eq 'Pet') { 'net10.0-windows/win-x64/Trasto.deps.json' } else { 'net10.0/linux-x64/Trasto.Agent.deps.json' }
    $deps = Get-Content -LiteralPath "$root/src/Trasto.$project/bin/Release/$runtimeFile" -Raw | ConvertFrom-Json -AsHashtable
    $packs = @($deps.libraries.Keys | Where-Object { $_ -match '^runtimepack\.Microsoft\.(NETCore|WindowsDesktop)\.App\.Runtime\.(win|linux)-x64/\d+\.\d+\.\d+$' })
    if ($packs.Count -ne $(if ($project -eq 'Agent') { 1 } else { 2 })) { throw 'Publish both self-contained runtimes first' }
    foreach ($pack in $packs) {
        $id, $revision = $pack.Substring('runtimepack.'.Length).ToLowerInvariant().Split('/')
        $entries = if ($id.Contains('windowsdesktop')) { @('LICENSE') } else { @('LICENSE.TXT','THIRD-PARTY-NOTICES.TXT') }
        foreach ($file in $entries) {
            $match = @($assets.packageFolders.Keys | ForEach-Object {Join-Path $_ "$id/$revision/$file"} | Where-Object {Test-Path -LiteralPath $_ -PathType Leaf})
            if (!$match.Count) { throw "Missing $id notice" }
            $files["notices/$id-$revision/$file"] = $match[0]
        }
    }
}
$name = "Trasto-$version-win-x64.zip"
$target = Join-Path $directory $name
$archive = [IO.Compression.ZipFile]::Open($target,[IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($entry in $files.GetEnumerator()) {
        $item = Get-Item -LiteralPath $entry.Value
        if ($item.LinkTarget -or !$item.Length) { throw 'Unexpected archive input' }
        $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$item.FullName,$entry.Key)
    }
} finally { $archive.Dispose() }
$zipHash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText("$target.sha256","$zipHash  $name" + [Environment]::NewLine)
Write-Output "$zipHash  $name"
