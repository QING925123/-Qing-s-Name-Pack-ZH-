param(
    [string]$ModPath = 'D:\SteamLibrary\steamapps\common\RimWorld\Mods\QingNameZH',
    [switch]$SkipBuild,
    [switch]$Force,
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$modSource = Join-Path $root 'QingNameZH'
$project = Join-Path $root 'source\QingNameZH.csproj'
$dllSource = Join-Path $root 'source\bin\Release\QingNameZH.dll'
$dllTarget = Join-Path $modSource '1.7\Assemblies\QingNameZH.dll'
$gameRoot = 'D:\SteamLibrary\steamapps\common\RimWorld'

Write-Host "[1/6] 检查游戏进程..." -ForegroundColor Cyan
$procs = Get-Process -Name RimWorld, RimWorldWin64 -ErrorAction SilentlyContinue
if ($procs -and -not $Force -and -not $DryRun) {
    Write-Host "RimWorld 正在运行，请先关闭游戏（或加 -Force 强制同步，可能触发文件占用；-DryRun 只预览不受影响）。" -ForegroundColor Red
    exit 2
}

if (-not $SkipBuild) {
    Write-Host "[2/6] 编译..." -ForegroundColor Cyan
    dotnet build $project -c Release -v:m | Out-Host
    if ($LASTEXITCODE -ne 0) {
        Write-Host "编译失败。" -ForegroundColor Red
        exit 1
    }
} else {
    Write-Host "[2/6] 跳过编译（-SkipBuild）。" -ForegroundColor Yellow
}

if (-not (Test-Path $dllSource)) {
    Write-Host "找不到编译产物：$dllSource" -ForegroundColor Red
    exit 1
}

Write-Host "[3/6] 归一 XML 编码..." -ForegroundColor Cyan
$encUtf8Bom = New-Object System.Text.UTF8Encoding($true)
$encUtf8NoBom = New-Object System.Text.UTF8Encoding($false)
Get-ChildItem -Path $modSource -Recurse -Filter *.xml | ForEach-Object {
    $path = $_.FullName
    $bytes = [System.IO.File]::ReadAllBytes($path)
    $hasBom = ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF)
    $text = if ($hasBom) {
        [System.Text.Encoding]::UTF8.GetString($bytes, 3, $bytes.Length - 3)
    } else {
        [System.Text.Encoding]::UTF8.GetString($bytes)
    }
    $isLanguage = $path -like '*\Languages\*'
    $target = if ($isLanguage) { $encUtf8Bom } else { $encUtf8NoBom }
    $wantBom = $isLanguage
    if ($hasBom -ne $wantBom) {
        if ($DryRun) {
            Write-Host ("  [DryRun] 将修正编码：" + $path)
        } else {
            [System.IO.File]::WriteAllText($path, $text, $target)
            Write-Host ("  编码已修正：" + $path)
        }
    }
}

Write-Host "[4/6] 拷贝 DLL..." -ForegroundColor Cyan
$dllDir = Split-Path -Parent $dllTarget
if ($DryRun) {
    Write-Host ("  [DryRun] 将拷贝 " + $dllSource + " -> " + $dllTarget)
} else {
    if (-not (Test-Path $dllDir)) {
        New-Item -ItemType Directory -Path $dllDir -Force | Out-Null
    }
    Copy-Item -LiteralPath $dllSource -Destination $dllTarget -Force
    Write-Host ("  " + $dllTarget)
}

Write-Host "[5/6] 镜像 Mod 目录..." -ForegroundColor Cyan
$canMirror = $true
if ($DryRun -and -not (Test-Path $ModPath)) {
    Write-Host "  [DryRun] 目标目录尚不存在，跳过镜像预览。" -ForegroundColor Yellow
    $canMirror = $false
} elseif (-not (Test-Path $ModPath)) {
    New-Item -ItemType Directory -Path $ModPath -Force | Out-Null
}

if ($canMirror) {
    $robocopyArgs = @(
        $modSource, $ModPath,
        '/MIR', '/NFL', '/NDL', '/NJH', '/NJS', '/NP',
        # 源码目录可能正被编辑器/构建写临时文件：少重试，并把这些瞬态产物排除在镜像之外
        '/R:1', '/W:1',
        '/XF', '*.pdb', '*.xml.bak', '~RF*.TMP', '*.tmp',
        '/XD', 'bin', 'obj', '*.tmpdir'
    )
    if ($DryRun) {
        Write-Host "  [DryRun] 仅列出将被复制/删除的文件（robocopy /L）。"
        $robocopyArgs += '/L'
    }
    robocopy @robocopyArgs | Out-Host
    $rc = $LASTEXITCODE
    if ($rc -ge 8) {
        # 8+ 表示有文件没复制成功。常见原因是枚举瞬间源码目录里冒出了临时文件又立刻消失
        # （编辑器原子写入、构建中间产物、杀软扫描）。用「相对路径 + 大小」复核真实差异，
        # 确认没漏东西就放行，真的缺文件才失败——不能因为一个已消失的 .tmp 就判死。
        Write-Host "  robocopy 退出码 $rc，复核实际差异..." -ForegroundColor Yellow
        $skipFile = { param($f) $f.FullName -match '\\bin\\|\\obj\\' -or $f.Extension -eq '.pdb' -or $f.Name -like '*.xml.bak' -or $f.Name -like '~RF*.TMP' -or $f.Extension -eq '.tmp' }
        $srcMap = @{}
        Get-ChildItem $modSource -Recurse -File | Where-Object { -not (& $skipFile $_) } | ForEach-Object {
            $srcMap[$_.FullName.Substring($modSource.Length + 1)] = $_.Length
        }
        $dstMap = @{}
        Get-ChildItem $ModPath -Recurse -File | Where-Object { $_.Name -notlike '~RF*.TMP' -and $_.Extension -ne '.tmp' } | ForEach-Object {
            $dstMap[$_.FullName.Substring($ModPath.Length + 1)] = $_.Length
        }
        $missing = @($srcMap.Keys | Where-Object { -not $dstMap.ContainsKey($_) -or $dstMap[$_] -ne $srcMap[$_] })
        if ($missing.Count -gt 0) {
            Write-Host "  镜像不完整：$($missing.Count) 个文件缺失或大小不一致。" -ForegroundColor Red
            $missing | Select-Object -First 10 | ForEach-Object { Write-Host ("    " + $_) }
            exit 1
        }
        Write-Host "  实际文件已全部同步（差异只来自临时文件竞态），继续。" -ForegroundColor Yellow
    }
}

Write-Host "[6/6] 纠正 Keyed 目录大小写..." -ForegroundColor Cyan
Get-ChildItem -Path $ModPath -Recurse -Directory -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -ieq 'keyed' -and $_.Name -cne 'Keyed' } |
    ForEach-Object {
        $parent = Split-Path -Parent $_.FullName
        $newPath = Join-Path $parent 'Keyed'
        if (-not (Test-Path $newPath)) {
            if ($DryRun) {
                Write-Host ("  [DryRun] 将改名：" + $_.FullName)
            } else {
                Rename-Item -LiteralPath $_.FullName -NewName 'Keyed'
                Write-Host ("  已改名：" + $_.FullName)
            }
        }
    }

if ($DryRun) {
    Write-Host "预览完成（未写盘）-> $ModPath" -ForegroundColor Green
} else {
    Write-Host "部署完成 -> $ModPath" -ForegroundColor Green
}
exit 0
