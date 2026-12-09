# 名称包自检：不启动 RimWorld，纯文件级检查 About.xml / NamePacks / Languages。
# 用法：
#   powershell -NoProfile -File .\tools\Verify-NamePack.ps1
#   powershell -NoProfile -File .\tools\Verify-NamePack.ps1 -Root "D:\...\Mods\QingNameZH"
# 退出码：0 全通过（可能有警告），1 有错误。
param(
    [string]$Root = ''
)

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($Root)) {
    $scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
    $projectRoot = Split-Path -Parent $scriptDir
    $Root = Join-Path $projectRoot 'QingNameZH'
}

if (-not (Test-Path -LiteralPath $Root)) {
    Write-Host ("根目录不存在：" + $Root) -ForegroundColor Red
    exit 1
}

$script:errors = 0
$script:warnings = 0

function Add-Error([string]$msg) {
    $script:errors++
    Write-Host ("  [错误] " + $msg) -ForegroundColor Red
}

function Add-Warn([string]$msg) {
    $script:warnings++
    Write-Host ("  [警告] " + $msg) -ForegroundColor Yellow
}

# 严格 UTF-8 读取；解不了返回 Bad=1 并用宽松解码继续，保证坏文件也能报出行内容。
function Read-Utf8Lines {
    param([string]$Path)

    $bytes = [System.IO.File]::ReadAllBytes($Path)
    $strict = New-Object System.Text.UTF8Encoding($false, $true)
    $bad = 0
    try {
        $text = $strict.GetString($bytes)
    } catch {
        $bad = 1
        $text = [System.Text.Encoding]::UTF8.GetString($bytes)
    }

    if ($text.Length -gt 0 -and [int][char]$text[0] -eq 0xFEFF) {
        $text = $text.Substring(1)
    }

    return @{ Lines = @($text -split "\r?\n"); Bad = $bad }
}

# 与 CsvLineParser.TryParse 同规则的解析：取前两列，支持双引号包裹与 "" 转义。
# 返回 @{ Key; Value }，坏行返回 $null。
function Convert-CsvLine {
    param([string]$Line)

    # 快速路径：绝大多数行没有引号，直接按逗号切，避免逐字符循环拖慢 3 万行扫描。
    if ($Line.IndexOf('"') -lt 0) {
        $c1 = $Line.IndexOf(',')
        if ($c1 -lt 0) {
            return $null
        }

        $rest = $Line.Substring($c1 + 1)
        $c2 = $rest.IndexOf(',')
        if ($c2 -ge 0) {
            $rest = $rest.Substring(0, $c2)
        }

        $key = $Line.Substring(0, $c1).Trim()
        $value = $rest.Trim()
        if ($key.Length -eq 0 -or $value.Length -eq 0) {
            return $null
        }

        return @{ Key = $key; Value = $value }
    }

    $column = 0
    $inQuotes = $false
    $first = $null
    $second = $null
    $sb = New-Object System.Text.StringBuilder

    for ($i = 0; $i -lt $Line.Length; $i++) {
        $ch = $Line[$i]
        if ($inQuotes) {
            if ($ch -eq '"') {
                if (($i + 1) -lt $Line.Length -and $Line[$i + 1] -eq '"') {
                    [void]$sb.Append('"')
                    $i++
                } else {
                    $inQuotes = $false
                }
            } else {
                [void]$sb.Append($ch)
            }
            continue
        }

        if ($ch -eq '"') {
            if ($sb.Length -eq 0) {
                $inQuotes = $true
            }
            continue
        }

        if ($ch -eq ',') {
            $field = $sb.ToString()
            [void]$sb.Clear()
            if ($column -eq 0) {
                $first = $field
                $column = 1
            } elseif ($column -eq 1) {
                $second = $field
                $column = 2
            }
            continue
        }

        [void]$sb.Append($ch)
    }

    $last = $sb.ToString()
    if ($column -eq 0) {
        $first = $last
    } elseif ($column -eq 1) {
        $second = $last
    }

    if ($null -eq $first -or $null -eq $second) {
        return $null
    }

    $key = $first.Trim()
    $value = $second.Trim()
    if ($key.Length -eq 0 -or $value.Length -eq 0) {
        return $null
    }

    return @{ Key = $key; Value = $value }
}

Write-Host ("自检目标：" + $Root) -ForegroundColor Cyan

# ---------- 1. About.xml ----------
Write-Host "== 1. About.xml ==" -ForegroundColor Cyan
$aboutPath = Join-Path $Root 'About\About.xml'
if (-not (Test-Path -LiteralPath $aboutPath)) {
    Add-Error "找不到 About\About.xml"
} else {
    try {
        [xml]$about = Get-Content -LiteralPath $aboutPath -Raw -Encoding UTF8
        $md = $about.ModMetaData
        if (-not $md.packageId) {
            Add-Error "About.xml 缺 packageId"
        } else {
            Write-Host ("  packageId = " + $md.packageId)
        }

        $versions = @($md.supportedVersions.li)
        if ($versions -notcontains '1.7') {
            Add-Error ("supportedVersions 不含 1.7（实际：" + ($versions -join ',') + "）")
        }

        $deps = @($md.modDependencies.li | ForEach-Object { $_.packageId })
        if ($deps -notcontains 'brrainz.harmony') {
            Add-Warn "modDependencies 里没有 brrainz.harmony"
        }
    } catch {
        Add-Error ("About.xml 解析失败：" + $_.Exception.Message)
    }
}

# ---------- 2. NamePacks ----------
Write-Host "== 2. NamePacks ==" -ForegroundColor Cyan
$namePacksDir = Join-Path $Root 'NamePacks'
if (-not (Test-Path -LiteralPath $namePacksDir)) {
    Add-Error "找不到 NamePacks 目录"
} else {
    $packDirs = @(Get-ChildItem -LiteralPath $namePacksDir -Directory | Sort-Object Name)
    if ($packDirs.Count -eq 0) {
        Add-Warn "NamePacks 下没有任何包目录"
    }

    foreach ($dir in $packDirs) {
        $csvFiles = @(Get-ChildItem -LiteralPath $dir.FullName -Filter *.csv -File)
        $txtFiles = @(Get-ChildItem -LiteralPath $dir.FullName -Filter *.txt -File)
        $manifestPath = Join-Path $dir.FullName 'pack.xml'

        Write-Host ("  -- " + $dir.Name) -ForegroundColor White

        if (Test-Path -LiteralPath $manifestPath) {
            try {
                [xml]$manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8
                if (-not $manifest.NamePack.displayName) {
                    Add-Warn ($dir.Name + "：pack.xml 缺 displayName，界面会显示目录名")
                }
            } catch {
                Add-Error ($dir.Name + "：pack.xml 解析失败 - " + $_.Exception.Message)
            }
        }

        if ($csvFiles.Count -eq 0) {
            if ($txtFiles.Count -gt 0) {
                $total = 0
                foreach ($txt in $txtFiles) {
                    $r = Read-Utf8Lines $txt.FullName
                    if ($r.Bad -gt 0) {
                        Add-Error ($txt.Name + "：不是合法 UTF-8")
                    }
                    $total += @($r.Lines | Where-Object { $_.Trim().Length -gt 0 }).Count
                }
                Write-Host ("     生成包：$($txtFiles.Count) 个词表、$total 行")
            } else {
                Add-Error ($dir.Name + "：既没有 *.csv 也没有 *.txt")
            }
            continue
        }

        $keys = @{}
        $entries = 0
        $badLines = 0
        $encBad = 0
        $dup = 0

        foreach ($csv in $csvFiles) {
            $r = Read-Utf8Lines $csv.FullName
            if ($r.Bad -gt 0) {
                $encBad++
                Add-Error ($csv.Name + "：不是合法 UTF-8（游戏内会按编码异常行处理）")
            }

            $lineNo = 0
            foreach ($line in $r.Lines) {
                $lineNo++
                if ($line.Trim().Length -eq 0) {
                    continue
                }

                $trimmed = $line.TrimStart()
                if ($trimmed.StartsWith('#') -or $trimmed.StartsWith('//')) {
                    continue
                }

                $parsed = Convert-CsvLine $line
                if ($null -eq $parsed) {
                    $badLines++
                    if ($badLines -le 3) {
                        Add-Warn ($csv.Name + "：" + $lineNo + " 行格式不对（缺第二列或空字段）")
                    }
                    continue
                }

                $entries++
                if ($keys.ContainsKey($parsed.Key)) {
                    $dup++
                } else {
                    $keys[$parsed.Key] = $parsed.Value
                }
            }
        }

        Write-Host ("     翻译包：$($csvFiles.Count) 个 csv、$entries 条有效、$($keys.Count) 个不同原文、$badLines 个格式坏行、$encBad 个编码坏文件")
        if ($dup -gt 0) {
            Write-Host ("     同层重复原文 $dup 条（后写覆盖先写，属正常设计，仅提示）") -ForegroundColor Yellow
        }

        if ($entries -eq 0) {
            Add-Error ($dir.Name + "：没有解析出任何有效词条")
        }
    }
}

# ---------- 3. Languages Keyed ----------
Write-Host "== 3. Languages\Keyed ==" -ForegroundColor Cyan
$zhKey = Join-Path $Root 'Languages\ChineseSimplified (简体中文)\Keyed\QingNameZH_Keys.xml'
$enKey = Join-Path $Root 'Languages\English\Keyed\QingNameZH_Keys.xml'

if (-not (Test-Path -LiteralPath $zhKey)) {
    Add-Warn "缺少中文 Keyed：$zhKey"
} elseif (-not (Test-Path -LiteralPath $enKey)) {
    Add-Warn "缺少英文 Keyed：$enKey"
} else {
    try {
        [xml]$zh = Get-Content -LiteralPath $zhKey -Raw -Encoding UTF8
        [xml]$en = Get-Content -LiteralPath $enKey -Raw -Encoding UTF8
        $zhKeys = @($zh.LanguageData.ChildNodes | Where-Object { $_.NodeType -eq 'Element' } | ForEach-Object { $_.Name })
        $enKeys = @($en.LanguageData.ChildNodes | Where-Object { $_.NodeType -eq 'Element' } | ForEach-Object { $_.Name })
        $missingEn = @($zhKeys | Where-Object { $enKeys -notcontains $_ })
        $missingZh = @($enKeys | Where-Object { $zhKeys -notcontains $_ })
        Write-Host ("  中文 $($zhKeys.Count) 个 key，英文 $($enKeys.Count) 个 key")
        foreach ($k in $missingEn) {
            Add-Warn ("英文 Keyed 缺 key：" + $k)
        }
        foreach ($k in $missingZh) {
            Add-Warn ("中文 Keyed 缺 key：" + $k)
        }
    } catch {
        Add-Error ("Keyed 解析失败：" + $_.Exception.Message)
    }

    # 代码里翻译的 key 必须在 Keyed 里存在，否则界面上会直接显示 key 名。
    $sourceDir = Join-Path (Split-Path -Parent $Root) 'source'
    if (Test-Path -LiteralPath $sourceDir) {
        $usedKeys = @{}
        Get-ChildItem -LiteralPath $sourceDir -Recurse -Filter *.cs -File | ForEach-Object {
            $hits = Select-String -LiteralPath $_.FullName -Pattern '"([A-Za-z][A-Za-z0-9_]+)"\.Translate' -AllMatches
            foreach ($hit in $hits) {
                foreach ($m in $hit.Matches) {
                    $usedKeys[$m.Groups[1].Value] = $true
                }
            }
        }
        $missing = @($usedKeys.Keys | Where-Object { $zhKeys -notcontains $_ } | Sort-Object)
        Write-Host ("  代码里用到 $($usedKeys.Count) 个 UI key")
        foreach ($k in $missing) {
            Add-Error ("代码引用了 Keyed 里不存在的 key：" + $k)
        }
        if ($missing.Count -eq 0 -and $usedKeys.Count -gt 0) {
            Write-Host "  所有 UI key 都能在中文 Keyed 中找到" -ForegroundColor Green
        }
    }
}

Write-Host ""
Write-Host ("== 汇总：$($script:errors) 条错误，$($script:warnings) 条警告 ==") -ForegroundColor Cyan
if ($script:errors -gt 0) {
    exit 1
}
exit 0
