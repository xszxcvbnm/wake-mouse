[CmdletBinding()]
param(
    [switch]$NoArchive
)

$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$Version = '2.1.0'
$DistRoot = Join-Path $Root 'dist'
$OutDir = Join-Path $DistRoot 'WakeMouse'
$ZipPath = Join-Path $DistRoot ("WakeMouse-v{0}-win-x64.zip" -f $Version)

$WindowsDir = $env:WINDIR
if ([string]::IsNullOrEmpty($WindowsDir)) { $WindowsDir = $env:SystemRoot }
$compilerCandidates = @(
    (Join-Path $WindowsDir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'),
    (Join-Path $WindowsDir 'Microsoft.NET\Framework\v4.0.30319\csc.exe')
)
$Csc = $compilerCandidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if ([string]::IsNullOrEmpty($Csc)) {
    throw '未找到 .NET Framework 4.x 的 csc.exe。请先在 Windows 中启用 .NET Framework 4.8。'
}

function Get-ProjectPath([string]$RelativePath) {
    return (Join-Path $Root $RelativePath)
}

function Assert-ProjectFile([string]$RelativePath) {
    $path = Get-ProjectPath $RelativePath
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw ("缺少构建所需文件：{0}" -f $RelativePath)
    }
    return $path
}

$manifest = Assert-ProjectFile 'src\app.manifest'
$icon = Assert-ProjectFile 'assets\wakemouse.ico'
$readme = Assert-ProjectFile 'README.md'
$sourceNames = @(
    'Geometry.cs', 'Model.cs', 'Native.cs', 'Theme.cs', 'Controls.cs', 'Hero.cs', 'FloatingBar.cs', 'MiniCapsule.cs',
    'QuickPanel.cs', 'MainForm.cs', 'MainFormTabs.cs', 'AppController.cs', 'Program.cs', 'AssemblyInfo.cs'
)
$sources = @($sourceNames | ForEach-Object { Assert-ProjectFile (Join-Path 'src' $_) })

$compilerArguments = @(
    '/nologo',
    '/target:winexe',
    '/optimize+',
    '/platform:anycpu',
    '/codepage:65001',
    '/debug-',
    ('/win32manifest:' + $manifest),
    ('/win32icon:' + $icon),
    '/reference:System.dll',
    '/reference:System.Core.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Windows.Forms.dll',
    '/reference:System.Runtime.Serialization.dll'
)

Write-Host ("使用编译器：" + $Csc)

if (Test-Path -LiteralPath $OutDir) {
    $resolvedOut = (Resolve-Path -LiteralPath $OutDir).Path
    $resolvedDist = (Resolve-Path -LiteralPath $DistRoot).Path
    if ((Split-Path -Parent $resolvedOut) -ne $resolvedDist -or (Split-Path -Leaf $resolvedOut) -ne 'WakeMouse') {
        throw ("拒绝清理非预期目录：" + $resolvedOut)
    }
    Remove-Item -LiteralPath $resolvedOut -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$docsOut = Join-Path $OutDir 'docs'
New-Item -ItemType Directory -Force -Path $docsOut | Out-Null

$exe = Join-Path $OutDir 'WakeMouse.exe'
& $Csc @compilerArguments ("/out:" + $exe) @sources
if ($LASTEXITCODE -ne 0) { throw ("编译失败（csc 退出码 {0}）。" -f $LASTEXITCODE) }

Copy-Item -LiteralPath $readme -Destination (Join-Path $OutDir 'README.md') -Force
Get-ChildItem -LiteralPath (Join-Path $Root 'docs') -Filter '*.png' -File | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $docsOut $_.Name) -Force
}

Write-Host ("已生成：" + $exe)
$exeInfo = Get-Item -LiteralPath $exe
Write-Host ("体积：{0:N0} 字节（约 {1:0.00} MB）" -f $exeInfo.Length, ($exeInfo.Length / 1MB))

if (-not $NoArchive) {
    if (Test-Path -LiteralPath $ZipPath) { Remove-Item -LiteralPath $ZipPath -Force }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $ProgressPreference = 'SilentlyContinue'
    [System.IO.Compression.ZipFile]::CreateFromDirectory(
        $OutDir, $ZipPath, [System.IO.Compression.CompressionLevel]::Optimal, $false)
    Write-Host ("已打包：" + $ZipPath)

    $hashLines = New-Object System.Collections.Generic.List[string]
    foreach ($file in @($exe, $ZipPath)) {
        $hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
        $hashLines.Add(("{0}  {1}" -f $hash, (Split-Path -Leaf $file)))
    }
    $sumsPath = Join-Path $DistRoot 'SHA256SUMS.txt'
    [System.IO.File]::WriteAllLines($sumsPath, $hashLines, (New-Object System.Text.UTF8Encoding($false)))
    Write-Host ("已生成校验值：" + $sumsPath)
}

Write-Host '构建完成。'
