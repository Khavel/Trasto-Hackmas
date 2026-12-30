# Windows desktop package. No window is opened. Installs nothing and does not change any hook.
[CmdletBinding()]
param(
    [switch]$WithFly,
    [switch]$Portable,
    [switch]$Offline
)
$ErrorActionPreference = 'Stop'
Push-Location (Join-Path $PSScriptRoot '..')
try {
    $project='src/Trasto.Pet/Trasto.Pet.csproj'
    $version=([xml](Get-Content -Raw -LiteralPath $project)).Project.PropertyGroup.Version
    if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid version.' }
    $flavour='standard'
    $runtime=if ($Portable) {'portable'} else {'desktop'}
    $packageDir=Join-Path 'artifacts' ('package-'+$flavour+'-'+$runtime+'-'+[guid]::NewGuid().ToString('N').Substring(0,10))
    $folder=New-Item -ItemType Directory -Path $packageDir
    if ($folder.LinkTarget) { throw 'Choose a local directory.' }
    $build=Join-Path $folder.FullName 'build'
    $selfContained=$Portable.IsPresent.ToString().ToLowerInvariant()
    $arguments=@('publish',$project,'-c','Release','-r','win-x64','--disable-build-servers','-m:1',
        "-p:SelfContained=$selfContained","-p:PublishSelfContained=$selfContained",
        '-p:PublishSingleFile=true','-p:DebugType=none','-o',$build)
    if ($WithFly) {
        $publish = Join-Path $folder.FullName 'linux'
        $agentArgs = @('publish','src/Trasto.Agent','-c','Release','-r','linux-x64','--self-contained','true',
            '-p:PublishSingleFile=true','-p:EnableCompressionInSingleFile=true','-p:DebugType=none','-p:NuGetAudit=false','-o',$publish)
        if ($Offline) {
            $agentFeed=New-Item -ItemType Directory -Path (Join-Path $folder.FullName 'offline-linux')
            $agentArgs+=@('--source',$agentFeed.FullName)
        }
        & dotnet @agentArgs
        if ($LASTEXITCODE) {throw 'Failed to build Linux agent'}
        $agentFile=Join-Path $publish 'Trasto.Agent'
        $arguments+="-p:FlyAgentPath=$agentFile"
    }
    if ($Portable) {
        $arguments+=@('-p:IncludeNativeLibrariesForSelfExtract=true','-p:EnableCompressionInSingleFile=true')
        $receiver=@('publish','src/Trasto.Local','-c','Release','-r','win-x64','--self-contained','true',
            '-p:PublishSingleFile=true','-p:EnableCompressionInSingleFile=true','-p:DebugType=none',
            '-p:IncludeNativeLibrariesForSelfExtract=true','-p:NuGetAudit=false','-o',(Join-Path $folder.FullName 'hooks'))
        if ($Offline) {
            $empty=New-Item -ItemType Directory -Path (Join-Path $folder.FullName 'empty-local')
            $receiver+=@('--source',$empty.FullName)
        }
        & dotnet @receiver
        if ($LASTEXITCODE) {throw 'Receiver build failed'}
        $helper=Join-Path $folder.FullName 'Trasto.Local.exe'
        Copy-Item -LiteralPath (Join-Path $folder.FullName 'hooks/Trasto.Local.exe') -Destination $helper
        $localHash=(Get-FileHash -LiteralPath $helper -Algorithm SHA256).Hash.ToLowerInvariant()
        [IO.File]::WriteAllText("$helper.sha256","$localHash  Trasto.Local.exe"+[Environment]::NewLine)
    }
    if ($Offline) {
        $feed=New-Item -ItemType Directory -Path (Join-Path $folder.FullName 'empty-feed')
        $arguments+=@('--source',$feed.FullName,'-p:NuGetAudit=false')
    }
    & dotnet @arguments
    if ($LASTEXITCODE -ne 0) { throw 'Desktop build failed.' }
    $name='Trasto-'+$version+'.exe'
    $target=Join-Path $folder.FullName $name
    Copy-Item -LiteralPath (Join-Path $build 'Trasto.exe') -Destination $target
    $report=$null
    foreach($language in @('en','es')){
        $flag=if ($language -eq 'en') {'--verify'} else {'--verify-es'}
        $dir=if ($language -eq 'en') {'proof'} else {'proof-es'}
        $proof=Start-Process -FilePath $target -ArgumentList $flag,$dir -WorkingDirectory $folder.FullName -WindowStyle Hidden -PassThru
        if (!$proof.WaitForExit(60000)) { throw "Verification timed out for $language." }
        if ($proof.ExitCode -ne 0) { throw "Desktop verification failed for $language." }
        $result=Get-Content -Raw -LiteralPath (Join-Path $folder.FullName "$dir/check.json") | ConvertFrom-Json
        if ($result.placements -ne 600 -or $result.finalDelay -ne 0 -or !$result.totals.synthetic -or
            $result.totals.personalPins -or $result.totals.frames -lt 8 -or
            $result.totals.language -ne $language) {
            throw "Unexpected desktop verification results for $language."
        }
        if ($language -eq 'en') {$report=$result}
    }
    $hash=(Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash
    [IO.File]::WriteAllText(($target+'.sha256'),($hash.ToLowerInvariant()+'  '+$name+[Environment]::NewLine))
    [PSCustomObject]@{package=$packageDir; file=$name; bytes=(Get-Item -LiteralPath $target).Length;
        sha256=$hash; pins=$flavour; runtime=$runtime; p95Ms=$report.renderP95Ms; placements=$report.placements} | ConvertTo-Json -Compress
} finally { Pop-Location }
