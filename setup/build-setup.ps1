# Builds ZeroIDE-MCP-Setup.exe: the small setup program (setup\Program.cs) with the release package attached behind it.
#
#   .\setup\build-setup.ps1 -Package .\zeroide-mcp.zip -Out .\ZeroIDE-MCP-Setup.exe
#
# The package is attached byte for byte, so the SHA-256 the setup program checks before unpacking is the one
# published in zeroide-mcp.zip.sha256. Next to the result the script writes <Out>.sha256 for the whole file.
# Requires the .NET SDK (see docs/BUILDING.md). -Program takes an already built setup program instead of building it.
param(
    [Parameter(Mandatory = $true)][string]$Package,
    [Parameter(Mandatory = $true)][string]$Out,
    [string]$Program = ""
)
$ErrorActionPreference = "Stop"

function Resolve-Full([string]$path) { $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($path) }

if (-not $Program) {
    $build = Join-Path $PSScriptRoot "build"
    dotnet build (Join-Path $PSScriptRoot "ZeroIDE-MCP-Setup.csproj") -c Release -o $build -nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "dotnet build failed: $LASTEXITCODE" }
    $Program = Join-Path $build "ZeroIDE-MCP-Setup.exe"
}
$programPath = Resolve-Full $Program
$packagePath = Resolve-Full $Package
$outPath = Resolve-Full $Out
if (-not [IO.File]::Exists($programPath)) { throw "Setup program not found: $programPath" }
if (-not [IO.File]::Exists($packagePath)) { throw "Package not found: $packagePath" }

# The setup program looks for the package right after its own last section. Make sure nothing sits there yet.
$programBytes = [IO.File]::ReadAllBytes($programPath)
$pe = [BitConverter]::ToInt32($programBytes, 0x3C)
if ([BitConverter]::ToUInt32($programBytes, $pe) -ne 0x00004550) { throw "Not an executable: $programPath" }
$sections = [BitConverter]::ToUInt16($programBytes, $pe + 6)
$table = $pe + 24 + [BitConverter]::ToUInt16($programBytes, $pe + 20)
$end = [long]0
for ($i = 0; $i -lt $sections; $i++) {
    $size = [long][BitConverter]::ToUInt32($programBytes, $table + $i * 40 + 16)
    $start = [long][BitConverter]::ToUInt32($programBytes, $table + $i * 40 + 20)
    if ($size -gt 0 -and ($start + $size) -gt $end) { $end = $start + $size }
}
if ($end -ne $programBytes.Length) { throw "The setup program already has data after its last section (a package or a signature). Attach the package to a freshly built program and sign the result." }

$sha = [Security.Cryptography.SHA256]::Create()
$packageStream = [IO.File]::OpenRead($packagePath)
try {
    $hash = $sha.ComputeHash($packageStream)
    $packageStream.Position = 0
    $result = [IO.File]::Create($outPath)
    try {
        $result.Write($programBytes, 0, $programBytes.Length)
        # The same layout as AttachedPackage in Program.cs: mark, format, length, SHA-256, then the zip.
        $mark = [Text.Encoding]::ASCII.GetBytes("ZEROIDE-SETUP-1`n")
        $result.Write($mark, 0, 16)
        $result.Write([BitConverter]::GetBytes([int]1), 0, 4)
        $result.Write([BitConverter]::GetBytes([long]$packageStream.Length), 0, 8)
        $result.Write($hash, 0, 32)
        $packageStream.CopyTo($result)
    } finally { $result.Dispose() }
    $packageLength = $packageStream.Length
} finally { $packageStream.Dispose(); $sha.Dispose() }

$resultStream = [IO.File]::OpenRead($outPath)
try { $sha = [Security.Cryptography.SHA256]::Create(); $resultHash = -join ($sha.ComputeHash($resultStream) | ForEach-Object { $_.ToString("x2") }) } finally { $resultStream.Dispose(); $sha.Dispose() }
[IO.File]::WriteAllText($outPath + ".sha256", $resultHash + "  " + [IO.Path]::GetFileName($outPath) + "`r`n", [Text.Encoding]::ASCII)

Write-Host ("Built: {0} ({1:N1} MB: program {2:N0} KB + package {3:N1} MB)" -f $outPath, ((Get-Item -LiteralPath $outPath).Length / 1MB), ($programBytes.Length / 1KB), ($packageLength / 1MB))
