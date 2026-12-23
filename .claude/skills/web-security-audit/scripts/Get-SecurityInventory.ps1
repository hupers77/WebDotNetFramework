<#
.SYNOPSIS
  WebDotNetFramework로 만든 업무 저장소에서 "빠짐없이 볼 목록"을 뽑는다 (업무 SP, 화면 경로, 첨부, 설정, 고친 프레임워크 파일).

.DESCRIPTION
  Invoke-SourceScan.ps1은 위험한 모양의 줄을 찾고, 이 스크립트는 점검할 대상 전체를 표로 만든다.
  표의 "먼저 볼 것"은 글자만 보고 붙인 후보다. 비어 있어도 안전하다는 뜻이 아니므로 표의 모든 줄을 사람이(또는 Claude가) 확인한다.
  소스는 읽기만 하고 DB나 서버에 접속하지 않는다. PowerShell 5.1과 PowerShell 7에서 동작한다.

.PARAMETER Path
  업무 저장소 폴더. 기본은 현재 폴더.
.PARAMETER OutFile
  결과 Markdown. 기본 ./security-scan/inventory.md
.PARAMETER FrameworkRef
  비교할 프레임워크 태그. 기본은 Directory.Build.props의 <Version>으로 만든 fw-v태그.
.PARAMETER IncludeFramework
  프레임워크 SP와 화면(FW, LOG, Sys 등)도 표에 넣는다 (프레임워크 저장소를 점검할 때).

.EXAMPLE
  pwsh -File Get-SecurityInventory.ps1 -Path C:\src\gate-portal
#>
[CmdletBinding()]
param(
    [string]$Path = '.',
    [string]$OutFile = './security-scan/inventory.md',
    [string]$FrameworkRef = '',
    [switch]$IncludeFramework
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

$root = (Resolve-Path -LiteralPath $Path).ProviderPath.TrimEnd('\', '/')
if (-not (Test-Path -LiteralPath (Join-Path $root 'db/Portal.Database'))) { throw "db/Portal.Database가 없습니다. WebDotNetFramework로 만든 저장소에서 실행하세요: $root" }

$fwSchemas = @('FW', 'LOG')
$fwAreas = @('Board', 'Dash', 'Log', 'Ptn', 'Rpt', 'Sys')
$fwScripts = '^src/Portal\.Web/wwwroot/js/(fw[^/]*\.js|login-encrypt\.js|(board|dash|log|my|ptn|rpt|sys)/)'
# 프레임워크 소유 경로 (docs/handover/04-new-business-repo.md 4장). Program.cs와 시드 등록 파일은 업무가 줄을 더하는 공유 접점이라 따로 표시한다
$fwOwned = @('src/Portal.Core', 'src/Portal.Data', 'src/Portal.Security', 'src/Portal.Infrastructure', 'src/Portal.Framework.Web', 'src/Portal.Worker',
             'src/Portal.Web', 'db/Portal.Database', 'db/seed/FW', 'tests', '.claude/skills/web-security-audit')

# 업무가 파일을 더해도 안 되는 폴더
$fwOnly = '\t(src/Portal\.(Core|Data|Security|Infrastructure|Framework\.Web|Worker)/|db/Portal\.Database/(FW|LOG)/|db/seed/FW/)'

$ic = [System.Text.RegularExpressions.RegexOptions]'IgnoreCase, CultureInvariant'
$icm = [System.Text.RegularExpressions.RegexOptions]'IgnoreCase, CultureInvariant, Multiline'
function Test-Rx([string]$text, [string]$pattern) { return [regex]::IsMatch($text, $pattern, $icm) }
function Read-Text([string]$file) { return [System.IO.File]::ReadAllText($file) }
function Get-Rel([string]$file) { return $file.Substring($root.Length).TrimStart('\', '/').Replace('\', '/') }
function Get-Sources([string]$dir, [string]$filter) {
    $full = Join-Path $root $dir
    if (-not (Test-Path -LiteralPath $full)) { return @() }
    return @(Get-ChildItem -LiteralPath $full -Recurse -File -Filter $filter | Where-Object { (Get-Rel $_.FullName) -notmatch '(^|/)(bin|obj|node_modules|lib)/' } | Sort-Object FullName)
}

$md = New-Object System.Text.StringBuilder
function Add-Line([string]$text = '') { [void]$md.AppendLine($text) }
function Format-Cell([string]$text) { return $text.Replace('|', '\|') }

# ---------------------------------------------------------------- 1. 프레임워크 버전
$version = ''
$props = Join-Path $root 'Directory.Build.props'
if ((Test-Path -LiteralPath $props) -and ((Read-Text $props) -match '<Version>([^<]+)</Version>')) { $version = $Matches[1] }
if (-not $FrameworkRef -and $version) { $FrameworkRef = "fw-v$version" }

Add-Line '# 업무 저장소 보안 점검 대상 목록 (자동)'
Add-Line
Add-Line '- 표의 **모든 줄**을 확인한다. "먼저 볼 것"은 순서를 정하는 후보일 뿐, 비어 있어도 안전하다는 뜻이 아니다.'
Add-Line "- 시각: $(Get-Date -Format 'yyyy-MM-dd HH:mm')"
Add-Line
Add-Line '## 1. 프레임워크 버전과 고친 파일'
Add-Line
Add-Line "- 반영된 버전(``Directory.Build.props``): $(if ($version) { $version } else { '찾지 못함' })"

$refOk = $false
$hasGit = [bool](Get-Command git -ErrorAction SilentlyContinue)
# git이 stderr에 쓰는 안내를 PowerShell 5.1이 오류로 바꾸지 않게 이 구간만 계속 진행으로 둔다
$ErrorActionPreference = 'Continue'
if ($hasGit -and $FrameworkRef) {
    & git -C $root rev-parse --verify --quiet "$FrameworkRef^{commit}" 2>$null | Out-Null
    $refOk = ($LASTEXITCODE -eq 0)
}
$changed = @()
if ($refOk) { $changed = @(& git -C $root -c core.quotepath=false diff --no-renames --name-status --diff-filter=AMD $FrameworkRef -- $fwOwned 2>$null | Where-Object { $_ -and ($_ -notmatch '^A' -or $_ -match $fwOnly) }) }
$ErrorActionPreference = 'Stop'
if ($refOk) {
    Add-Line "- ``$FrameworkRef``와 비교해 이 저장소에서 달라진 프레임워크 파일: $($changed.Count)개"
    foreach ($c in $changed) {
        $parts = $c -split "`t", 2
        $note = ''
        if ($parts[1] -match 'Program\.cs$|appsettings[^/]*\.json$|Scripts/|\.sqlproj$|\.csproj$') { $note = ' (공유 접점: 더한 줄만 있는지 확인)' }
        Add-Line "  - $(if ($parts[0] -eq 'D') { '지움' } elseif ($parts[0] -eq 'A') { '더함' } else { '바꿈' }) ``$($parts[1])``$note"
    }
} else {
    Add-Line "- **비교 못 함**: 태그 ``$FrameworkRef``가 이 저장소에 없다. ``git fetch framework --tags`` 뒤 다시 실행하거나 ``-FrameworkRef``로 정한다."
}
Add-Line

# ---------------------------------------------------------------- 2. SP
$commentRx = New-Object System.Text.RegularExpressions.Regex('--[^\n]*|/\*.*?\*/', [System.Text.RegularExpressions.RegexOptions]::Singleline)
$callers = @{}
foreach ($f in (Get-Sources 'src' '*.cs')) {
    foreach ($m in [regex]::Matches((Read-Text $f.FullName), '\b([A-Za-z_]\w*)\.(USP_\w+)')) {
        $key = $m.Value.ToUpperInvariant()
        if (-not $callers.ContainsKey($key)) { $callers[$key] = New-Object System.Collections.Generic.List[string] }
        if (-not $callers[$key].Contains($f.Name)) { $callers[$key].Add($f.Name) }
    }
}

$procs = New-Object System.Collections.Generic.List[object]
$exceptions = New-Object System.Collections.Generic.List[string]
foreach ($f in (Get-Sources 'db/Portal.Database' '*.sql')) {
    $rel = Get-Rel $f.FullName
    if ($rel -notmatch '^db/Portal\.Database/([^/]+)/StoredProcedures/') { continue }
    $schema = $Matches[1]
    if (-not $IncludeFramework -and $fwSchemas -contains $schema) { continue }
    $text = Read-Text $f.FullName
    foreach ($m in [regex]::Matches($text, '(?m)^\s*--\s*SECURITY-OK\(([^)]+)\):?[ \t]*([^\r\n]*)')) { $exceptions.Add("| ``$rel`` | $($m.Groups[1].Value) | $(Format-Cell $m.Groups[2].Value.Trim()) |") }
    $sql = $commentRx.Replace($text, ' ')
    # 파라미터 선언부는 이름을 찾는 데만, 본문은 조건을 찾는 데만 쓴다
    $split = [regex]::Match($sql, '(?im)^\s*AS\s*(BEGIN\b|\r?$)')
    $head = $sql; $body = $sql
    if ($split.Success) { $head = $sql.Substring(0, $split.Index); $body = $sql.Substring($split.Index) }
    $ids = @([regex]::Matches($head, '@P_(\w+_(?:ID|NO|CD|KEY|SEQ)S?|\w*(?:LIST|ITEMS|KEYS|IDS))\b', $ic) | ForEach-Object { $_.Groups[1].Value } |
        Where-Object { @('USER_ID', 'LANG_CD', 'PAGE_NO', 'SORT_NO') -notcontains $_ } | Select-Object -Unique)
    $name = [System.IO.Path]::GetFileNameWithoutExtension($f.Name)
    $procs.Add([pscustomobject]@{
        Name = "$schema.$name"
        Target = "$schema." + ($name -replace '^USP_', '' -replace '_(GET_LIST|GET_TREE|GET|SAVE|DEL|EXEC)$', '')
        IsList = ($name -match '_GET_(LIST|TREE)$')
        Ids = $ids
        Writes = (Test-Rx $body '\b(INSERT\s+INTO|INSERT\s+\[?\w+\]?\.|UPDATE\s|DELETE\s|MERGE\s)')
        Scope = (Test-Rx $body 'UFN_DATA_SCOPE')
        Own = (@([regex]::Matches($body, '(?<![@\w])\[?(\w+)\]?\s*(=|<>)\s*@P_USER_ID\b', $ic) | Where-Object { $_.Groups[1].Value -ne 'UPD_ID' }).Count -gt 0)
        FileParam = (Test-Rx $head '@P_\w*(FILE|IMAGE)_GROUP_ID\b')
        Record = (Test-Rx $body '@P_RECORD_GROUP_ID\s*=|\[?FW\]?\.\[?TB_FILE_GROUP\]?')
        Confirm = (Test-Rx $body 'USP_FILE_GROUP_CONFIRM_EXEC')
        FwWrite = (Test-Rx $body '\b(INSERT(\s+INTO)?|UPDATE|MERGE(\s+INTO)?|DELETE(\s+FROM)?)\s+\[?(FW|LOG)\]?\.')
        Dynamic = (Test-Rx $body '\bsp_executesql\b|\bEXEC(UTE)?\s*\(')
        Callers = $(if ($callers.ContainsKey("$schema.$name".ToUpperInvariant())) { $callers["$schema.$name".ToUpperInvariant()] -join ', ' } else { '' })
    })
}
$scoped = @{}
foreach ($p in $procs) { if ($p.Scope) { $scoped[$p.Target] = $true } }

Add-Line "## 2. SP ($($procs.Count)개)"
Add-Line
Add-Line '한 대상(예: 반출 신청)의 목록·한 건 조회·저장·삭제가 나란히 나온다. 같은 대상 안에서 "누구 것까지 볼 수 있나" 조건이 서로 같은지 견준다.'
Add-Line
Add-Line '| SP | 쓰기 | 받는 ID | 데이터 범위 | 본인 조건 | 부르는 곳 | 먼저 볼 것 |'
Add-Line '| --- | --- | --- | --- | --- | --- | --- |'
$flagCount = 0
foreach ($p in ($procs | Sort-Object Target, Name)) {
    $flags = @()
    if (-not $p.Scope -and $scoped.ContainsKey($p.Target)) { $flags += '**같은 대상의 다른 SP에는 있는 데이터 범위가 없음**' }
    elseif (@($p.Ids).Count -gt 0 -and -not $p.Scope -and -not $p.Own) { $flags += 'ID를 받는데 범위·본인 조건 없음' }
    if ($p.FileParam -and $p.Writes -and -not $p.Record) { $flags += '첨부 묶음 저장에 `@P_RECORD_GROUP_ID` 없음' }
    if ($p.FwWrite -and $fwSchemas -notcontains ($p.Name -split '\.')[0]) { $flags += '프레임워크 표에 직접 씀' }
    if ($p.Dynamic) { $flags += '동적 SQL' }
    if (-not $p.Callers) { $flags += 'C#에서 부르는 곳 없음(작업·다른 SP·안 쓰는 SP인지)' }
    if ($flags.Count -gt 0) { $flagCount++ }
    Add-Line "| $($p.Name) | $(if ($p.Writes) { 'Y' }) | $(@($p.Ids) -join ', ') | $(if ($p.Scope) { 'Y' }) | $(if ($p.Own) { 'Y' }) | $($p.Callers) | $($flags -join '<br>') |"
}
Add-Line

Add-Line "### 예외로 둔 SP (SECURITY-OK, $($exceptions.Count)건)"
Add-Line
if ($exceptions.Count -eq 0) { Add-Line '- 없음' } else { Add-Line '이유가 사실인지 코드로 확인한다.'; Add-Line; Add-Line '| 파일 | 규칙 | 이유 |'; Add-Line '| --- | --- | --- |'; foreach ($e in $exceptions) { Add-Line $e } }
Add-Line

# ---------------------------------------------------------------- 3. 화면 경로
$actions = New-Object System.Collections.Generic.List[object]
foreach ($f in (Get-Sources 'src' '*Controller.cs')) {
    $rel = Get-Rel $f.FullName
    $isFw = ($rel -match '^src/Portal\.(Core|Data|Security|Infrastructure|Framework\.Web|Worker)/') -or ($rel -match '^src/Portal\.Web/Controllers/') -or
            ($rel -match '^src/Portal\.Web/Areas/([^/]+)/' -and $fwAreas -contains $Matches[1])
    if ($isFw -and -not $IncludeFramework) { continue }
    $attrs = ''; $classAttrs = ''
    foreach ($line in [System.IO.File]::ReadAllLines($f.FullName)) {
        $t = $line.Trim()
        if ($t -eq '' -or $t.StartsWith('//')) { continue }
        if ($t -match '^\[') { $attrs += $t; if ($t -match '\]\s*(//.*)?$') { continue } }
        if ($t -match '\bclass\s+\w+') { $classAttrs = $attrs; $attrs = ''; continue }
        if ($t -match '^(\[.*\]\s*)?public\s+(?!const|static|override)(async\s+)?[\w<>,\[\]\?\. ]*?(\w+)\s*\(' ) {
            $method = $Matches[3]
            $verb = $(if ($attrs -match 'Http(Get|Post|Put|Delete|Patch)') { $Matches[1].ToUpperInvariant() } else { '' })
            $func = $(if ($attrs -match 'Func\(([^)]*)\)') { $Matches[1] -replace '^FuncCodes\.', '' } else { '' })
            $flags = @()
            if ("$classAttrs$attrs" -match 'AllowAnonymous') { $flags += '로그인 없이 열림' }
            elseif ("$classAttrs$attrs" -match 'AuthenticatedOnly') { $flags += '로그인만 확인' }
            elseif ("$classAttrs$attrs" -match 'ProgramFromData') { $flags += '권한을 Action이 직접 확인' }
            elseif ("$classAttrs$attrs" -notmatch 'Program\(') { $flags += '`[Program]` 없음(기본 거부)' }
            if ($verb -eq 'POST' -and -not $func -and $flags.Count -eq 0) { $flags += 'POST인데 `[Func]`가 없어 읽기 권한으로 됨' }
            if ($verb -eq 'GET' -and $method -match '^(Save|Update|Delete|Create|Approve|Cancel|Send|Set|Remove)') { $flags += 'GET으로 바꾸는 이름' }
            if ($verb -eq '' -and $method -ne 'Index') { $flags += 'HTTP 메서드 지정 없음(화면 Action이 아니면 확인)' }
            if ("$classAttrs$attrs" -match 'IgnoreAntiforgeryToken') { $flags += 'CSRF 검사 뺌' }
            $actions.Add([pscustomobject]@{ File = $rel; Method = $method; Verb = $verb; Func = $func; Flags = ($flags -join '<br>') })
            $attrs = ''
        } elseif ($t -notmatch '^\[') { $attrs = '' }
    }
}
Add-Line "## 3. 화면 경로 ($($actions.Count)개)"
Add-Line
Add-Line '| Controller | Action | 메서드 | 기능 권한 | 먼저 볼 것 |'
Add-Line '| --- | --- | --- | --- | --- |'
foreach ($a in $actions) { Add-Line "| $([System.IO.Path]::GetFileNameWithoutExtension($a.File)) | $($a.Method) | $($a.Verb) | $($a.Func) | $($a.Flags) |" }
Add-Line

# ---------------------------------------------------------------- 4. 첨부·설정·화면 스크립트
Add-Line '## 4. 첨부의 기록 단위 권한'
Add-Line
$confirmers = @($procs | Where-Object { $_.Confirm })
Add-Line "- 첨부 묶음을 확정하는 SP: $(if ($confirmers.Count) { ($confirmers | ForEach-Object { $_.Name }) -join ', ' } else { '없음' })"
$registered = @()
foreach ($f in (Get-Sources 'src' '*.cs')) {
    if ((Get-Rel $f.FullName) -match '^src/Portal\.Infrastructure/') { continue }
    $text = Read-Text $f.FullName
    $registered += @([regex]::Matches($text, 'AddFileGroupAccessSp\(\s*([^,]+),\s*([^)]+)\)') | ForEach-Object { "$($_.Groups[1].Value.Trim()) → $($_.Groups[2].Value.Trim())" })
    if ($text -match 'class\s+(\w+)[^{]*\bIFileGroupAccessPolicy\b') { $registered += "정책 클래스 $($Matches[1])" }
}
Add-Line "- 등록한 권한 확인: $(if ($registered.Count) { $registered -join ', ' } else { '**없음**' })"
Add-Line '- 확정 SP가 넘기는 프로그램 ID마다 등록이 있어야 한다. 모두 등록했으면 `FILE.RECORD_VIEW_STRICT`를 `Y`로 둔다(DB의 현재 값은 설정 화면에서 확인).'
Add-Line

$places = New-Object System.Collections.Generic.List[string]
function Add-Place([string]$dir, [string]$filter, [string]$pattern, [string]$why, [string]$skip) {
    foreach ($f in (Get-Sources $dir $filter)) {
        $rel = Get-Rel $f.FullName
        if ($skip -and $rel -match $skip) { continue }
        $n = 0
        foreach ($line in [System.IO.File]::ReadAllLines($f.FullName)) { $n++; if ([regex]::IsMatch($line, $pattern, $ic)) { $places.Add("- ``${rel}:$n`` $why") } }
    }
}
$fwCode = $(if ($IncludeFramework) { '' } else { '^src/Portal\.(Core|Data|Security|Infrastructure|Framework\.Web|Worker)/|^src/Portal\.Web/(Controllers|Infrastructure|Services|Models)/|^src/Portal\.Web/Areas/(' + ($fwAreas -join '|') + ')/' })
Add-Place 'src/Portal.Web/wwwroot/js' '*.js' '\bfetch\s*\(|XMLHttpRequest' '`fw.ajax`를 쓰지 않는 호출. `X-Portal-User`와 CSRF 토큰을 붙이는지' $(if ($IncludeFramework) { '' } else { $fwScripts })
Add-Place 'src' '*.cs' 'new\s+SqlCommand|CommandType\.Text|\bExecuteSqlRaw' 'SP를 거치지 않는 SQL' $fwCode
Add-Place 'src' '*.cs' 'new\s+HttpClient\s*\(|IHttpClientFactory' '공통 송신 기능을 거치지 않는 외부 호출(SSRF 차단·https 확인)' $fwCode
Add-Place 'src' '*.cs' 'Get(String)?(Async)?\(\s*"[A-Z_.]*(PWD|PASSWORD|SECRET|KEY)[A-Z_]*"' '비밀값 설정은 `GetProtected`로 읽는지' $fwCode
Add-Place 'src' 'appsettings*.json' 'Encrypt\s*=\s*(False|No|Optional)' 'DB 통신 암호화를 끔' ''
Add-Place 'src' 'appsettings*.json' '"AllowedHosts"\s*:\s*"\*"' '모든 호스트 이름 허용. 운영 설정에서 실제 이름으로 좁혔는지' ''
Add-Line "## 5. 그 밖에 볼 곳 ($($places.Count)곳)"
Add-Line
if ($places.Count -eq 0) { Add-Line '- 없음' } else { foreach ($p in $places) { Add-Line $p } }

$dir = Split-Path -Parent $OutFile
if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir | Out-Null }
$outPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutFile)
[System.IO.File]::WriteAllText($outPath, $md.ToString(), (New-Object System.Text.UTF8Encoding $true))

Write-Host "프레임워크 $(if ($refOk) { "$FrameworkRef, 바뀐 프레임워크 파일 $($changed.Count)개" } else { "태그 $FrameworkRef 없음(비교 못 함)" })"
Write-Host "SP $($procs.Count)개(먼저 볼 것 ${flagCount}개), 화면 경로 $($actions.Count)개, 그 밖에 $($places.Count)곳"
Write-Host "목록: $outPath"
if ($procs.Count -eq 0 -and $actions.Count -eq 0) { Write-Host '업무 SP와 화면이 없습니다. 프레임워크 저장소를 점검하려면 -IncludeFramework를 붙이세요.' }
