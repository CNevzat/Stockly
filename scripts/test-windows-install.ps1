$ErrorActionPreference = "Stop"
$repoRoot = Split-Path $PSScriptRoot -Parent
$installer = Join-Path $repoRoot "artifacts/win-x64/Stockly-0.1.0-win-x64-Setup.exe"
if (!(Test-Path $installer)) { throw "Build the Windows installer first." }
$testRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("StocklyInstallTest-" + [Guid]::NewGuid().ToString("N"))
$installDirectory = Join-Path $testRoot "Application"
$dataDirectory = Join-Path $testRoot "UserData"
New-Item $dataDirectory -ItemType Directory -Force | Out-Null
$marker = Join-Path $dataDirectory "retention-check.txt"
Set-Content $marker "Preserve user data"
$originalDataRoot = $env:STOCKLY_DATA_DIR
$appProcess = $null
try {
    $setup = Start-Process -FilePath $installer -ArgumentList @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-', "/DIR=`"$installDirectory`"") -Wait -PassThru
    if ($setup.ExitCode -ne 0) { throw "Installer failed: $($setup.ExitCode)" }
    $executable = Join-Path $installDirectory "Stockly.Desktop.exe"
    if (!(Test-Path $executable)) { throw "Installed executable is missing." }
    $env:STOCKLY_DATA_DIR = $dataDirectory
    $appProcess = Start-Process -FilePath $executable -PassThru
    Start-Sleep -Seconds 5
    $appProcess.Refresh()
    if ($appProcess.HasExited) { throw "Installed application exited during startup: $($appProcess.ExitCode)" }
    # Request normal window close before using a bounded shutdown fallback.
    $null = $appProcess.CloseMainWindow()
    if (!$appProcess.WaitForExit(5000)) { Stop-Process -Id $appProcess.Id -Force; $appProcess.WaitForExit() }
    $uninstaller = Join-Path $installDirectory "unins000.exe"
    $remove = Start-Process -FilePath $uninstaller -ArgumentList @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART') -Wait -PassThru
    if ($remove.ExitCode -ne 0) { throw "Uninstall failed: $($remove.ExitCode)" }
    if (Test-Path $executable) { throw "Uninstall left the installed executable behind." }
    if (!(Test-Path $marker) -or (Get-Content $marker -Raw).Trim() -ne "Preserve user data") { throw "Uninstall changed the user data directory." }
    Write-Output "Installer, native startup, uninstall and external user-data retention smoke checks passed."
}
finally {
    if ($appProcess) {
        $appProcess.Refresh()
        if (!$appProcess.HasExited) { Stop-Process -Id $appProcess.Id -Force; $appProcess.WaitForExit() }
    }
    $env:STOCKLY_DATA_DIR = $originalDataRoot
    # The randomly named directory contains only data created by this smoke test.
    Remove-Item $testRoot -Recurse -Force -ErrorAction SilentlyContinue
}
