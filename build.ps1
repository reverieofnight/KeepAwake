param(
    [switch]$CompileOnly
)
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    throw "Cannot find the .NET Framework 4.x C# compiler: $csc"
}

$assets = Join-Path $root 'assets'
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force -Path $dist | Out-Null
$compileOutput = Join-Path $dist 'KeepAwake.compile.exe'

$sources = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })
$compilerArgs = @(
    '/nologo'
    '/target:winexe'
    '/platform:anycpu'
    '/optimize+'
    '/codepage:65001'
    '/nowarn:1591'
    '/r:System.dll'
    '/r:System.Drawing.dll'
    '/r:System.Windows.Forms.dll'
    ('/win32icon:' + (Join-Path $assets 'awake.ico'))
    ('/win32manifest:' + (Join-Path $root 'src\app.manifest'))
    ('/resource:' + (Join-Path $assets 'awake.ico') + ',KeepAwakeTray.Resources.awake.ico')
    ('/resource:' + (Join-Path $assets 'paused.ico') + ',KeepAwakeTray.Resources.paused.ico')
    ('/out:' + $compileOutput)
) + $sources

& $csc @compilerArgs
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

if ($CompileOnly) {
    $item = Get-Item -LiteralPath $compileOutput
    [pscustomobject]@{
        Output = $item.FullName
        Bytes = $item.Length
        SHA256 = (Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash
    } | Format-List
    return
}

# Keep the runtime in an ASCII-only directory. On this machine the .NET
# Framework GUI executable did not start when its own path contained Chinese
# characters (the build workspace path does), while an ASCII path worked.
$installDir = Join-Path $env:LOCALAPPDATA 'Programs\KeepAwake'
New-Item -ItemType Directory -Force -Path $installDir | Out-Null
$installed = Join-Path $installDir 'KeepAwake.exe'
$running = Get-Process -Name 'KeepAwake' -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -eq $installed }
if ($running) {
    Remove-Item -LiteralPath $compileOutput -Force -ErrorAction SilentlyContinue
    throw 'KeepAwake is running. Close it from the tray menu before rebuilding.'
}
Copy-Item -LiteralPath $compileOutput -Destination $installed -Force
Remove-Item -LiteralPath $compileOutput -Force

$item = Get-Item -LiteralPath $installed
[pscustomobject]@{
    Output = $item.FullName
    Bytes = $item.Length
    SHA256 = (Get-FileHash -LiteralPath $installed -Algorithm SHA256).Hash
} | Format-List
Write-Output 'Installed to an ASCII-only path. Do not launch from the Chinese build workspace.'
