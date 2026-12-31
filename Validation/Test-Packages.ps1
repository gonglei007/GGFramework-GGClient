#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Unity,
    [Parameter(Mandatory)][string]$Output,
    [ValidatePattern('^[a-f0-9]{40}$')][string]$Revision,
    [ValidateSet('Candidate','Tags','Migration','RuntimeRelease')][string]$Mode = 'Tags',
    [ValidateSet('Runtime','Flow','Recovery','Trio','StartupRuntime','All')][string]$Combination = 'All'
)
$ErrorActionPreference = 'Stop'
$Unity = (Resolve-Path -LiteralPath $Unity).Path
if ($Mode -eq 'RuntimeRelease' -and $Combination -ne 'Runtime') { throw 'RuntimeRelease requires Runtime' }
if ($Mode -eq 'Migration' -and $Combination -ne 'All') { throw 'Migration uses All' }

# Tags and Migration target the current release unless an older release SHA is requested.
$current = '284b9b17d03226c0cd9bedf2b5a51b06eb379ca0'
$previous = '22f449fab20a59c8c44c1c653dff9074980e396d'
$preview = '655730ce3577d6776933671047d7cf565349e41f'
$development = '38de9aae6c758f72dc243c2dc6d501c01f3a95d4'
if ($Mode -eq 'Candidate' -and !$Revision) { throw 'Candidate requires -Revision with a full commit SHA' }
if (!$Revision) { $Revision = $current }
if ($Mode -ne 'Candidate' -and $Revision -notin $current,$previous,$preview) {
    throw 'Unknown release commit. To install an unpublished candidate use -Mode Candidate -Revision <SHA>.'
}
if ($Mode -eq 'RuntimeRelease' -and $Revision -eq $preview) { throw 'For Runtime preview.1 use Tags on Unity 6000.7' }
if ($Mode -eq 'Migration' -and $Revision -eq $previous) { throw 'Migration targets the current release or preview.1' }
$historical = $Mode -ne 'Candidate' -and $Revision -eq $preview
$editorVersion = '6000.7.0f1'
if (!$historical -and $Combination -eq 'Runtime' -and (Get-Item $Unity).VersionInfo.ProductVersion.StartsWith('6000.3.13f1')) {
    $editorVersion = '6000.3.13f1'
}
if (!(Get-Item $Unity).VersionInfo.ProductVersion.StartsWith($editorVersion)) { throw "Expected Unity $editorVersion" }
$root = [IO.Path]::GetFullPath((Join-Path $Output "$Mode-$Combination"))
if (Test-Path $root) { throw "Use a fresh output folder: $root" }
$project = "$root/Host"
New-Item -ItemType Directory -Path "$project/Assets/Editor","$project/Packages","$project/ProjectSettings" -Force | Out-Null
"m_EditorVersion: $editorVersion" | Set-Content "$project/ProjectSettings/ProjectVersion.txt"
$prefix = 'com.gonglei.ggframework.'
$clientUrl = 'https://github.com/gonglei007/GGFramework-GGClient.git?path=/Client'
$coreUrl = 'https://github.com/gonglei007/GGFramework-Core.git#v0.4.0-preview.3'
# One source of truth for each compatible set. Candidate uses the current API and counts.
$releases = @{
    Current = @{ Sha=$current; Runtime='0.1.3'; Extensions='0.1.0-preview.3'; Counts=@{Runtime=16;Flow=9;Recovery=10} }
    Previous = @{ Sha=$previous; Runtime='0.1.2'; Extensions='0.1.0-preview.2'; Counts=@{Runtime=16;Flow=8;Recovery=10} }
    Preview = @{ Sha=$preview; Runtime='0.1.0-preview.1'; Extensions='0.1.0-preview.1'; Counts=@{Runtime=9;Flow=7;Recovery=9} }
    Development = @{ Sha=$development; Runtime='0.1.0-preview.1'; Extensions='0.1.0-preview.1'; Counts=@{Runtime=7;Flow=3;Recovery=4} }
}
$target = if ($historical) { 'Preview' } elseif ($Mode -ne 'Candidate' -and $Revision -eq $previous) { 'Previous' } else { 'Current' }
$baseline = if ($historical) { 'Development' } else { 'Previous' }
$parts = @('Runtime')
if ($Combination -in 'Flow','Trio','All') { $parts += 'Flow' }
if ($Combination -in 'Recovery','Trio','All') { $parts += 'Recovery' }
if ($Combination -in 'StartupRuntime','All') { $parts += 'Startup' }
$defines = ($parts | ForEach-Object { '#define HAS_' + $_.ToUpperInvariant() }) -join [Environment]::NewLine
if ($historical) { $defines += [Environment]::NewLine + '#define LEGACY_API' }
function Copy-ProbeSource([string]$File, [string]$Folder) {
    $source = [IO.File]::ReadAllText("$PSScriptRoot/$File.cs")
    [IO.File]::WriteAllText("$project/Assets/$Folder$File.cs", $defines + [Environment]::NewLine + $source)
}
Copy-ProbeSource ClientProbe ''
Copy-ProbeSource ClientProbeBuild 'Editor/'
# The original development SHA predates the cross-package contract.
$cross = 0
if ($Mode -ne 'Migration' -or !$historical) {
    if ('Startup' -in $parts) { $cross++ }
    if ($Combination -in 'Trio','All') { $cross += 2 }
}
if ($cross) {
    New-Item -ItemType Directory -Path "$project/Assets/Tests" | Out-Null
    Copy-ProbeSource ClientIntegrationTests 'Tests/'
    @{
        name='ClientIntegration.Tests'
        references=@($parts | ForEach-Object { "GGFramework.GGClient.$_" })
        includePlatforms=@('Editor')
        optionalUnityReferences=@('TestAssemblies')
    } | ConvertTo-Json | Set-Content "$project/Assets/Tests/ClientIntegration.Tests.asmdef"
}

function Invoke-ProbeProcess([string]$Exe, [string[]]$Arguments, [int]$Seconds = 1200) {
    $quoted = @($Arguments | ForEach-Object { '"' + $_ + '"' })
    $p = Start-Process -FilePath $Exe -ArgumentList $quoted -PassThru -WindowStyle Hidden
    if (!$p.WaitForExit($Seconds * 1000)) { $p.Kill($true); $p.WaitForExit(); throw "Timed out: $quoted" }
    if ($p.ExitCode) { throw "Process exited with $($p.ExitCode): $quoted" }
}

# UPM can write a partial lock before a transient Git failure. Never retry a test or a build.
function Invoke-PackageTests([string[]]$Arguments, [string]$Directory) {
    $testLog = "$Directory/tests.log"
    $projectLock = "$project/Packages/packages-lock.json"
    $originalLock = "$Directory/lock-before.json"
    $networkError = '(?:connection (?:was )?reset|timed? out|could not resolve host|HTTP (?:502|503|504)\b)'
    $upmLog = "$project/Logs/upm.log"
    for ($attempt = 1; $attempt -le 3; $attempt++) {
        $started = [DateTime]::UtcNow
        try {
            Invoke-ProbeProcess $Unity $Arguments
            return
        } catch {
            if ($attempt -eq 3 -or (Test-Path "$Directory/tests.xml") -or !(Test-Path $testLog)) { throw }
            $text = Get-Content -LiteralPath $testLog -Raw
            if ($text -notmatch 'An error occurred while resolving packages') { throw }
            # A failed ls-remote may be reported as "Could not clone" without the Git stderr.
            if ($text -notmatch "Error when executing git command.*$networkError") {
                if ($text -notmatch 'Could not clone' -or !(Test-Path $upmLog) -or
                    (Get-Item $upmLog).LastWriteTimeUtc -lt $started) { throw }
                $details = Get-Content -LiteralPath $upmLog -Raw
                if ($details -notmatch 'Error when executing Git command' -or
                    $details -notmatch "stderr: fatal:.*$networkError") { throw }
            }

            $failure = "$Directory/upm-attempt-$attempt"
            New-Item -ItemType Directory -Path $failure | Out-Null
            Move-Item -LiteralPath $testLog -Destination $failure
            if (Test-Path $upmLog) { Copy-Item -LiteralPath $upmLog -Destination $failure }
            if (Test-Path $projectLock) { Move-Item -LiteralPath $projectLock -Destination $failure }
            if (Test-Path $originalLock) { Copy-Item -LiteralPath $originalLock -Destination $projectLock }
            Write-Warning "Transient UPM Git error. Saved logs in $failure. Retrying package resolution."
            Start-Sleep -Seconds (5 * $attempt)
        }
    }
}

function Test-ProbePhase([string]$Phase, [string]$Previous = '') {
    $dir = "$root/$Phase"
    New-Item -ItemType Directory -Path $dir | Out-Null
    $lock = "$project/Packages/packages-lock.json"
    if ($Previous) {
        if ((Get-FileHash $lock).Hash -ne (Get-FileHash "$root/$Previous/packages-lock.json").Hash) {
            throw 'Previous lock was not preserved'
        }
        Copy-Item $lock "$dir/lock-before.json"
    }
    $releaseName = if ($Phase -in 'Before','Rollback') { $baseline } else { $target }
    $release = $releases[$releaseName]
    $byCommit = $Mode -eq 'Candidate' -or $releaseName -eq 'Development'
    $sha = if ($Mode -eq 'Candidate') { $Revision } else { $release.Sha }
    $deps = @{
        ($prefix+'core')=$coreUrl
        'com.unity.test-framework'='1.6.0'
        'com.unity.modules.unitywebrequest'='1.0.0'
        'com.unity.modules.unitywebrequestwww'='1.0.0'
        'com.unity.modules.unitywebrequesttexture'='1.0.0'
    }
    $expected = @{ ($prefix+'core')='7bb636fafc54521676da4e7ac08a7d98e4ad9876' }
    $versions = @{ ($prefix+'core')='0.4.0-preview.3' }
    $assemblies = @{}
    if ($cross) { $assemblies['ClientIntegration.Tests.dll'] = $cross }
    $testables = @()
    foreach ($part in $parts) {
        $slug = $part.ToLowerInvariant()
        $id = $prefix + 'ggclient.' + $slug
        $testables += $id
        if ($part -eq 'Startup') {
            $expected[$id] = '74628d0aa0b03358f5da8c00f579762f3ce4746e'
            $versions[$id] = '0.1.0-preview.2'
            $pin = "v$($versions[$id])"
            $count = 12
        } else {
            $expected[$id] = $sha
            $versions[$id] = if ($part -eq 'Runtime') { $release.Runtime } else { $release.Extensions }
            $pin = if ($byCommit) { $sha } else { "$slug-v$($versions[$id])" }
            $count = $release.Counts[$part]
        }
        $assemblies["GGFramework.GGClient.$part.Tests.dll"] = $count
        $deps[$id] = "$clientUrl$part#$pin"
    }
    @{dependencies=$deps; testables=$testables} | ConvertTo-Json -Depth 4 | Set-Content "$project/Packages/manifest.json"
    Copy-Item "$project/Packages/manifest.json" $dir
    $common = @('-batchmode','-nographics','-job-worker-count','2','-projectPath',$project)
    Invoke-PackageTests -Directory $dir -Arguments ($common + @('-runTests','-testPlatform','EditMode','-testResults',"$dir/tests.xml",'-logFile',"$dir/tests.log"))
    $xml = [xml](Get-Content "$dir/tests.xml" -Raw)
    $run = $xml.'test-run'
    $expectedTests = ($assemblies.Values | Measure-Object -Sum).Sum
    if ($run.result -ne 'Passed' -or [int]$run.passed -ne $expectedTests -or [int]$run.total -ne $expectedTests) {
        throw "Wrong test totals: $($run.passed)/$($run.total), expected $expectedTests"
    }
    foreach ($asm in $assemblies.Keys) {
        $suite = $xml.SelectSingleNode("//test-suite[@type='Assembly' and @name='$asm']")
        if (!$suite -or [int]$suite.passed -ne $assemblies[$asm]) { throw "Incorrect test count for $asm" }
    }
    $resolved = (Get-Content $lock -Raw | ConvertFrom-Json).dependencies
    $found = @($resolved.PSObject.Properties.Name | Where-Object { $_.StartsWith($prefix) })
    if (Compare-Object @($expected.Keys) $found) { throw 'Unexpected GGFramework package set' }
    foreach ($id in $expected.Keys) {
        $entry = $resolved.$id
        if ($entry.source -ne 'git' -or $entry.depth -ne 0 -or $entry.hash -cne $expected[$id] -or $entry.version -cne $deps[$id]) {
            throw "Wrong UPM resolution for $id"
        }
    }
    if ($Phase -eq 'Rollback') {
        $before = (Get-Content "$root/Before/packages-lock.json" -Raw | ConvertFrom-Json).dependencies
        foreach ($id in $expected.Keys) {
            if ($before.$id.hash -cne $resolved.$id.hash -or $before.$id.version -cne $resolved.$id.version) {
                throw "Rollback differs from initial resolution for $id"
            }
        }
    }
    Copy-Item $lock $dir
    Invoke-ProbeProcess $Unity ($common + @('-quit','-executeMethod','ClientProbeBuild.Run','--out',$dir,'-logFile',"$dir/build.log"))
    if ((Get-FileHash $lock).Hash -ne (Get-FileHash "$dir/packages-lock.json").Hash) { throw 'Lock changed during build' }
    $registered = @($versions.Keys | ForEach-Object { "$_ $($versions[$_]) Git" })
    if (Compare-Object $registered (Get-Content "$dir/packages.txt")) { throw 'Installed package versions do not match' }
    if (!(Test-Path "$dir/Player/MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll")) { throw 'Expected x64 Mono Player' }
    Invoke-ProbeProcess "$dir/Player/ClientProbe.exe" @('-batchmode','-nographics','--report',"$dir/player.txt",'-logFile',"$dir/player.log") 120
    $checks = 6 + 3 * ($parts.Count - 1)
    $editor = @(Get-Content "$dir/editor.txt")
    $player = @(Get-Content "$dir/player.txt")
    if ($editor.Count -ne $checks -or $player.Count -ne $checks -or ($editor -join '|') -cne ($player -join '|') -or
        ($editor -notmatch '^PASS ') -or @($editor | Sort-Object -Unique).Count -ne $checks) { throw 'Probe mismatch' }
    $summary = [ordered]@{
        combination=$Combination; mode=$Mode; phase=$Phase; unity=$editorVersion
        versions=$versions; hashes=$expected; assemblies=$assemblies
        resolutionRetries=@(Get-ChildItem -LiteralPath $dir -Directory -Filter 'upm-attempt-*').Count
        tests=[int]$run.passed; editor=$editor.Count; windows=$player.Count
    }
    $summary | ConvertTo-Json -Depth 4 | Set-Content "$dir/result.json"
    "$Combination $Phase passed: tests=$expectedTests editor=$checks windows=$checks"
}
if ($Mode -eq 'Migration') {
    Test-ProbePhase Before
    Test-ProbePhase Tags Before
    Test-ProbePhase Rollback Tags
} else { Test-ProbePhase $Mode }
