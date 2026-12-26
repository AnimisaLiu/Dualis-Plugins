param(
    [string]$DualisDir = (Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'Dualis')
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$targetPluginDir = Join-Path $DualisDir 'plugin'

if (-not (Test-Path -LiteralPath $DualisDir)) {
    throw "未找到 Dualis 主目录：$DualisDir（可通过 -DualisDir 指定路径）"
}
New-Item -ItemType Directory -Path $targetPluginDir -Force | Out-Null

$plugins = @('group_control', 'yuyu_shop', 'lanxi', 'singing')
$skipDirs = @('data', 'bin', 'obj', 'rvc', 'models', 'songs', 'input', 'work', 'venv', '.venv', '__pycache__')

foreach ($p in $plugins) {
    $src = Join-Path $repoRoot $p
    if (-not (Test-Path -LiteralPath $src)) { continue }
    $dst = Join-Path $targetPluginDir $p
    New-Item -ItemType Directory -Path $dst -Force | Out-Null

    Get-ChildItem -LiteralPath $src -Recurse -File | ForEach-Object {
        $rel = $_.FullName.Substring($src.Length).TrimStart('\')
        $topSeg = ($rel -split '\\')[0].ToLowerInvariant()
        if ($rel -ieq 'config.json' -or ($skipDirs -contains $topSeg)) { return }
        $outPath = Join-Path $dst $rel
        $outDir = Split-Path -Parent $outPath
        if (-not (Test-Path -LiteralPath $outDir)) {
            New-Item -ItemType Directory -Path $outDir -Force | Out-Null
        }
        Copy-Item -LiteralPath $_.FullName -Destination $outPath -Force
    }
    Write-Host ("[同步完成] {0} -> {1}" -f $p, $dst) -ForegroundColor Green
}
Write-Host "已跳过 config.json、data/、rvc/、models/、songs/ 等本地运行数据。" -ForegroundColor Cyan