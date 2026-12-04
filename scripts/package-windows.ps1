param([string]$Runtime = "win-x64")
$ErrorActionPreference = "Stop"
if ($Runtime -ne "win-x64") { throw "Only win-x64 is configured for the installer." }
$repoRoot = Split-Path $PSScriptRoot -Parent
Set-Location $repoRoot
$publishDirectory = Join-Path $repoRoot "artifacts/$Runtime/publish"
if (Test-Path $publishDirectory) { Remove-Item $publishDirectory -Recurse -Force }
dotnet publish src/Stockly.Desktop -m:1 -c Release -r $Runtime --self-contained true -o $publishDirectory -p:PublishTrimmed=false
if ($LASTEXITCODE -ne 0) { throw "Publish failed." }
Copy-Item packaging/NOTICE.txt $publishDirectory
$compiler = Join-Path ${env:ProgramFiles(x86)} "Inno Setup 6/ISCC.exe"
if (!(Test-Path $compiler)) { throw "Published files are ready. Install Inno Setup 6 to create the installer." }
& $compiler "/DPublishDir=$publishDirectory" "/DOutputDir=$repoRoot/artifacts/$Runtime" packaging/windows/Stockly.iss
if ($LASTEXITCODE -ne 0) { throw "Installer compilation failed." }
