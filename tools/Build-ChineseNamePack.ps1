<#
    青的角色名称汉化补全 —— 中文姓名词库生成脚本
    ------------------------------------------------------------
    数据源：wainshine/Chinese-Names-Corpus（Apache-2.0）
            文件 Chinese_Names_Corpus/Chinese_Names_Corpus_Gender（120W）.txt
            格式 CSV：dict,sex   其中 sex ∈ {男, 女, 未知}

    处理：把「姓 + 名」拆开（识别常见复姓），按性别统计名字频次，
          取高频词输出成名称包需要的纯文本词库（每行一个词）。

    输出：
      <OutputDir>\last.txt         姓氏，按出现频次降序
      <OutputDir>\first_male.txt   男名（单字高频 + 双字高频）
      <OutputDir>\first_female.txt 女名（同上）

    用法：
      powershell -NoProfile -File .\tools\Build-ChineseNamePack.ps1
      powershell -NoProfile -File .\tools\Build-ChineseNamePack.ps1 -TopLast 400 -TopDoubleMale 3000 -TopDoubleFemale 3000

    默认规模（丰富档）：姓氏约 540（含复姓）、男名约 4000、女名约 3900。
#>
param(
    [string]$CorpusPath = (Join-Path $PSScriptRoot '..\_work\cn-names\names_gender_120w.txt'),
    [string]$OutputDir = (Join-Path $PSScriptRoot '..\QingNameZH\NamePacks\QING_ChineseNames'),
    [int]$TopLast = 500,
    [int]$TopSingle = 400,
    [int]$TopDoubleMale = 4091,
    [int]$TopDoubleFemale = 3584,
    [int]$MaxDuplicateNames = 100
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $CorpusPath)) {
    throw "语料文件不存在：$CorpusPath"
}

# 常见复姓：命中时姓取两个字，避免「欧阳明」被拆成「欧」+「阳明」
$COMPOUND = @(
    '欧阳', '司马', '上官', '诸葛', '东方', '皇甫', '尉迟', '公孙', '慕容', '长孙',
    '宇文', '司徒', '司空', '令狐', '夏侯', '端木', '独孤', '南宫', '西门', '轩辕',
    '百里', '呼延', '申屠', '太史', '万俟', '闻人', '赫连', '澹台', '公羊', '淳于',
    '单于', '即墨', '钟离', '闾丘', '颛孙', '亓官', '司寇', '巫马', '公西', '公良',
    '漆雕', '壤驷', '拓跋', '夹谷', '宰父', '谷梁', '段干', '东郭', '南门', '羊舌',
    '微生', '梁丘', '左丘', '东门', '第五', '公仪', '公乘', '公皙', '南荣', '东里',
    '东宫', '仲孙', '子车', '乐正', '鲜于', '闾丘', '王孙', '叔孙', '士孙', '谷利'
)

function Test-AllHan([string]$s) {
    foreach ($ch in $s.ToCharArray()) {
        if ([int]$ch -lt 0x4E00 -or [int]$ch -gt 0x9FFF) { return $false }
    }
    return $true
}

$sw = [System.Diagnostics.Stopwatch]::StartNew()
$lastCount = @{}
$maleSingle = @{}
$maleDouble = @{}
$femaleSingle = @{}
$femaleDouble = @{}
$valid = 0
$skipped = 0

foreach ($line in [System.IO.File]::ReadLines($CorpusPath)) {
    $t = $line.Trim()
    if ($t.Length -lt 3) { $skipped++; continue }

    $idx = $t.LastIndexOf(',')
    if ($idx -lt 1) { $skipped++; continue }

    $full = $t.Substring(0, $idx).Trim()
    $sex = $t.Substring($idx + 1).Trim()
    if ($sex -ne '男' -and $sex -ne '女') { $skipped++; continue }

    $lastLen = 1
    foreach ($c in $COMPOUND) {
        if ($full.StartsWith($c) -and $full.Length -gt 2) { $lastLen = 2; break }
    }

    if ($full.Length -le $lastLen) { $skipped++; continue }
    $last = $full.Substring(0, $lastLen)
    $given = $full.Substring($lastLen)
    if ($given.Length -lt 1 -or $given.Length -gt 2) { $skipped++; continue }
    if (-not (Test-AllHan $last) -or -not (Test-AllHan $given)) { $skipped++; continue }

    if ($lastCount.ContainsKey($last)) { $lastCount[$last]++ } else { $lastCount[$last] = 1 }

    if ($sex -eq '男') {
        if ($given.Length -eq 1) {
            if ($maleSingle.ContainsKey($given)) { $maleSingle[$given]++ } else { $maleSingle[$given] = 1 }
        }
        else {
            if ($maleDouble.ContainsKey($given)) { $maleDouble[$given]++ } else { $maleDouble[$given] = 1 }
        }
    }
    else {
        if ($given.Length -eq 1) {
            if ($femaleSingle.ContainsKey($given)) { $femaleSingle[$given]++ } else { $femaleSingle[$given] = 1 }
        }
        else {
            if ($femaleDouble.ContainsKey($given)) { $femaleDouble[$given]++ } else { $femaleDouble[$given] = 1 }
        }
    }

    $valid++
}
$sw.Stop()

Write-Host ("[词库] 语料 {0} 条有效 / {1} 条跳过，用时 {2:N1} 秒" -f $valid, $skipped, $sw.Elapsed.TotalSeconds)
Write-Host ("[词库] 姓氏去重 {0} / 男名单字 {1} / 男名双字 {2} / 女名单字 {3} / 女名双字 {4}" -f `
        $lastCount.Count, $maleSingle.Count, $maleDouble.Count, $femaleSingle.Count, $femaleDouble.Count)

function Get-TopKeys($table, [int]$n) {
    return @($table.GetEnumerator() | Sort-Object -Property Value -Descending | Select-Object -First $n | ForEach-Object { [string]$_.Key })
}

# 叠字名（婷婷、明明、伟伟）在语料里频次极高，不限制的话双字名会清一色叠字。
# 保留前 N 个够用，其余让位给「志强」「海燕」这类常见双字名。
function Split-Duplicates($list, [int]$maxDup) {
    $dup = New-Object 'System.Collections.Generic.List[string]'
    $normal = New-Object 'System.Collections.Generic.List[string]'
    foreach ($s in $list) {
        if ($s.Length -eq 2 -and $s.Substring(0, 1) -eq $s.Substring(1, 1)) { $dup.Add($s) }
        else { $normal.Add($s) }
    }
    $out = New-Object 'System.Collections.Generic.List[string]'
    foreach ($s in $normal) { $out.Add($s) }
    $take = [Math]::Min($maxDup, $dup.Count)
    for ($i = 0; $i -lt $take; $i++) { $out.Add($dup[$i]) }
    return , $out
}

# 姓氏：只取单字与复姓，按频次降序
# 黑名单是语料里被误拆或容易读成普通字的用字（多见于少数民族名与昵称），排掉更自然
$LAST_BLACKLIST = @('阿', '玉', '豆', '羊', '仁', '双', '寿', '德', '延', '从', '普', '密',
                    '扬', '候', '子', '公', '紫', '刑', '历', '太', '可', '寻', '别', '盘')
$lasts = @(Get-TopKeys $lastCount ($TopLast + $LAST_BLACKLIST.Count) | Where-Object { $LAST_BLACKLIST -notcontains $_ } | Select-Object -First $TopLast)

# 语料覆盖面有限，补一批常见复姓，让「欧阳」「司马」这类姓也能出现（自动去重）
$EXTRA_COMPOUND = @(
    '长孙', '独孤', '西门', '轩辕', '太史', '万俟', '澹台', '淳于', '即墨', '闾丘',
    '颛孙', '亓官', '司寇', '公西', '漆雕', '壤驷', '拓跋', '夹谷', '宰父', '谷梁',
    '东郭', '南门', '羊舌', '微生', '东门', '第五', '公仪', '公乘', '公皙', '南荣',
    '东里', '东宫', '仲孙', '子车', '叔孙', '令狐', '太叔', '宗政', '完颜'
)
foreach ($c in $EXTRA_COMPOUND) {
    if ($lasts -notcontains $c) { $lasts += $c }
}

# 名字：排掉明显不雅 / 负面用字，避免「病死」这类组合
$BAD_CHARS = '死病死尸鬼妖魔奸淫贱娼妓毒赌偷盗贼匪乞蠢傻呆疯癫残废瘸瞎聋哑屎尿屁粪蛆蝇蛇鼠蚁亡丧凶煞祸灾瘟疫癌瘤疮'.ToCharArray()
function Test-BadName([string]$s) {
    foreach ($ch in $s.ToCharArray()) {
        if ($BAD_CHARS -contains $ch) { return $true }
    }
    return $false
}
function Get-CleanTopKeys($table, [int]$n) {
    return @(Get-TopKeys $table ($n * 2) | Where-Object { -not (Test-BadName $_) } | Select-Object -First $n)
}

# 名字：单字与双字分别取 Top N，再合并 —— 纯按频次取会让结果清一色双字名
$maleDoubleList = Split-Duplicates (Get-CleanTopKeys $maleDouble $TopDoubleMale) $MaxDuplicateNames
$femaleDoubleList = Split-Duplicates (Get-CleanTopKeys $femaleDouble $TopDoubleFemale) $MaxDuplicateNames
$maleNames = @(Get-CleanTopKeys $maleSingle $TopSingle) + @($maleDoubleList)
$femaleNames = @(Get-CleanTopKeys $femaleSingle $TopSingle) + @($femaleDoubleList)

if (-not (Test-Path -LiteralPath $OutputDir)) {
    [void](New-Item -ItemType Directory -Path $OutputDir -Force)
}

$utf8NoBom = New-Object System.Text.UTF8Encoding $false
[System.IO.File]::WriteAllLines((Join-Path $OutputDir 'last.txt'), $lasts, $utf8NoBom)
[System.IO.File]::WriteAllLines((Join-Path $OutputDir 'first_male.txt'), $maleNames, $utf8NoBom)
[System.IO.File]::WriteAllLines((Join-Path $OutputDir 'first_female.txt'), $femaleNames, $utf8NoBom)

Write-Host ("[词库] 已写入 {0}：姓氏 {1} / 男名 {2} / 女名 {3}" -f $OutputDir, $lasts.Count, $maleNames.Count, $femaleNames.Count)
Write-Host ("[词库] 样例 —— 姓氏：{0}" -f (($lasts | Select-Object -First 12) -join ' '))
Write-Host ("[词库] 样例 —— 男名：{0}" -f (($maleNames | Select-Object -First 12) -join ' '))
Write-Host ("[词库] 样例 —— 女名：{0}" -f (($femaleNames | Select-Object -First 12) -join ' '))
