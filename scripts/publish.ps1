param(
    [switch]$FrameworkDependent
)
# 一键发布覆盖层：win-x64（默认自包含、解压即用；-FrameworkDependent 为小体积版，需 .NET 8 桌面运行时）
$ErrorActionPreference = 'Stop'
$scriptsDir = $PSScriptRoot
$root = Split-Path -Parent $scriptsDir
$proj = Join-Path $root 'src\AIGameChat.Overlay\AIGameChat.Overlay.csproj'
$out = Join-Path $root 'publish\AIGameChat-Overlay-win-x64'

if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Path $out -Force | Out-Null

$dotnetArgs = @('publish', $proj, '-c', 'Release', '-r', 'win-x64', '-o', $out, '-nologo', '-p:DebugType=None', '-p:DebugSymbols=false')
if ($FrameworkDependent) { $dotnetArgs += @('--self-contained', 'false') } else { $dotnetArgs += @('--self-contained', 'true') }
& dotnet @dotnetArgs
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish 失败' }

# 不随附调试符号：PDB 内含本机源码绝对路径（用户名/目录），属于个人信息，不进入发布包
$pdbs = Get-ChildItem $out -Recurse -Filter '*.pdb' -ErrorAction SilentlyContinue
if ($pdbs) { $pdbs | Remove-Item -Force }

Copy-Item (Join-Path $root 'README.md') (Join-Path $out 'README.md') -Force
if (Test-Path (Join-Path $root 'LICENSE')) { Copy-Item (Join-Path $root 'LICENSE') (Join-Path $out 'LICENSE') -Force }

# 示例配置（不含密钥）；真实 overlay.config.json 绝不进入发布包
$exampleSrc = [System.IO.Path]::Combine($scriptsDir, 'overlay.config.example.json')
$exampleDst = [System.IO.Path]::Combine($out, 'overlay.config.example.json')
if (Test-Path -LiteralPath $exampleSrc) { Copy-Item -LiteralPath $exampleSrc -Destination $exampleDst -Force }

# 安全自检：发布目录里不能有真实配置文件（旧版 overlay.config.json 与每游戏 data/<id>/config.json）
$leak = Get-ChildItem $out -Recurse -Filter 'overlay.config.json' -ErrorAction SilentlyContinue
if ($leak) { throw "发布目录出现 overlay.config.json（可能含密钥），已中止：$($leak.FullName)" }
$leakData = Get-ChildItem $out -Recurse -Filter 'config.json' -ErrorAction SilentlyContinue
if ($leakData) { throw "发布目录出现 config.json（可能含密钥），已中止：$($leakData.FullName)" }
$leakPdb = Get-ChildItem $out -Recurse -Filter '*.pdb' -ErrorAction SilentlyContinue
if ($leakPdb) { throw "发布目录出现 PDB（内含本机路径），已中止：$($leakPdb.FullName)" }

Write-Host "发布完成：$out" -ForegroundColor Green
