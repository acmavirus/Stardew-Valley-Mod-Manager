param(
    [switch]$SelfContained
)

$ErrorActionPreference = "Stop"
$RepoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
Set-Location $RepoRoot

Write-Output "=== 1. Dong bo khoa ky HMAC ==="
& (Join-Path $PSScriptRoot "sync-signing-key.ps1")

Write-Output "=== 2. Chay toan bo Unit Test (Release) ==="
dotnet test -c Release
if ($LASTEXITCODE -ne 0) { throw "Unit tests failed!" }

$PublishDir = Join-Path $RepoRoot "publish\win-x64"
$ObfOutDir = Join-Path $RepoRoot "publish\_obf_temp"
if (Test-Path $PublishDir) { Remove-Item -Recurse -Force $PublishDir }
if (Test-Path $ObfOutDir) { Remove-Item -Recurse -Force $ObfOutDir }

$scArg = if ($SelfContained) { "true" } else { "false" }

Write-Output "=== 3. Publish ban Release (SingleFile + ReadyToRun + khong PDB) ==="
dotnet publish src\StardewModManager.App\StardewModManager.App.csproj `
    -c Release `
    -r win-x64 `
    --self-contained $scArg `
    -p:PublishSingleFile=false `
    -p:PublishReadyToRun=false `
    -o $PublishDir
if ($LASTEXITCODE -ne 0) { throw "Initial Release publish failed!" }

Write-Output "=== 4. Ma hoa IL & an chuoi bang Obfuscar ==="
$obfConfigPath = Join-Path $RepoRoot "publish\_obfuscar.run.xml"
$obfTemplate = Get-Content (Join-Path $RepoRoot "obfuscar.xml") -Raw
$obfXml = $obfTemplate.Replace('$(InPath)', $PublishDir).Replace('$(OutPath)', $ObfOutDir)
[System.IO.File]::WriteAllText($obfConfigPath, $obfXml, [System.Text.UTF8Encoding]::new($false))

dotnet tool run obfuscar.console $obfConfigPath
if ($LASTEXITCODE -ne 0) { throw "Obfuscar failed!" }

# Ghi de DLL da ma hoa vao thu muc publish
Copy-Item -Force (Join-Path $ObfOutDir "StardewModManager.Core.dll") (Join-Path $PublishDir "StardewModManager.Core.dll")
Copy-Item -Force (Join-Path $ObfOutDir "StardewModManager.App.dll") (Join-Path $PublishDir "StardewModManager.App.dll")

# Don dep tep trung gian va PDB (neu co)
Remove-Item -Recurse -Force $ObfOutDir -ErrorAction SilentlyContinue
Remove-Item -Force $obfConfigPath -ErrorAction SilentlyContinue
Get-ChildItem -Path $PublishDir -Filter "*.pdb" -Recurse | Remove-Item -Force -ErrorAction SilentlyContinue

$exePath = Join-Path $PublishDir "StardewModManager.App.exe"
$hash = (Get-FileHash -Path $exePath -Algorithm SHA256).Hash
Write-Output "=== HOAN TAT PUBLISH BAO MAT ==="
Write-Output "Output: $PublishDir"
Write-Output "EXE SHA-256: $hash"
