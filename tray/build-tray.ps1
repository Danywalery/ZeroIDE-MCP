# Build ZeroIDE-MCP.exe into tray\build\
# Requires the .NET 10 SDK (see docs/BUILDING.md).
$ErrorActionPreference = "Stop"

# True when the exe is marked as compatible with CET (hardware shadow stacks): bit 1 of the extended DLL
# characteristics, which sit in the debug directory entry of type 20.
function Test-CetCompat([string]$Path) {
    $b = [System.IO.File]::ReadAllBytes($Path)
    $pe = [BitConverter]::ToInt32($b, 0x3C)
    $opt = $pe + 24
    $dirs = $opt + 96
    if ([BitConverter]::ToUInt16($b, $opt) -eq 0x20B) { $dirs = $opt + 112 }
    $rva = [BitConverter]::ToUInt32($b, $dirs + 48)
    $size = [BitConverter]::ToUInt32($b, $dirs + 52)
    $sections = [BitConverter]::ToUInt16($b, $pe + 6)
    $first = $opt + [BitConverter]::ToUInt16($b, $pe + 20)
    for ($i = 0; $i -lt $sections; $i++) {
        $s = $first + 40 * $i
        $va = [BitConverter]::ToUInt32($b, $s + 12)
        $len = [Math]::Max([BitConverter]::ToUInt32($b, $s + 8), [BitConverter]::ToUInt32($b, $s + 16))
        if ($rva -lt $va -or $rva -ge $va + $len) { continue }
        $at = [int]($rva - $va + [BitConverter]::ToUInt32($b, $s + 20))
        for ($e = $at; $e -lt $at + $size; $e += 28) {
            if ([BitConverter]::ToUInt32($b, $e + 12) -ne 20) { continue }
            $data = [int][BitConverter]::ToUInt32($b, $e + 24)
            return (([BitConverter]::ToUInt32($b, $data) -band 1) -eq 1)
        }
    }
    return $false
}

Push-Location $PSScriptRoot
try {
    dotnet publish ZeroIDE-MCP.csproj -c Release -o build
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed: $LASTEXITCODE" }
    $exe = Join-Path $PSScriptRoot 'build\ZeroIDE-MCP.exe'
    # Directory.Build.props turns the CET mark off. With it the app does not start on a Windows 10 that lacks the
    # updates of 2023 and later, and a tray app dies there without a word.
    if (Test-CetCompat $exe) { throw "ZeroIDE-MCP.exe is marked as CET compatible: it would not start on Windows 10 without recent updates. See Directory.Build.props." }
    Write-Host "Built: $exe"
} finally {
    Pop-Location
}
