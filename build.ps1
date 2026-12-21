# 一键编译两个版本：
#   net48 - 默认版本，Win10/Win11 自带 .NET Framework 4.8
#   net40 - 兼容版本，Win7/Win8 等只装了 4.0/4.5 的旧系统也能跑
# 产物：ContextMenuManager\bin\<Configuration>\net48\ 和 ...\net40\
# 用法：.\build.ps1            （Release）
#       .\build.ps1 -Configuration Debug
param(
    [ValidateSet('Release', 'Debug')]
    [string]$Configuration = 'Release',
    [string[]]$Frameworks = @('v4.8', 'v4.0')
)
$ErrorActionPreference = 'Stop'

$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if (-not (Test-Path $vswhere)) { throw "vswhere.exe not found: Visual Studio (or Build Tools) is required." }
$msbuild = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
if (-not $msbuild) { throw "MSBuild.exe not found." }

$sln = Join-Path $PSScriptRoot 'ContextMenuManager.sln'
foreach ($fx in $Frameworks) {
    Write-Host "==> Building $Configuration ($fx)" -ForegroundColor Cyan
    & $msbuild $sln /restore /t:Rebuild "/p:Configuration=$Configuration" "/p:TargetFrameworkVersion=$fx" /m /nologo /v:minimal
    if ($LASTEXITCODE -ne 0) { throw "Build failed for $fx (exit code $LASTEXITCODE)." }
}

Write-Host "`nOutputs:" -ForegroundColor Green
Get-ChildItem (Join-Path $PSScriptRoot "ContextMenuManager\bin\$Configuration") -Directory | ForEach-Object {
    $exe = Join-Path $_.FullName 'ContextMenuManager.exe'
    if (Test-Path $exe) { "  $exe" }
}
