param(
    [string]$Version = "1.2.0",
    [string]$RuntimeIdentifier = "win-x64",
    [switch]$SelfContained,
    [switch]$SkipTests,
    [string]$OutputZipPath = ""
)

$ErrorActionPreference = "Stop"
$RepoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
Set-Location $RepoRoot

$cleanVersion = $Version.Trim().TrimStart('v', 'V')
if ($cleanVersion -notmatch '^\d+\.\d+\.\d+') {
    throw "Phien ban khong hop le: '$Version'. Dinh dang dung vi du: 1.2.0"
}
$numericVersion = ($cleanVersion -split '-')[0]

Write-Output "=== 1. Khoi phuc cong cu & dong bo khoa ky HMAC (v$cleanVersion, $RuntimeIdentifier) ==="
dotnet tool restore
if ($LASTEXITCODE -ne 0) { throw "dotnet tool restore failed!" }

& (Join-Path $PSScriptRoot "sync-signing-key.ps1")

if (-not $SkipTests) {
    Write-Output "=== 2. Chay toan bo Unit Test (Release) ==="
    dotnet test -c Release
    if ($LASTEXITCODE -ne 0) { throw "Unit tests failed!" }
}

$flavor = if ($SelfContained) { "standalone" } else { "portable" }
$PublishDir = Join-Path $RepoRoot "publish\$RuntimeIdentifier-$flavor"
$ObfOutDir = Join-Path $RepoRoot "publish\_obf_temp_$RuntimeIdentifier-$flavor"
if (Test-Path $PublishDir) { Remove-Item -Recurse -Force $PublishDir }
if (Test-Path $ObfOutDir) { Remove-Item -Recurse -Force $ObfOutDir }

$scArg = if ($SelfContained) { "true" } else { "false" }

Write-Output "=== 3. Publish ban Release ($RuntimeIdentifier-$flavor, khong PDB) ==="
dotnet publish src\StardewModManager.App\StardewModManager.App.csproj `
    -c Release `
    -r $RuntimeIdentifier `
    --self-contained $scArg `
    -p:Version=$cleanVersion `
    -p:AssemblyVersion=$numericVersion.0 `
    -p:FileVersion=$numericVersion.0 `
    -p:PublishSingleFile=false `
    -p:PublishReadyToRun=false `
    -o $PublishDir
if ($LASTEXITCODE -ne 0) { throw "Release publish ($RuntimeIdentifier-$flavor) failed!" }

Write-Output "=== 4. Ma hoa IL & an chuoi bang Obfuscar ==="
$obfConfigPath = Join-Path $RepoRoot "publish\_obfuscar.$RuntimeIdentifier-$flavor.xml"
$obfTemplate = Get-Content (Join-Path $RepoRoot "obfuscar.xml") -Raw
$obfXml = $obfTemplate.Replace('$(InPath)', $PublishDir).Replace('$(OutPath)', $ObfOutDir)
[System.IO.File]::WriteAllText($obfConfigPath, $obfXml, [System.Text.UTF8Encoding]::new($false))

dotnet tool run obfuscar.console $obfConfigPath
if ($LASTEXITCODE -ne 0) { throw "Obfuscar ($RuntimeIdentifier-$flavor) failed!" }

Copy-Item -Force (Join-Path $ObfOutDir "StardewModManager.Core.dll") (Join-Path $PublishDir "StardewModManager.Core.dll")
Copy-Item -Force (Join-Path $ObfOutDir "StardewModManager.App.dll") (Join-Path $PublishDir "StardewModManager.App.dll")

if (-not $SkipTests) {
    Write-Output "=== 4b. Kiem chung Unit Test truc tiep tren Core DLL da ma hoa ==="
    $testBinCore = Join-Path $RepoRoot "tests\StardewModManager.Tests\bin\Release\net8.0\StardewModManager.Core.dll"
    if (Test-Path $testBinCore) {
        Copy-Item -Force (Join-Path $PublishDir "StardewModManager.Core.dll") $testBinCore
        dotnet test tests\StardewModManager.Tests\StardewModManager.Tests.csproj -c Release --no-build
        if ($LASTEXITCODE -ne 0) { throw "Post-obfuscation unit tests FAILED!" }
    }
}

Remove-Item -Recurse -Force $ObfOutDir -ErrorAction SilentlyContinue
Remove-Item -Force $obfConfigPath -ErrorAction SilentlyContinue
Get-ChildItem -Path $PublishDir -Filter "*.pdb" -Recurse | Remove-Item -Force -ErrorAction SilentlyContinue

$exePath = Join-Path $PublishDir "StardewModManager.App.exe"
if (Test-Path $exePath) {
    $exeHash = (Get-FileHash -Path $exePath -Algorithm SHA256).Hash
    Write-Output "EXE ($RuntimeIdentifier-$flavor) SHA-256: $exeHash"
}

if (-not [string]::IsNullOrWhiteSpace($OutputZipPath)) {
    $zipDir = Split-Path -Parent $OutputZipPath
    if (-not [string]::IsNullOrWhiteSpace($zipDir) -and -not (Test-Path $zipDir)) {
        New-Item -ItemType Directory -Path $zipDir -Force | Out-Null
    }
    if (Test-Path $OutputZipPath) { Remove-Item -Force $OutputZipPath }
    Compress-Archive -Path (Join-Path $PublishDir "*") -DestinationPath $OutputZipPath -CompressionLevel Optimal
    $zipHash = (Get-FileHash -Path $OutputZipPath -Algorithm SHA256).Hash
    Write-Output "ZIP ($RuntimeIdentifier-$flavor): $OutputZipPath"
    Write-Output "ZIP ($RuntimeIdentifier-$flavor) SHA-256: $zipHash"
}

Write-Output "=== HOAN TAT PUBLISH ($RuntimeIdentifier-$flavor) ==="
