<#
    青的角色名称汉化补全 —— 名称包合并脚本
    ------------------------------------------------------------
    把 _work\translated（人工精翻）与 _work\auto（音译引擎产物）
    合并成两个最终名称包：

      QingNameZH\NamePacks\QING_Names\  \names.csv   人的名字（基础姓名包）
      QingNameZH\NamePacks\QING_Places\ \names.csv   地名/组织/机械/天体（基础地名与组织包）

    分流规则（按来源文件名，$PLACE_SOURCES 里的是地名包，其余全部进姓名包）：
      Places ← Business / Celestial / CelestialAffix / EmpireTown / OutlanderTown / Mech_Unisex
      Names  ← First_* / Last* / Nick* / solid_* / Imperial_* / Creepjoiner_* / Nick_Unisex_*

    合并规则：
      1. 人工精翻优先，引擎产物只补缺口。
      2. 包内同一 key 命中多次时「先出现的胜出」，差异记入冲突报告。
      3. 跨包同名 key 必须同译：先看裁决表，否则以姓名包为准同步到地名包。
      4. key/value 含逗号或引号时用双引号包裹（游戏侧 CsvLineParser 支持）。
      5. 输出 UTF-8 无 BOM。

    用法：
      powershell -NoProfile -File .\tools\Build-NamePack.ps1
      powershell -NoProfile -File .\tools\Build-NamePack.ps1 -WhatIf
#>
param(
    [string]$HandDir = (Join-Path $PSScriptRoot '..\_work\translated'),
    [string]$AutoDir = (Join-Path $PSScriptRoot '..\_work\auto'),
    [string]$PackagesRoot = (Join-Path $PSScriptRoot '..\QingNameZH\NamePacks'),
    [string]$ReportFile = (Join-Path $PSScriptRoot '..\_work\conflict-report.txt'),
    [switch]$WhatIf
)

$ErrorActionPreference = 'Stop'

# 这些来源文件属于「地名与组织包」，其余全部属于「基础姓名包」
$PLACE_SOURCES = @('Business', 'Celestial', 'CelestialAffix', 'EmpireTown', 'OutlanderTown', 'Mech_Unisex')

# 包标识 → 目标目录名（目录名会作为名称包 id 的后半段，改名等于换包）
$PACKS = [ordered]@{
    'Names'  = 'QING_Names'
    'Places' = 'QING_Places'
}

function Get-PackOf([string]$fileName) {
    $base = [System.IO.Path]::GetFileNameWithoutExtension($fileName)
    if ($PLACE_SOURCES -contains $base) { return 'Places' }
    return 'Names'
}

function Read-CsvPairs([string]$dir) {
    $rows = New-Object 'System.Collections.Generic.List[object]'
    if (-not (Test-Path -LiteralPath $dir)) { return $rows }
    foreach ($csv in (Get-ChildItem -LiteralPath $dir -Filter '*.csv' -File | Sort-Object Name)) {
        $pack = Get-PackOf $csv.BaseName
        foreach ($line in [System.IO.File]::ReadAllLines($csv.FullName)) {
            $t = $line.Trim()
            if ($t.Length -eq 0 -or $t.StartsWith('#')) { continue }
            $idx = $t.IndexOf(',')
            if ($idx -le 0) { continue }
            $k = $t.Substring(0, $idx).Trim().Trim('"')
            $v = $t.Substring($idx + 1).Trim().Trim('"')
            if ($k.Length -gt 0 -and $v.Length -gt 0) {
                $rows.Add([pscustomobject]@{ Key = $k; Value = $v; From = $csv.Name; Pack = $pack })
            }
        }
    }
    return $rows
}

$hand = Read-CsvPairs $HandDir
$auto = Read-CsvPairs $AutoDir
Write-Host ("[合并] 人工 {0} 行 / 引擎 {1} 行" -f $hand.Count, $auto.Count)

$maps = @{
    Names  = [ordered]@{}
    Places = [ordered]@{}
}
$conflicts = New-Object 'System.Collections.Generic.List[string]'
$handWins = @{ Names = 0; Places = 0 }
$autoWins = @{ Names = 0; Places = 0 }

foreach ($row in $hand) {
    $target = $maps[$row.Pack]
    if ($target.Contains($row.Key)) {
        if ($target[$row.Key] -ne $row.Value) {
            $conflicts.Add(("[{0}] 人工冲突: {1}  保留={2}  忽略[{3}]={4}" -f $row.Pack, $row.Key, $target[$row.Key], $row.From, $row.Value))
        }
        continue
    }
    $target[$row.Key] = $row.Value
    $handWins[$row.Pack]++
}

foreach ($row in $auto) {
    $target = $maps[$row.Pack]
    if ($target.Contains($row.Key)) { continue }   # 人工已覆盖，引擎不反扑
    $target[$row.Key] = $row.Value
    $autoWins[$row.Pack]++
}

# =====================================================================
# 跨类别裁决表
# 同一个英文 key 可能同时出现在「姓氏池 / 首名池 / 绰号池 / 星名池」，
# 两个包各自是独立的 key→value 映射，必须保证同名同译。
# 原则：随机名池以人名为主 → 优先采用「人名/姓氏音译」；
#       只有在人名完全不可能出现（如 Snuff、Bristle 这类纯绰号）时才取意译。
# =====================================================================
$OVERRIDE = @{
    'New'        = '新'
    'Australis'  = '南冕'
    'Media'      = '梅迪亚'
    'Major'      = '大'
    'Ultimate'   = '终极'
    'White'      = '怀特'
    'Antonina'   = '安东妮娜'
    'Valentin'   = '瓦伦丁'
    'Justin'     = '贾斯汀'
    'Kelly'      = '凯莉'
    'Rose'       = '罗丝'
    'Salazar'    = '萨拉查'
    'Vega'       = '维加'
    'Stout'      = '斯陶特'
    'Gross'      = '格罗斯'
    'Bristle'    = '鬃毛'
    'Ash'        = '阿什'
    'Gray'       = '格雷'
    'Hunter'     = '亨特'
    'Slate'      = '斯莱特'
    'Wolf'       = '沃尔夫'
    'Lynch'      = '林奇'
    'Snuff'      = '熄灭'
    'Best'       = '贝斯特'
    'Holland'    = '荷兰'
    'Van Alphen' = '范阿尔彭'
    'Darling'    = '达林'
    'Luxemburg'  = '卢森堡'
    'Skirata'    = '斯基拉塔'
}

$overrideApplied = 0
foreach ($key in $OVERRIDE.Keys) {
    $val = $OVERRIDE[$key]
    foreach ($packName in $PACKS.Keys) {
        $target = $maps[$packName]
        if (-not $target.Contains($key)) { continue }   # 两个包都没这条就不硬塞
        if ($target[$key] -ne $val) {
            $target[$key] = $val
            $overrideApplied++
        }
    }
}
Write-Host ("[合并] 裁决表生效 {0} 处（跨池同名统一译法）" -f $overrideApplied)

# 跨包同名一致性：裁决表没覆盖到的，以「姓名包」为准同步到「地名包」
$crossConflicts = New-Object 'System.Collections.Generic.List[string]'
foreach ($key in $maps['Names'].Keys) {
    if (-not $maps['Places'].Contains($key)) { continue }
    $nv = $maps['Names'][$key]
    $pv = $maps['Places'][$key]
    if ($nv -ne $pv) {
        $crossConflicts.Add(("跨包同名: {0}  姓名包={1}  地名包={2} → 统一为 {1}" -f $key, $nv, $pv))
        $maps['Places'][$key] = $nv
    }
}
if ($crossConflicts.Count -gt 0) {
    Write-Host ("[合并] 跨包同名 {0} 条，已按姓名包统一" -f $crossConflicts.Count)
}

# 写出两个包
$utf8NoBom = New-Object System.Text.UTF8Encoding $false
$summary = New-Object 'System.Collections.Generic.List[string]'

foreach ($packName in $PACKS.Keys) {
    $map = $maps[$packName]
    $dirName = $PACKS[$packName]
    $outFile = Join-Path (Join-Path $PackagesRoot $dirName) 'names.csv'

    $sb = New-Object System.Text.StringBuilder
    foreach ($entry in $map.GetEnumerator()) {
        $kk = [string]$entry.Key
        $vv = [string]$entry.Value
        if ([string]::IsNullOrEmpty($kk) -or [string]::IsNullOrEmpty($vv)) { continue }
        if ($kk.Contains(',') -or $kk.Contains('"')) { $kk = '"' + $kk.Replace('"', '""') + '"' }
        if ($vv.Contains(',') -or $vv.Contains('"')) { $vv = '"' + $vv.Replace('"', '""') + '"' }
        [void]$sb.AppendLine($kk + ',' + $vv)
    }

    if ($WhatIf) {
        Write-Host ("[合并] WhatIf：{0} 将写入 {1} 行 -> {2}" -f $dirName, $map.Count, $outFile)
    }
    else {
        $dir = Split-Path -Parent $outFile
        if (-not (Test-Path -LiteralPath $dir)) { [void](New-Item -ItemType Directory -Path $dir -Force) }
        [System.IO.File]::WriteAllText($outFile, $sb.ToString(), $utf8NoBom)
        Write-Host ("[合并] {0}：{1} 行 -> {2}（{3} 字节）" -f $dirName, $map.Count, $outFile, (Get-Item -LiteralPath $outFile).Length)
    }

    $summary.Add(("[{0}] 合计 {1} 行（人工 {2} / 引擎 {3}）" -f $dirName, $map.Count, $handWins[$packName], $autoWins[$packName]))
}

# 冲突报告（两个包合并写一份）
$reportLines = New-Object 'System.Collections.Generic.List[string]'
foreach ($l in $summary) { $reportLines.Add($l) }
$reportLines.Add('')
if ($conflicts.Count -gt 0) { foreach ($l in $conflicts) { $reportLines.Add($l) } }
if ($crossConflicts.Count -gt 0) { foreach ($l in $crossConflicts) { $reportLines.Add($l) } }

if (-not $WhatIf) {
    $reportDir = Split-Path -Parent $ReportFile
    if ($reportDir -and -not (Test-Path -LiteralPath $reportDir)) { [void](New-Item -ItemType Directory -Path $reportDir -Force) }
    [System.IO.File]::WriteAllText($ReportFile, ($reportLines -join "`r`n"), $utf8NoBom)
}

Write-Host ("[合并] 包内人工冲突 {0} 条 / 跨包同名 {1} 条，详见 {2}" -f $conflicts.Count, $crossConflicts.Count, $ReportFile)
foreach ($l in $summary) { Write-Host ("[合并] " + $l) }
