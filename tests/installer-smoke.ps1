$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$installer = Join-Path $root 'installer\install.ps1'
$temp = Join-Path ([IO.Path]::GetTempPath()) ('zeroide-installer-' + [Guid]::NewGuid().ToString('N'))
$oldLocal = $env:LOCALAPPDATA
$oldRoaming = $env:APPDATA
$count = 0
function Check($ok, $name) { if (-not $ok) { throw "FAIL: $name" }; $script:count++; Write-Host "PASS: $name" }
try {
    $errors = $null
    $ast = [System.Management.Automation.Language.Parser]::ParseFile($installer, [ref]$null, [ref]$errors)
    Check ($errors.Count -eq 0) 'PowerShell installer parses'
    $source = [IO.File]::ReadAllText($installer)
    $writes = $ast.FindAll({param($node) $node -is [System.Management.Automation.Language.CommandAst] -and $node.GetCommandName() -in @('Write-Host','Write-Output','Write-Warning','Write-Error')}, $true)
    Check (-not @($writes | Where-Object {$_.Extent.Text -match '\$(token|controlSecret)\b'}).Count) 'installer output never interpolates token or control secret'
    Check ($source.Contains("'tools\Configure-Connection.ps1'") -and $source.Contains("'docs\AGENT_CONNECTIONS.md'")) 'connection instructions and helper included'
    $workflow=[IO.File]::ReadAllText((Join-Path $root '.github\workflows\release.yml'))
    $manifest=[IO.File]::ReadAllText((Join-Path $root 'agent-manifest.json'))|ConvertFrom-Json
    foreach($helper in @('Onboarding.Common.ps1','Onboarding.Ngrok.ps1','Test-LocalMcp.ps1','Setup-Ngrok.ps1')){
        Check ($source.Contains("'tools\"+$helper+"'") -and $source.Contains("'"+$helper+"'")) ($helper+' required and copied by installer')
        Check ($workflow.Contains('tools/'+$helper) -and ('tools/'+$helper) -in $manifest.artifacts) ($helper+' staged by release and declared in manifest')
    }
    Check ($manifest.pathQuestion -eq 'before-install' -and $manifest.onboarding.localCheck -eq 'tools/Test-LocalMcp.ps1') 'manifest chooses client before installation and uses ready-made check'
    Check ($workflow.Contains('& ./tests/onboarding-helpers.ps1')) 'release CI gates onboarding helper tests'
    Check ($source.Contains('if ($SshTarget -ne')) 'SSH setup optional for local install'
    New-Item -ItemType Directory -Force (Join-Path $temp 'ZeroIDE-MCP') | Out-Null
    $sentinel = Join-Path $temp 'ZeroIDE-MCP\keep.txt'
    [IO.File]::WriteAllText($sentinel, 'unchanged')
    # A finished installation is marked by tray-config.json (written last); a folder without it is resumed, not refused.
    [IO.File]::WriteAllText((Join-Path $temp 'ZeroIDE-MCP\tray-config.json'), '{}')
    $env:LOCALAPPDATA = $temp
    $refused = $false
    try { & $installer } catch { $refused = $_.Exception.Message -like '*ZeroIDE-MCP already exists*' }
    Check $refused 'existing install is refused before mutation'
    Check ([IO.File]::ReadAllText($sentinel) -eq 'unchanged') 'existing install remains untouched'
    Remove-Item (Join-Path $temp 'ZeroIDE-MCP') -Recurse -Force
    New-Item -ItemType Directory -Force (Join-Path $temp 'AgentPower') | Out-Null
    $legacySentinel = Join-Path $temp 'AgentPower\keep.txt'
    [IO.File]::WriteAllText($legacySentinel, 'unchanged')
    $refused = $false
    try { & $installer } catch { $refused = $_.Exception.Message -like '*earlier installation*' }
    Check $refused 'earlier AgentPower install is refused before mutation'
    Check (([IO.File]::ReadAllText($legacySentinel) -eq 'unchanged') -and -not (Test-Path (Join-Path $temp 'ZeroIDE-MCP'))) 'earlier install untouched and nothing new created'
    Remove-Item (Join-Path $temp 'AgentPower') -Recurse -Force
    $broken = Join-Path $temp 'broken\installer'
    New-Item -ItemType Directory -Force $broken | Out-Null
    Copy-Item $installer (Join-Path $broken 'install.ps1')
    $refused = $false
    try { & (Join-Path $broken 'install.ps1') } catch { $refused = $_.Exception.Message -like '*Incomplete release package*' }
    Check $refused 'incomplete package refused before installing'
    Check (-not (Test-Path (Join-Path $temp 'ZeroIDE-MCP'))) 'incomplete package leaves no partial installation'

    # From here on the installer really runs: every time into a folder of its own under $temp, from a stand-in package.
    # The package holds this repository's helper scripts and documents, a placeholder instead of the app and server
    # dependencies that look bundled; a placeholder node.exe is already in place. Nothing is downloaded or started.
    $package = Join-Path $temp 'package'
    New-Item -ItemType Directory -Force (Join-Path $package 'installer'), (Join-Path $package 'tools'), (Join-Path $package 'docs'), (Join-Path $package 'server\node_modules\@modelcontextprotocol\sdk') | Out-Null
    [IO.File]::Copy($installer, (Join-Path $package 'installer\install.ps1'))
    foreach ($script in [IO.Directory]::GetFiles((Join-Path $root 'tools'), '*.ps1')) { [IO.File]::Copy($script, (Join-Path $package ('tools\' + [IO.Path]::GetFileName($script)))) }
    foreach ($rel in @('docs\AGENT_CONNECTIONS.md', 'AGENT_INSTALL.md', 'agent-manifest.json', 'server\server.mjs', 'server\risk-rules.json')) { [IO.File]::Copy((Join-Path $root $rel), (Join-Path $package $rel)) }
    [IO.File]::WriteAllText((Join-Path $package 'ZeroIDE-MCP.exe'), 'placeholder, never started')
    [IO.File]::WriteAllText((Join-Path $package 'server\node_modules\@modelcontextprotocol\sdk\package.json'), '{}')
    $packageInstaller = Join-Path $package 'installer\install.ps1'
    function New-InstallFolder([string]$name) {
        $dir = Join-Path $temp $name
        New-Item -ItemType Directory -Force (Join-Path $dir 'runtime') | Out-Null
        [IO.File]::WriteAllText((Join-Path $dir 'runtime\node.exe'), 'placeholder, never started')
        return $dir
    }
    function Read-TrayConfig([string]$dir) { [IO.File]::ReadAllText((Join-Path $dir 'tray-config.json')) | ConvertFrom-Json }
    function Test-Setting($config, [string]$name) { [bool]$config.PSObject.Properties[$name] }

    # -UsageStats: the answer to the "Send anonymous usage statistics" checkbox of the setup wizard (docs\USAGE_STATS.md).
    $bad = New-InstallFolder 'stats-bad'
    $refused = $false
    try { & $packageInstaller -InstallDir $bad -UsageStats maybe *> $null } catch { $refused = $true }
    Check ($refused -and -not (Test-Path (Join-Path $bad 'tray-config.json')) -and -not (Test-Path (Join-Path $bad 'server'))) '-UsageStats takes only on or off: anything else is refused before installing'

    $unasked = New-InstallFolder 'stats-unasked'
    & $packageInstaller -InstallDir $unasked *> $null
    $config = Read-TrayConfig $unasked
    Check ((Test-Path (Join-Path $unasked 'ZeroIDE-MCP.exe')) -and (Test-Path (Join-Path $unasked 'server\config.env')) -and $config.Port -eq 39011) 'the stand-in package installs into a temp folder without downloading or starting anything'
    Check (-not (Test-Setting $config 'UsageStatsEnabled') -and -not (Test-Setting $config 'UsageStatsNoticeShown')) 'installed without -UsageStats: no answer is recorded, so the app tells the owner before it sends anything'
    Check ($config.FreshInstall -eq $true) 'a new installation is marked as new, so the app lights no "new" dots for an owner who has just installed'

    $no = New-InstallFolder 'stats-off'
    & $packageInstaller -InstallDir $no -UsageStats off *> $null
    $config = Read-TrayConfig $no
    Check ($config.UsageStatsEnabled -eq $false -and $config.UsageStatsNoticeShown -eq $true) '-UsageStats off: the cleared checkbox is recorded, statistics stay off'

    $yes = New-InstallFolder 'stats-on'
    & $packageInstaller -InstallDir $yes -UsageStats on *> $null
    $config = Read-TrayConfig $yes
    Check ($config.UsageStatsEnabled -eq $true -and $config.UsageStatsNoticeShown -eq $true) '-UsageStats on: the ticked checkbox is recorded, no further notice is needed'

    $before = [IO.File]::ReadAllText((Join-Path $no 'tray-config.json'))
    $said = (& $packageInstaller -InstallDir $no -Update -UsageStats on *>&1 | Out-String)
    Check (([IO.File]::ReadAllText((Join-Path $no 'tray-config.json')) -eq $before) -and $said.Contains('fresh installation only')) 'an update keeps the earlier answer whatever -UsageStats says, and the installer says so'

    # A migration from the old name goes to the default place, so LOCALAPPDATA and APPDATA both point into $temp:
    # the moved files and the Start Menu shortcut stay there.
    $env:APPDATA = Join-Path $temp 'roaming'
    $programs = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'
    New-Item -ItemType Directory -Force $programs | Out-Null
    $oldHome = Join-Path $temp 'AgentPower'
    New-Item -ItemType Directory -Force $oldHome | Out-Null
    [IO.File]::WriteAllText((Join-Path $oldHome 'tray-config.json'), '{"Port":39011,"ProjectDir":""}')
    $born = New-Object DateTime 2025, 5, 6, 7, 8, 9, ([DateTimeKind]::Utc)
    [IO.Directory]::SetCreationTimeUtc($oldHome, $born)
    $newHome = New-InstallFolder 'ZeroIDE-MCP'
    & $packageInstaller -MigrateFrom $oldHome *> $null
    $config = Read-TrayConfig $newHome
    Check (-not (Test-Path $oldHome) -and (Test-Path (Join-Path $programs 'ZeroIDE MCP.lnk')) -and $config.SetupCompleted -eq $true -and $config.Port -eq 39011) 'a migration from the old name stays inside the temp folder: settings moved, old folder gone, shortcut in the redirected Start Menu'
    Check ([Math]::Abs(([IO.Directory]::GetCreationTimeUtc($newHome) - $born).TotalSeconds) -lt 2) 'a migrated installation keeps its install date: the new folder takes over the creation date of the old one'
    Check (-not (Test-Setting $config 'UsageStatsNoticeShown')) 'a migrated installation was never asked about statistics: the app tells the owner before it sends anything'
    Check (-not (Test-Setting $config 'FreshInstall')) 'a migrated installation is not marked as new: it gets the "new" dots of the version it moved to'

    Write-Host ('TOTAL INSTALLER: ' + $count + ' passed; nothing was installed outside the temp folder')
} finally {
    $env:LOCALAPPDATA = $oldLocal
    $env:APPDATA = $oldRoaming
    if (Test-Path $temp) { Remove-Item $temp -Recurse -Force }
}
