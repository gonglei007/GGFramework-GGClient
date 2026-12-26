#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Unity,
    [Parameter(Mandatory)][string]$Output,
    [Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{40}$')][string]$Revision,
    [ValidateSet('Candidate','Tags','Migration','RuntimeRelease')][string]$Mode = 'Candidate',
    [ValidateSet('Runtime','Flow','Recovery','Trio','StartupRuntime','All')][string]$Combination = 'All'
)
$ErrorActionPreference = 'Stop'
$Unity = (Resolve-Path -LiteralPath $Unity).Path
if ($Mode -eq 'RuntimeRelease' -and $Combination -ne 'Runtime') { throw 'RuntimeRelease requires Runtime' }
$editorVersion = '6000.7.0f1'
if ($Mode -in 'Candidate','RuntimeRelease' -and $Combination -eq 'Runtime' -and (Get-Item $Unity).VersionInfo.ProductVersion.StartsWith('6000.3.13f1')) {
    $editorVersion = '6000.3.13f1'
}
if (!(Get-Item $Unity).VersionInfo.ProductVersion.StartsWith($editorVersion)) { throw "Expected Unity $editorVersion" }
if ($Mode -eq 'Migration' -and $Combination -ne 'All') { throw 'Migration uses All' }
$root = [IO.Path]::GetFullPath((Join-Path $Output "$Mode-$Combination"))
if (Test-Path $root) { throw "Use a fresh output folder: $root" }
$project = "$root/Host"
New-Item -ItemType Directory -Path "$project/Assets/Editor","$project/Packages","$project/ProjectSettings" -Force | Out-Null
"m_EditorVersion: $editorVersion" | Set-Content "$project/ProjectSettings/ProjectVersion.txt"
$prefix = 'com.gonglei.ggframework.'
$clientUrl = 'https://github.com/gonglei007/GGFramework-GGClient.git?path=/Client'
$coreUrl = 'https://github.com/gonglei007/GGFramework-Core.git#v0.4.0-preview.3'
$oldSha = '38de9aae6c758f72dc243c2dc6d501c01f3a95d4'
$parts = @('Runtime')
if ($Combination -in 'Flow','Trio','All') { $parts += 'Flow' }
if ($Combination -in 'Recovery','Trio','All') { $parts += 'Recovery' }
if ($Combination -in 'StartupRuntime','All') { $parts += 'Startup' }
$defines = ($parts | ForEach-Object { '#define HAS_' + $_.ToUpperInvariant() }) -join [Environment]::NewLine
function Copy-ProbeSource([string]$File, [string]$Folder) {
    $source = [IO.File]::ReadAllText("$PSScriptRoot/$File.cs")
    [IO.File]::WriteAllText("$project/Assets/$Folder$File.cs", $defines + [Environment]::NewLine + $source)
}
Copy-ProbeSource ClientProbe ''
Copy-ProbeSource ClientProbeBuild 'Editor/'
# Migration keeps identical consumer sources even on the older SHA. Run the tests shipped at each revision.
$cross = 0
if ($Mode -ne 'Migration') {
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
    $legacy = $Phase -in 'Before','Rollback'
    $counts = if ($legacy) { @{Runtime=7;Flow=3;Recovery=4;Startup=12} }
              else { @{Runtime=9;Flow=7;Recovery=9;Startup=12} }
    $deps = @{
        ($prefix+'core')=$coreUrl
        'com.unity.test-framework'='1.6.0'
        'com.unity.modules.unitywebrequest'='1.0.0'
        'com.unity.modules.unitywebrequestwww'='1.0.0'
        'com.unity.modules.unitywebrequesttexture'='1.0.0'
    }
    $expected = @{ ($prefix+'core')='7bb636fafc54521676da4e7ac08a7d98e4ad9876' }
    if ($Phase -in 'Candidate','RuntimeRelease') { $counts.Runtime = 16; $counts.Flow = if ($Phase -eq 'Candidate') { 9 } else { 8 }; $counts.Recovery = 10 }
    $versions = @{ ($prefix+'core')='0.4.0-preview.3' }
    $assemblies = @{}
    if ($cross) { $assemblies['ClientIntegration.Tests.dll'] = $cross }
    $testables = @()
    foreach ($part in $parts) {
        $slug = $part.ToLowerInvariant()
        $id = $prefix + 'ggclient.' + $slug
        $testables += $id
        $assemblies["GGFramework.GGClient.$part.Tests.dll"] = $counts[$part]
        $versions[$id] = if ($Phase -in 'Candidate','RuntimeRelease' ) {
            if ($Phase -eq 'RuntimeRelease') { '0.1.2' } elseif ($part -eq 'Runtime') { '0.1.3' } elseif ($part -eq 'Startup') { '0.1.0-preview.2' } else { '0.1.0-preview.3' }
        } else { '0.1.0-preview.1' }
        $expected[$id] = if ($legacy) { $oldSha } else { $Revision }
        $pin = if ($part -eq 'Startup') {
            $expected[$id] = '74628d0aa0b03358f5da8c00f579762f3ce4746e'
            $versions[$id] = '0.1.0-preview.2'
            'v0.1.0-preview.2'
        } elseif ($Phase -eq 'RuntimeRelease') { 'runtime-v0.1.2' }
        elseif ($Phase -eq 'Tags') { "$slug-v0.1.0-preview.1" }
        else { $expected[$id] }
        $deps[$id] = "$clientUrl$part#$pin"
    }
    @{dependencies=$deps; testables=$testables} | ConvertTo-Json -Depth 4 | Set-Content "$project/Packages/manifest.json"
    Copy-Item "$project/Packages/manifest.json" $dir
    $common = @('-batchmode','-nographics','-job-worker-count','2','-projectPath',$project)
    Invoke-ProbeProcess $Unity ($common + @('-runTests','-testPlatform','EditMode','-testResults',"$dir/tests.xml",'-logFile',"$dir/tests.log"))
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
    $summary = [ordered]@{combination=$Combination;phase=$Phase;hashes=$expected;tests=$expectedTests;editor=$checks;windows=$checks}
    $summary | ConvertTo-Json -Depth 4 | Set-Content "$dir/result.json"
    "$Combination $Phase passed: tests=$expectedTests editor=$checks windows=$checks"
}
if ($Mode -eq 'Migration') {
    Test-ProbePhase Before
    Test-ProbePhase Tags Before
    Test-ProbePhase Rollback Tags
} else { Test-ProbePhase $Mode }
