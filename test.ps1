param()

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    throw "Cannot find the .NET Framework 4.x C# compiler: $csc"
}

$testDir = Join-Path $env:TEMP ('KeepAwakeTests-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testDir | Out-Null
$previousDataDirectory = [Environment]::GetEnvironmentVariable('KEEPAWAKE_DATA_DIR', 'Process')
$common = @(
    '/nologo'
    '/target:exe'
    '/optimize+'
    '/codepage:65001'
    '/r:System.dll'
    '/r:System.Drawing.dll'
    '/r:System.Windows.Forms.dll'
)

function Invoke-Suite {
    param(
        [string]$Name,
        [string[]]$Sources,
        [string[]]$RunArguments = @()
    )
    Write-Host ''
    Write-Host "== $Name =="
    $exe = Join-Path $testDir ($Name + '.exe')
    $compilerArguments = $common + @('/out:' + $exe) + $Sources
    & $csc @compilerArguments
    if ($LASTEXITCODE -ne 0) {
        throw "$Name compilation failed with exit code $LASTEXITCODE"
    }
    # Every suite gets its own settings and activity log; never touch the
    # developer's real %LOCALAPPDATA%\KeepAwake data during a test run.
    $suiteData = Join-Path $testDir ('data-' + $Name)
    New-Item -ItemType Directory -Path $suiteData | Out-Null
    [Environment]::SetEnvironmentVariable('KEEPAWAKE_DATA_DIR', $suiteData, 'Process')
    & $exe @RunArguments
    if ($LASTEXITCODE -ne 0) {
        throw "$Name failed with exit code $LASTEXITCODE"
    }
}

try {
    $src = Join-Path $root 'src'
    $tools = Join-Path $root 'tools'
    $core = @(
        (Join-Path $src 'Core.cs')
        (Join-Path $src 'AwakeSettings.cs')
        (Join-Path $src 'AwakeController.cs')
    )

    Invoke-Suite -Name 'ControllerTests' -Sources ($core + @((Join-Path $tools 'ControllerTests.cs')))
    Invoke-Suite -Name 'UiTests' -Sources ($core + @(
            (Join-Path $src 'DrawnControls.cs')
            (Join-Path $src 'SettingsForm.cs')
            (Join-Path $tools 'UiTests.cs')
        )) -RunArguments @((Join-Path $testDir 'ui'))
    Invoke-Suite -Name 'MenuTests' -Sources ($core + @(
            (Join-Path $src 'DrawnControls.cs')
            (Join-Path $src 'TrayMenuForm.cs')
            (Join-Path $tools 'MenuTests.cs')
        )) -RunArguments @((Join-Path $testDir 'tray-menu.png'))

    Write-Host ''
    Write-Host 'All test suites passed.'
}
finally {
    [Environment]::SetEnvironmentVariable('KEEPAWAKE_DATA_DIR', $previousDataDirectory, 'Process')
    Remove-Item -LiteralPath $testDir -Recurse -Force -ErrorAction SilentlyContinue
}
