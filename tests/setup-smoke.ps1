# ZeroIDE-MCP-Setup.exe from the outside: the real setup program with a small stand-in package behind it.
# The stand-in ZeroIDE-MCP.exe writes down how it was started and exits, so no window opens and nothing is installed.
# ZEROIDE_INSTALL_ROOT points the setup program at a temp folder: the real %LOCALAPPDATA% is never touched.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$temp = Join-Path ([IO.Path]::GetTempPath()) ('zeroide-setup-' + [Guid]::NewGuid().ToString('N'))
$oldRoot = $env:ZEROIDE_INSTALL_ROOT
$oldReport = $env:SETUP_SMOKE_REPORT
$count = 0
function Check($ok, $name) { if (-not $ok) { throw "FAIL: $name" }; $script:count++; Write-Host "PASS: $name" }

# Starts a windowed program and waits for it; a plain "& exe" would not wait.
function Run([string]$exe, [string]$arguments = '') {
    $info = New-Object Diagnostics.ProcessStartInfo $exe, $arguments
    $info.UseShellExecute = $false
    $process = [Diagnostics.Process]::Start($info)
    if (-not $process.WaitForExit(60000)) { $process.Kill(); throw "$exe $arguments did not finish in a minute" }
    return $process.ExitCode
}
function Hashes([string]$folder) {
    $base = (Get-Item -LiteralPath $folder).FullName.TrimEnd('\') + '\'
    @(Get-ChildItem -LiteralPath $folder -Recurse -File -Force | ForEach-Object { $_.FullName.Substring($base.Length) + ' ' + (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash } | Sort-Object)
}
# Temp folders often come in the short 8.3 form (RUNNER~1); programs report the long one.
Add-Type -Namespace SetupSmoke -Name Native -MemberDefinition '[DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern int GetLongPathName(string path, System.Text.StringBuilder longPath, int size);'
function Long([string]$path) { $text = New-Object Text.StringBuilder 1024; if ([SetupSmoke.Native]::GetLongPathName($path, $text, 1024) -gt 0) { $text.ToString().TrimEnd('\') } else { $path.TrimEnd('\') } }

try {
    New-Item -ItemType Directory -Force $temp | Out-Null

    # The stand-in package: one top folder, as in the release zip.
    $package = Join-Path $temp 'pack\zeroide-mcp'
    New-Item -ItemType Directory -Force (Join-Path $package 'installer'), (Join-Path $package 'server\node_modules\@modelcontextprotocol\sdk'), (Join-Path $package 'docs') | Out-Null
    [IO.File]::Copy((Join-Path $root 'installer\install.ps1'), (Join-Path $package 'installer\install.ps1'))
    [IO.File]::Copy((Join-Path $root 'AGENT_INSTALL.md'), (Join-Path $package 'AGENT_INSTALL.md'))
    [IO.File]::Copy((Join-Path $root 'server\server.mjs'), (Join-Path $package 'server\server.mjs'))
    [IO.File]::Copy((Join-Path $root 'server\risk-rules.json'), (Join-Path $package 'server\risk-rules.json'))
    [IO.File]::WriteAllText((Join-Path $package 'server\node_modules\@modelcontextprotocol\sdk\package.json'), '{}')
    [IO.File]::WriteAllText((Join-Path $package 'docs\two words.txt'), 'a name with a space')
    [IO.File]::WriteAllBytes((Join-Path $package 'docs\empty.txt'), @())
    $standIn = Join-Path $temp 'standin.cs'
    [IO.File]::WriteAllText($standIn, @'
using System;
using System.IO;
static class StandIn
{
    static int Main(string[] args)
    {
        string here = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        string report = Environment.GetEnvironmentVariable("SETUP_SMOKE_REPORT");
        if (!string.IsNullOrEmpty(report))
            File.WriteAllLines(report, new[] {
                "exe=" + System.Reflection.Assembly.GetExecutingAssembly().Location,
                "cwd=" + Environment.CurrentDirectory,
                "args=" + string.Join("|", args),
                "installer=" + File.Exists(Path.Combine(here, "installer", "install.ps1")),
                "marker=" + File.Exists(Path.Combine(here, ".zeroide-setup")),
                "stale=" + File.Exists(Path.Combine(here, "stale.txt")) });
        if (Array.IndexOf(args, "--keep") >= 0) File.WriteAllText(Path.Combine(here, ".keep"), "");
        int exit = Array.IndexOf(args, "--exit");
        return exit >= 0 ? int.Parse(args[exit + 1]) : 0;
    }
}
'@)
    $csc = @((Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'), (Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe')) | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $csc) { throw 'The .NET Framework compiler (csc.exe) was not found' }
    & $csc /nologo /target:winexe ("/out:" + (Join-Path $package 'ZeroIDE-MCP.exe')) $standIn | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'The stand-in app does not compile' }
    $zip = Join-Path $temp 'zeroide-mcp.zip'
    Compress-Archive -Path $package -DestinationPath $zip

    # The setup file is built the way the release builds it.
    $setup = Join-Path $temp 'ZeroIDE-MCP-Setup.exe'
    & (Join-Path $root 'setup\build-setup.ps1') -Package $zip -Out $setup | Out-Null
    $programFile = Join-Path $root 'setup\build\ZeroIDE-MCP-Setup.exe'
    $built = @(Get-ChildItem (Join-Path $root 'setup\build') -File)
    Check ($built.Count -eq 1 -and $built[0].Length -lt 1MB) 'the setup program is one small file: no .config, no libraries next to it'
    $version = [regex]::Match([IO.File]::ReadAllText((Join-Path $root 'tray\ZeroIDE-MCP.csproj')), '<Version>([^<]+)</Version>').Groups[1].Value
    $info = (Get-Item $programFile).VersionInfo
    Check ($version -and $info.ProductVersion.StartsWith($version) -and $info.FileDescription -eq 'ZeroIDE MCP Setup') 'the setup program carries the version of the app'
    $program = [IO.File]::ReadAllBytes($programFile)
    Check ([Text.Encoding]::ASCII.GetString($program).Contains('requestedExecutionLevel level="asInvoker"')) 'the setup program asks for no administrator rights, whatever its file name suggests'
    $whole = [IO.File]::ReadAllBytes($setup)
    $zipBytes = [IO.File]::ReadAllBytes($zip)
    $tail = New-Object byte[] $zipBytes.Length
    [Array]::Copy($whole, $whole.Length - $zipBytes.Length, $tail, 0, $zipBytes.Length)
    Check ($whole.Length -eq $program.Length + 60 + $zipBytes.Length -and [Linq.Enumerable]::SequenceEqual([byte[]]$tail, [byte[]]$zipBytes)) 'the release zip sits behind the program byte for byte'
    $sum = [IO.File]::ReadAllText($setup + '.sha256')
    Check ($sum -eq ((Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash.ToLowerInvariant() + "  ZeroIDE-MCP-Setup.exe`r`n")) 'a checksum file for the whole setup file is written next to it'
    $refused = $false
    try { & (Join-Path $root 'setup\build-setup.ps1') -Program $setup -Package $zip -Out (Join-Path $temp 'twice.exe') | Out-Null } catch { $refused = $_.Exception.Message -like '*already has data*' }
    Check ($refused -and -not (Test-Path (Join-Path $temp 'twice.exe'))) 'a package is never attached to a file that already carries one'

    # /extract: the package and nothing else.
    $extracted = Join-Path $temp 'extracted'
    Check ((Run $setup ('/extract "' + $extracted + '"')) -eq 0 -and -not (Compare-Object (Hashes $package) (Hashes $extracted))) '/extract unpacks exactly the package, without the outer folder of the zip'
    $before = Hashes $extracted
    Check ((Run $setup ('/extract "' + $extracted + '"')) -eq 4 -and -not (Compare-Object $before (Hashes $extracted))) '/extract never unpacks into a folder that already holds something'
    Check ((Run $programFile ('/extract "' + (Join-Path $temp 'bare') + '"')) -eq 2 -and -not (Test-Path (Join-Path $temp 'bare'))) 'the program without a package says so (exit code 2) and creates nothing'
    $damaged = Join-Path $temp 'damaged.exe'
    $bytes = [byte[]]$whole.Clone(); $at = $program.Length + 60 + [int]($zipBytes.Length / 2); $bytes[$at] = $bytes[$at] -bxor 0x55
    [IO.File]::WriteAllBytes($damaged, $bytes)
    Check ((Run $damaged ('/extract "' + (Join-Path $temp 'from-damaged') + '"')) -eq 3 -and -not (Test-Path (Join-Path $temp 'from-damaged'))) 'a damaged package is refused by its checksum (exit code 3) before anything is unpacked'
    $short = Join-Path $temp 'short.exe'
    $cut = New-Object byte[] ($whole.Length - 1000); [Array]::Copy($whole, $cut, $cut.Length)
    [IO.File]::WriteAllBytes($short, $cut)
    Check ((Run $short ('/extract "' + (Join-Path $temp 'from-short') + '"')) -eq 2 -and -not (Test-Path (Join-Path $temp 'from-short'))) 'a download that was cut short is refused (exit code 2)'
    Check ((Run $setup '/extract') -eq 64) '/extract without a folder is a usage error (exit code 64)'

    # The ordinary start: unpack next to the installation folder, start the wizard, clean up when it closes.
    $local = Join-Path $temp 'local root'
    New-Item -ItemType Directory -Force $local | Out-Null
    $setupDir = Join-Path $local 'ZeroIDE-Setup'
    $report = Join-Path $temp 'report.txt'
    $env:ZEROIDE_INSTALL_ROOT = $local
    $env:SETUP_SMOKE_REPORT = $report
    function Started { $map = @{}; if (Test-Path $report) { foreach ($line in [IO.File]::ReadAllLines($report)) { $i = $line.IndexOf('='); $map[$line.Substring(0, $i)] = $line.Substring($i + 1) }; [IO.File]::Delete($report) }; return $map }

    $code = Run $setup '--lang ru /quiet --step install "two words"'
    $seen = Started
    Check ($code -eq 0 -and $seen.exe -and (Split-Path $seen.exe -Leaf) -eq 'ZeroIDE-MCP.exe' -and (Split-Path (Split-Path $seen.exe) -Leaf) -eq 'ZeroIDE-Setup' -and (Long (Split-Path (Split-Path $seen.exe))) -eq (Long $local)) 'the wizard is started from ZeroIDE-Setup next to the installation folder'
    Check ((Split-Path $seen.cwd -Leaf) -eq 'ZeroIDE-Setup' -and $seen.installer -eq 'True' -and $seen.marker -eq 'True') 'the wizard finds the unpacked package around it'
    Check ($seen.args -eq '--lang|ru|--step|install|two words') 'switches go on to the wizard unchanged; /quiet stays with the setup program'
    Check (-not (Test-Path $setupDir) -and -not (Test-Path ($setupDir + '.old'))) 'when the wizard closes, the unpacked package is removed'
    Check ((Run $setup '--exit 7') -eq 7 -and (Started).args -eq '--exit|7' -and -not (Test-Path $setupDir)) 'the exit code of the wizard is the exit code of the setup file'

    Check ((Run $setup '--keep') -eq 0 -and (Test-Path (Join-Path $setupDir '.keep')) -and (Test-Path (Join-Path $setupDir 'AGENT_INSTALL.md'))) 'a package handed to an agent stays where it is'
    $null = Started
    [IO.File]::WriteAllText((Join-Path $setupDir 'stale.txt'), 'from an earlier start')
    Check ((Run $setup) -eq 0 -and (Started).stale -eq 'False' -and -not (Test-Path $setupDir)) 'the next start replaces a package left from an earlier one'

    New-Item -ItemType Directory -Force $setupDir | Out-Null
    [IO.File]::WriteAllText((Join-Path $setupDir 'mine.txt'), 'not made by the setup program')
    Check ((Run $setup '/quiet') -eq 4 -and [IO.File]::ReadAllText((Join-Path $setupDir 'mine.txt')) -eq 'not made by the setup program' -and @(Get-ChildItem $setupDir -Force).Count -eq 1 -and -not (Test-Path $report)) 'a folder somebody else made is never touched: the setup stops (exit code 4)'
    [IO.Directory]::Delete($setupDir, $true)

    Check ((Run $damaged '/quiet') -eq 3 -and -not (Test-Path $setupDir) -and -not (Test-Path $report)) 'a damaged setup file unpacks nothing and starts nothing'

    $wizardOpen = New-Object Threading.Mutex($false, 'ZeroIDE-MCP.Setup')
    try { $code = Run $setup '/quiet' } finally { $wizardOpen.Dispose() }
    Check ($code -eq 0 -and -not (Test-Path $setupDir) -and -not (Test-Path $report)) 'while a setup wizard is open, a second start does nothing'

    Write-Host "TOTAL SETUP: $count passed; nothing was unpacked outside the temp folder"
} finally {
    $env:ZEROIDE_INSTALL_ROOT = $oldRoot
    $env:SETUP_SMOKE_REPORT = $oldReport
    if ([IO.Directory]::Exists($temp)) { try { [IO.Directory]::Delete($temp, $true) } catch { Write-Host "Could not remove $temp" } }
}
