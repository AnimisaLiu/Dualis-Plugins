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

function Get-PluginVersion([string]$dir) {
    $manifest = Join-Path $dir 'plugin.json'
    if (-not (Test-Path -LiteralPath $manifest)) { return $null }
    try {
        $obj = Get-Content -LiteralPath $manifest -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($obj -and $obj.version) { return [version]($obj.version -replace '[^0-9.].*$', '') }
    } catch { }
    return $null
}

# group_control 已纳入 Dualis 主仓库正式内置维护：禁止由此脚本倒灌覆盖主仓库版本，仅做一致性核对。
$builtinOwned = @('group_control')
foreach ($bp in $builtinOwned) {
    $src = Join-Path $repoRoot $bp
    $dst = Join-Path $targetPluginDir $bp
    if ((Test-Path -LiteralPath $src) -and (Test-Path -LiteralPath $dst)) {
        $sv = Get-PluginVersion $src
        $dv = Get-PluginVersion $dst
        $srcMain = Join-Path $src 'main.cs'
        $dstMain = Join-Path $dst 'main.cs'
        $diff = ((Test-Path -LiteralPath $srcMain) -and (Test-Path -LiteralPath $dstMain) -and
            ((Get-FileHash -LiteralPath $srcMain -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath $dstMain -Algorithm SHA256).Hash))
        if ($dv -and $sv -and $sv -lt $dv) {
            Write-Host ("[跳过保护] {0} 由 Dualis 主仓维护（主仓 v{1} 高于插件仓 v{2}），已阻止旧版覆盖。" -f $bp, $dv, $sv) -ForegroundColor Yellow
        } elseif ($diff) {
            Write-Host ("[差异提醒] {0} 由 Dualis 主仓维护，检测到主仓与插件仓 main.cs 存在差异（已跳过覆盖，请以主仓为准反向同步）。" -f $bp) -ForegroundColor Yellow
        } else {
            Write-Host ("[已对齐] {0} 由 Dualis 主仓维护，双仓源码一致（v{1}）。" -f $bp, $dv) -ForegroundColor DarkCyan
        }
    }
}

$plugins = @('yuyu_shop', 'lanxi', 'singing')
$skipDirs = @('data', 'bin', 'obj', 'rvc', 'models', 'songs', 'input', 'work', 'venv', '.venv', '__pycache__')

foreach ($p in $plugins) {
    $src = Join-Path $repoRoot $p
    if (-not (Test-Path -LiteralPath $src)) { continue }
    $dst = Join-Path $targetPluginDir $p
    $sv = Get-PluginVersion $src
    $dv = Get-PluginVersion $dst
    if ($sv -and $dv -and $sv -lt $dv) {
        Write-Host ("[跳过保护] {0} 目标版本 v{1} 高于源版本 v{2}，已阻止旧版覆盖。" -f $p, $dv, $sv) -ForegroundColor Yellow
        continue
    }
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
Write-Host "已跳过 config.json、data/、rvc/、models/、songs/ 等本地运行数据；内置插件 group_control 受主仓保护。" -ForegroundColor Cyan
