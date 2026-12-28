# 보안 점검 결과를 업무 저장소에 반영하는 방법

> 1~6장은 2026-10 점검(`fw-v1.2.0`, 6장 점검 skill은 `fw-v1.20.1`에서 보강), 7장은 2026-12 점검 조치(`fw-v1.10.0`~`fw-v1.14.0`), 8장은 세션·업로드 보완(`fw-v1.15.0`~`fw-v1.16.0`), 9장은 업무 기록 첨부의 기록 단위 권한(`fw-v1.17.0`), 10장은 권한 주기와 세션 수명 보완(`fw-v1.18.0`), 11장은 종합 점검 2차 조치(`fw-v1.19.0`), 12장은 SP 보안 규칙 테스트(`fw-v1.20.0`), 13장은 SSO 연동(`fw-v1.21.0`)입니다.
> 반영 순서와 개발 서버 통합 테스트 확인 항목은 모든 버전을 합쳐 [이관 문서 05](../handover/05-apply-and-integration-test.md)에 체크리스트로 정리했습니다. 반영 MR에는 그 체크리스트를 씁니다.

기준 시점: 2026-10-31. 대상 변경은 프레임워크 PR #66(보안 점검과 취약점 패치)과 PR #67(이 안내, 점검 skill, 버전 1.2.0)입니다. 점검 결과 전체는 [2026-10-security-audit.md](2026-10-security-audit.md)에 있습니다.

이 문서는 프레임워크에서 시작한 업무 저장소(경비대 반출입 등. 이하 "업무 저장소")를 맡은 개발자와 Claude Code가 읽습니다. 업무 저장소가 프레임워크를 가져오는 방식은 [04-new-business-repo.md](../handover/04-new-business-repo.md) 7장 "프레임워크 업데이트 반영"을 따릅니다. 이 문서는 그 절차에 이번 보안 변경 때문에 더 할 일을 적은 것입니다.

## 1. 한눈에 보기

| 순서 | 할 일 | 누가 | 필수 |
| --- | --- | --- | --- |
| 1 | 프레임워크 새 태그를 업무 저장소에 병합 (2장) | 업무 저장소 개발자 | 필수 |
| 2 | 바뀐 호출 방식 맞추기: 댓글 서비스·SP, 검증 메시지 (3장 1~2) | 업무 저장소 개발자 | 해당 시 필수 |
| 3 | 업무 SP에 같은 규칙 적용: 첨부 묶음 검증, 기록 단위 권한 (3장 3~4) | 업무 저장소 개발자 | 필수 |
| 4 | `web.config`·패키지·SDK 충돌 정리 (3장 5~6) | 업무 저장소 개발자 | 해당 시 |
| 5 | 빌드·단위·DB 통합 테스트, 배포 스크립트 검토 (4장) | 업무 저장소 개발자 | 필수 |
| 6 | 서버 .NET 10.0.14 Hosting Bundle, 빌드 PC·러너 SDK 10.0.114 (5장) | 운영 담당 | 필수 |
| 7 | 업무 저장소에 같은 보안 점검 다시 실행 (6장) | 업무 저장소 개발자 (Claude Code) | 권장 |

## 2. 프레임워크 태그 병합

프레임워크 저장소 관리자가 PR #67까지 병합된 `main`에 태그를 붙입니다. 버전 규칙(04 문서 2장)상 이번 변경은 다음과 같습니다.

- 대부분 버그 수정과 보안 강화입니다(`수` 또는 `부`).
- 다만 **댓글 SP 3개에 필수 파라미터 `@P_BOARD_CD`가 추가**되었고, **`IBoardService`의 댓글 메서드 3개에 `boardCd` 인자가 앞에 추가**되었습니다. 2장 기준으로는 깨지는 변경입니다.
- 업무 저장소가 이 SP나 메서드를 직접 부르지 않으면 영향이 없습니다. 지금은 업무 저장소가 게시판 댓글을 직접 부르는 곳이 없으므로 **`fw-v1.2.0`을 제안**합니다. 이미 부르는 업무 저장소가 있다면 `fw-v2.0.0`으로 냅니다.

```bash
# 프레임워크 저장소 (관리자, 태그는 사용자가 직접 붙입니다)
git checkout main && git pull
git tag -a fw-v1.2.0 -m "보안 점검 2026-10 반영 (PR #66, #67)"
git push origin fw-v1.2.0

# 업무 저장소
git fetch framework --tags
git checkout develop && git checkout -b chore/framework-fw-v1.2.0
git merge fw-v1.2.0
```

충돌은 04 문서 5장의 공유 접점에서만 나야 정상입니다. 이번 변경에서 충돌이 날 수 있는 파일은 `Directory.Packages.props`, `global.json`, `src/Portal.Web/Program.cs`, `src/Portal.Web/web.config`(새 파일)입니다. 3장 5~6을 보고 풉니다.

## 3. 업무 저장소에서 확인하고 고칠 것

### 3-1. 게시판 댓글을 직접 부르는 코드 (깨지는 변경)

이 명령으로 업무 코드에서 부르는 곳을 찾습니다. 결과가 없으면 할 일이 없습니다.

```bash
git grep -n -E "USP_COMMENT_(GET_LIST|SAVE|DEL)|GetCommentsAsync|SaveCommentAsync|DeleteCommentAsync" -- ':!src/Portal.Web/Areas/Board' ':!db/Portal.Database/FW' ':!tests'
```

- C#: `GetCommentsAsync(postId, manager)` → `GetCommentsAsync(boardCd, postId, manager)`. `SaveCommentAsync`와 `DeleteCommentAsync`도 첫 인자로 게시판 코드를 넘깁니다. 게시판 코드는 **권한을 확인한 게시판의 코드**여야 합니다(화면이 보낸 값을 그대로 쓰지 않습니다).
- SQL: `EXEC FW.USP_COMMENT_SAVE ... , @P_BOARD_CD = @게시판코드`. 글이 그 게시판의 글이 아니면 `MSG.NOT_FOUND` 오류가 납니다.

### 3-2. 입력 검증 메시지는 메시지 키로

JSON 요청의 입력 검증이 실패하면 화면에 돌려주는 값이 바뀌었습니다. 이제 **메시지 키 형식(대문자 구역.이름, 예 `MSG.INVALID_INPUT`)만** 그대로 돌려주고, 그 밖의 문구는 모두 `MSG.INVALID_INPUT`으로 바꿉니다. JSON 변환 오류 문구에 내부 형식 이름이 드러나는 것을 막기 위한 변경입니다.

```bash
git grep -n -E "ErrorMessage\s*=\s*\"" -- 'src/**/*.cs'
```

`ErrorMessage = "필수 입력입니다"`처럼 문구를 직접 쓴 업무 모델이 있으면 다국어 키(`MSG.GAT_REQ_TITLE_REQUIRED`처럼 대문자·숫자·`_`·`.`만 쓰고 점이 들어간 키)로 바꾸고 업무 시드의 `TB_LANG_RESOURCE`에 ko/en/zh 문구를 넣습니다.

### 3-3. 첨부 묶음을 저장하는 업무 SP (필수)

이번 점검의 높음 등급 취약점 중 하나는 **남의 첨부 묶음 ID를 자기 기록에 붙여 그 파일을 받아 가는 것**이었습니다. 게시판 `USP_POST_SAVE`에는 막는 코드가 들어갔습니다. 업무 테이블에 `FILE_GROUP_ID`를 두는 업무 저장 SP는 모두 같은 확인을 넣습니다(개발 표준 가이드 첨부 절 5번).

화면이 넘긴 묶음은 다음 둘 중 하나여야 합니다.

- 그 업무 행이 **이미 가진 묶음** (수정 저장)
- **본인이 올린 확정 전 묶음** (`TB_FILE_GROUP.REG_ID = @P_USER_ID AND CONFIRM_YN = 'N'`)

```sql
-- 업무 저장 SP의 USP_FILE_GROUP_CONFIRM_EXEC 호출 앞에 둔다 (예: 반출 신청 GAT.TB_CARRY_REQ)
IF @P_FILE_GROUP_ID IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM [GAT].[TB_CARRY_REQ] R
                    WHERE R.[REQ_ID] = @P_REQ_ID AND R.[FILE_GROUP_ID] = @P_FILE_GROUP_ID)
   AND NOT EXISTS (SELECT 1 FROM [FW].[TB_FILE_GROUP] G
                    WHERE G.[FILE_GROUP_ID] = @P_FILE_GROUP_ID
                      AND G.[REG_ID] = @P_USER_ID
                      AND G.[CONFIRM_YN] = 'N')
  THROW 50004, 'MSG.NOT_FOUND', 1;
```

통합 테스트도 게시판과 같이 둡니다(`BoardSpTests`의 묶음 가로채기 테스트 참고). 확인할 것은 세 가지입니다. 남이 올린 확정 전 묶음은 거부되어야 하고, 다른 기록의 확정된 묶음도 거부되어야 하며, 자기 기록이 이미 가진 묶음으로 다시 저장하는 것은 통과해야 합니다.

찾는 명령:

```bash
git grep -n -l "USP_FILE_GROUP_CONFIRM_EXEC" -- 'db/Portal.Database' ':!db/Portal.Database/FW'
```

### 3-4. 기록 단위 권한 (필수)

프로그램 권한(읽기·쓰기)만 확인하면 같은 프로그램의 모든 기록을 번호만 바꿔 다룰 수 있습니다. 이번에 고친 댓글 취약점이 이런 경우였습니다. 업무 SP는 다음을 지킵니다(개발 표준 가이드 첨부 절 4번).

1. **자식 기록(댓글, 상세 행, 첨부)을 다루는 SP는 부모가 Controller가 권한을 확인한 대상인지** SP 안에서 다시 확인합니다. 예: 상세 행 저장 SP는 `@P_REQ_ID`가 그 행의 부모인지 `JOIN`으로 확인합니다.
2. 회사·부서·본인만 보는 기록은 목록 SP뿐 아니라 **한 건 조회·수정·삭제 SP에도 같은 조건**을 넣습니다.
3. 권한이 없으면 `MSG.NOT_FOUND`로 답합니다. 기록이 있는지조차 알려 주지 않기 위해서입니다.

**첨부 다운로드**: 공통 `/File/Download`·`/File/Image`·`/File/List`·`/File/DownloadZip`은 업무 Controller를 거치지 않습니다. 업무 기록에 붙은 묶음에 "그 기록을 볼 수 있는 사람만" 규칙을 적용하려면 `fw-v1.17.0`부터 **묶음 프로그램마다 기록 단위 권한 SP를 등록**합니다(9장). 등록하지 않으면 묶음 프로그램 권한과 회사 격리까지만 확인하므로, 그 프로그램 읽기 권한이 있는 사람은 다른 기록의 첨부도 번호로 받을 수 있습니다.

### 3-5. `web.config` (새 파일)

프레임워크가 `src/Portal.Web/web.config`를 새로 가집니다. 이 파일은 다음을 처리합니다.

- `Server`·`X-Powered-By` 헤더를 지웁니다.
- 디렉터리 목록을 끕니다.
- TRACE·TRACK 메서드와 WebDAV 메서드를 막습니다.
- `App_Data`·`keys`·`logs` 경로를 숨깁니다.
- 요청 본문 크기를 30MB로 제한합니다.

- 업무 저장소에 `web.config`가 없으면 그대로 받습니다.
- 업무 저장소가 이미 `web.config`를 가지고 있으면 병합 충돌이 납니다. 프레임워크 파일을 기준으로 두고 업무에 꼭 필요한 설정만 더합니다. 그 설정이 모든 업무에 필요하면 프레임워크에 올립니다.
- 업무 첨부 한도(`FILE.MAX_SIZE_MB`)를 30MB보다 크게 쓰면 `maxAllowedContentLength`도 함께 올립니다(바이트 단위, 한도보다 조금 크게).
- 보안 응답 헤더(CSP·HSTS 등)는 애플리케이션이 붙이므로 `web.config`에 다시 넣지 않습니다. 업무 화면이 외부 스크립트·글꼴을 써야 하면 CSP 설정을 프레임워크 저장소에서 바꿉니다.

### 3-6. 패키지·SDK·그 밖의 변경

| 변경 | 업무 저장소 영향 |
| --- | --- |
| `Directory.Packages.props`: Microsoft 패키지 4개 10.0.13 → 10.0.14 | 업무 저장소가 같은 줄을 고쳤다면 높은 버전(10.0.14)을 택합니다. 업무 전용 패키지도 `dotnet list package --vulnerable --include-transitive`로 확인합니다 |
| `global.json`: SDK 10.0.114 이상 | 개발 PC·GitLab 러너에 SDK 10.0.114 이상 설치(5장) |
| `/health`가 외부 호출에는 버전을 주지 않음 | 모니터링이 버전을 읽었다면 서버 자신(localhost)에서 부르도록 바꿉니다 |
| HSTS 1년 + 하위 도메인 | 포털 도메인의 하위 도메인에 HTTP 전용 사이트가 있으면 운영 담당과 먼저 확인 |
| 서식 편집기 HTML 필터(`HtmlSanitizer`) 정규식 변경 | 업무 화면도 HTML 본문은 반드시 `HtmlSanitizer.Sanitize`를 거쳐 저장합니다. 업무 코드에서 정규식으로 HTML을 거르지 않습니다 |
| 업로드 차단 확장자 추가(mht, chm, iso, vhd, ps1xml, appx 등) | 업무에서 이런 파일을 받아야 하면 프레임워크 저장소에 예외를 요청합니다 |
| 송신 API 사설 주소 판단(NAT64·6to4 등) | 업무 송신 대상이 이런 주소면 사내망 허용(`ALLOW_PRIVATE_YN`)을 켜야 합니다 |

## 4. 테스트와 배포 확인

1. 빌드와 단위 테스트: `dotnet build Portal.sln`, `dotnet test Portal.sln --filter "Category!=Integration"`
2. DB 통합 테스트(CI `db-integration` 수동 실행 또는 로컬 SQL Server). 바뀐 SP는 다음과 같습니다.
   - 댓글 SP 3개
   - `USP_POST_SAVE`
   - 새 SP `USP_FILE_GROUP_ACCESS_GET`
   - `TB_POST` 필터 인덱스 2개
3. 개발계 DB 배포 스크립트(`SqlPackage /Action:Script`)를 검토합니다. 이번 변경은 SP 바꾸기와 인덱스 추가만 있고 표 구조·데이터 변경은 없습니다.
4. 브라우저(Edge) 확인은 다음 네 가지입니다.
   - 남의 비밀글 첨부 번호로 `/File/Download?fileId=…`를 열면 404가 나야 합니다.
   - 읽기 권한만 있는 계정으로 남의 첨부를 지우면 403이 나야 합니다.
   - 업무 화면의 첨부 올리기·받기·지우기가 정상이어야 합니다.
   - 서식 편집기 저장이 정상이어야 합니다.
5. 실제 IIS 확인은 다음과 같습니다.
   - 응답에 `Server` 헤더가 없어야 합니다.
   - `TRACE` 요청이 405여야 합니다.
   - `/logs/`가 404여야 합니다.
   - 6장 도구 `Test-WebSecurity.ps1`로 한 번에 확인할 수 있습니다.
6. MR 본문에 반영한 항목(3장 번호)과 테스트 결과를 적습니다.

## 5. 서버·개발 PC 패치 (운영 담당)

| 대상 | 할 일 | 확인 |
| --- | --- | --- |
| 운영·개발 웹 서버 | .NET 10.0.14 **Hosting Bundle** 설치 후 IIS 재시작(`iisreset`). CVE-2026-111497(Brotli), CVE-2026-70197(소켓) | `dotnet --list-runtimes`에 `Microsoft.AspNetCore.App 10.0.14` |
| 개발 PC·GitLab 러너 | .NET SDK 10.0.114 이상 | `dotnet --version` |
| Windows·SQL Server | 최신 누적 업데이트(점검 보고서 R-02) | Windows Update, SQL Server CU 이력 |

업무 시스템마다 웹 서버가 따로 있으면 서버마다 설치합니다. 같은 서버에 여러 업무 사이트가 있으면 한 번 설치로 모두 적용됩니다.

## 6. 업무 저장소에 같은 점검 다시 하기

점검 절차는 Claude Code skill `web-security-audit`로 만들어 두었습니다. 위치는 프레임워크 저장소 `.claude/skills/web-security-audit/`입니다. 업무 저장소는 프레임워크를 병합하면 같은 폴더를 받으므로 바로 쓸 수 있습니다.

```text
# 업무 저장소에서 Claude Code를 열고
/web-security-audit 이 저장소 전체를 KISA 기준으로 점검하고, 취약점은 패치까지 해줘
```

`fw-v1.20.1`부터는 업무 저장소용 순서가 따로 있습니다. 반영하지 않은 프레임워크 보안 변경을 찾고, 업무 SP와 화면 경로를 모두 목록으로 뽑아(`Get-SecurityInventory.ps1`) 하나씩 확인하고, 권한 주기·기록 단위 권한·세션 수명을 표로 채웁니다. 비교하려면 먼저 `git fetch framework --tags`를 해 둡니다.

- 업무 코드만 보려면 "업무 영역(`Areas/Gat`, `db/Portal.Database/GAT`)만 점검해줘"처럼 범위를 말합니다.
- 결과는 `docs/security/<날짜>-security-audit.md`에 항목별 양호/취약/권고로 남습니다.
- 프레임워크 파일에서 나온 취약점은 업무 저장소에서 고치지 않고 프레임워크 저장소에 올립니다(04 문서 1장 3번).
- skill 폴더도 프레임워크 소유입니다. 점검하면서 새로 배운 것은 보고서의 "skill 개선 제안"에 적어 프레임워크 저장소로 보냅니다.

사용법과 다른 사내 시스템에 쓰는 방법은 [web-security-audit 사용 안내](../../.claude/skills/web-security-audit/README.md)에 있습니다.

## 7. 2026-12 보안 점검 조치 반영 (fw-v1.10.0 ~ fw-v1.14.0)

점검 보고서는 [FINAL-REPORT.md](FINAL-REPORT.md), 조치 계획과 항목별 조치 버전은 [SECURITY-REMEDIATION.md](SECURITY-REMEDIATION.md) 6장에 있습니다. 태그는 버전마다 따로 붙어 있으므로 하나씩 병합해도 되고 `fw-v1.14.0` 한 번에 병합해도 됩니다. 2장 절차와 같습니다.

### 7-1. 버전별로 업무 저장소가 할 일

| 버전 | DB 재배포 | 업무 저장소가 할 일 |
| --- | --- | --- |
| `fw-v1.10.0` | 없음 | `ApiResult`를 돌려주거나 `[FromBody]`를 받는 업무 Action은 이제 헤더와 무관하게 잘못된 입력이면 400입니다. 화면이 보내지 않는 필드에 `[Required]`가 있으면 고칩니다 |
| `fw-v1.11.0` | 없음 | 비밀값 설정(형식 SECRET)을 `GetString`으로 읽던 코드는 `GetProtected`로. `IPortalConfig`를 직접 구현한 테스트 대역에 `GetProtected` 추가. 메일 템플릿을 한 번씩 다시 저장 |
| `fw-v1.12.0` | 있음 (SP 2개, 시드 04·05·08) | `sysadmin` 외에 화면 로그인하는 SYSTEM 계정이 있으면 `AUTH.SYSTEM_LOGIN_IDS`에 추가. 업무 화면에서 비밀번호를 바꾸면 `PasswordService.ChangeAsync(현재, 새, SessionCookie.Read(Request), ct)`. 점검 모드를 켜면 관리자 외 사용자는 바로 로그아웃됩니다 |
| `fw-v1.13.0` | 없음 | 상대 쪽에 기록이 남는 GET 송신(EAI 보고·취소)은 `Idempotent: false`, 가능하면 POST. 프록시·L4 뒤 서버는 `appsettings.json`의 `Portal:ForwardedHeaders`에 장비 주소를 적고 허용 IP 목록을 실제 클라이언트 주소로 정리. 엑셀은 `ExcelReader`로만 엽니다 |
| `fw-v1.14.0` | 있음 (SP 3개, 함수 1개, 시드 05·08) | **깨지는 변경**: `IBoardService.GetPostAsync`에 `boardCd` 인자가 둘째로 추가되었습니다(부르는 곳이 있으면 고침). 개인정보를 저장하는 업무는 7-3의 파기 작업을 만듭니다 |

`USP_AUTH_PWD_CHANGE_EXEC`, `USP_AUTH_SESSION_CHECK_EXEC`(1.12.0), `USP_POST_GET`, `USP_COMMENT_SAVE`, `USP_PARTNER_JOIN_SAVE`(1.14.0)를 업무 저장소에서 덮어쓴 적이 있으면 프레임워크 쪽을 기준으로 다시 합칩니다.

### 7-2. 업무 저장소에서 고칠 항목 (GAT)

프레임워크에 코드가 없는 항목입니다. 자세한 내용은 [SECURITY-REMEDIATION.md](SECURITY-REMEDIATION.md) 2장(G-1~G-6)을 봅니다.

| # | 할 일 |
| --- | --- |
| #14, #15, #27 | 일괄 통과·불통과·숨김 서비스에 건수 상한(1~200)을 서비스 코드로도 둡니다. `fw-v1.10.0`이 헤더 우회는 막지만 서비스 상한은 업무가 지켜야 합니다 |
| #9, #10 | 반입·반출 이력 조회와 엑셀 내보내기에 최대 조회 기간(설정 키)과 총 건수 상한, 날짜 인덱스(레거시 DB 담당과 협의) |
| #11 | 차량 개명·신규 등록 시 숨김 마스터가 끝나지 않은 이력을 가진 번호면 거절 |
| #20, #21 | EAI 보고·취소는 POST + `Idempotent: false`. EAI 응답은 TLS(https 대상)와 요청 ID 확인으로 위조를 막습니다 |
| #32 | 차량 연락처 등 개인정보의 보존 기간을 정하고 7-3의 파기 작업을 만듭니다 |

### 7-3. 개인정보 파기 작업 만드는 법 (#32)

프레임워크는 기준만 줍니다. 기본 보관 기간 설정 `PII.RETENTION_DAYS`(기본 0 = 파기 안 함)와, 이보다 오래된 것을 지우라는 기준 시각 함수 `FW.UFN_PII_PURGE_BEFORE(@설정키)`입니다. 업무 키(예: `GAT.VEHICLE_PII_DAYS`)를 주면 그 값을, 없으면 기본값을 씁니다. 기간이 0 이하면 NULL을 돌려주므로 보관 기간을 정하기 전에는 아무것도 지워지지 않습니다.

```sql
-- 업무 저장소: db/Portal.Database/GAT/StoredProcedures/USP_JOB_VEHICLE_PII_PURGE_EXEC.sql
CREATE PROCEDURE [GAT].[USP_JOB_VEHICLE_PII_PURGE_EXEC]
  @P_USER_ID VARCHAR(30) = NULL, @P_LANG_CD VARCHAR(5), @P_CLIENT_IP VARCHAR(45) = NULL
AS
BEGIN
  SET NOCOUNT ON;
  DECLARE @BEFORE DATETIME2(0) = [FW].[UFN_PII_PURGE_BEFORE]('GAT.VEHICLE_PII_DAYS'), @CNT INT = 0, @ROWS INT = 1;
  IF @BEFORE IS NOT NULL
    WHILE @ROWS > 0
    BEGIN
      UPDATE TOP (5000) [GAT].[TB_VEHICLE] SET [CONTACT_ENC] = NULL, [UPD_ID] = 'SYSTEM', [UPD_DT] = SYSUTCDATETIME()
       WHERE [CONTACT_ENC] IS NOT NULL AND [UPD_DT] < @BEFORE;   -- 기준 날짜 컬럼은 업무가 정함
      SET @ROWS = @@ROWCOUNT; SET @CNT += @ROWS;
    END
  SELECT @CNT AS [PROCESSED_CNT];
END
```

- 작업 등록은 업무 시드에 `TB_JOB` 행(유형 `SP`, 대상 `GAT.USP_JOB_VEHICLE_PII_PURGE_EXEC`)을 추가합니다. Worker는 `스키마.USP_JOB_..._EXEC` 이름만 실행합니다.
- 보관 기간 설정 키는 업무 시드 `05_CONFIG`에 넣고, 개인정보 처리방침의 기간과 맞춥니다.
- 지운 건수는 작업 실행 이력에 남습니다. 지우기 전 값을 감사 로그에 남기지 않습니다(개인정보가 로그로 옮겨 가므로).

### 7-4. 확인 순서

1. 4장 1번(빌드·단위 테스트), DB 재배포가 있는 버전은 DB 통합 테스트까지.
2. 개발 서버에서 로그인(일반·협력사·AD), 비밀번호 변경 후 다른 브라우저 세션 종료, 메일 발송(SMTP 계정 사용 시), 업무 엑셀 업로드, 업무 일괄 처리를 확인합니다.
3. 6장의 `web-security-audit`로 업무 영역을 다시 점검합니다.

## 8. 세션·업로드 보안 보완 (fw-v1.15.0 ~ )

계획과 결정은 [보안 점검과 개발 계획](https://claude.ai/artifact/SZeB51Tg5PA2aC1XiSfGAi)에 있습니다. DB 통신 암호화는 지금 수준(연결 문자열 `Encrypt=True`, 드라이버 기본값)을 유지합니다. 연결 문자열에 `Encrypt=False`를 넣지 않습니다.

### 8-1. 버전별로 업무 저장소가 할 일

| 버전 | DB 재배포 | 업무 저장소가 할 일 |
| --- | --- | --- |
| `fw-v1.15.0` | 있음 (`TB_USER_SESSION` 열 3개, SP 4개, 시드 04·05·08) | 세션이 로그인한 브라우저·IP에 묶입니다(`SESSION.BIND_UA`, `SESSION.BIND_IP` 기본 Y). 프록시·L4 뒤 서버는 `Portal:ForwardedHeaders`를 설정합니다. 업무 JS는 `fw.ajax`·`fw.upload`만 씁니다(직접 `fetch`를 쓰면 사용자 변경 감지 헤더 `X-Portal-User`가 빠짐). 백그라운드 폴링처럼 꼭 `fetch`를 써야 하면 `X-Portal-User: <meta name="fw-user">` 헤더를 붙이고 409면 화면을 새로 고칩니다. `USP_AUTH_SESSION_CHECK_EXEC`·`USP_AUTH_LOGOUT_EXEC`·`USP_AUTH_PWD_CHANGE_EXEC`를 덮어쓴 적이 있으면 프레임워크 쪽 기준으로 다시 합칩니다 |
| `fw-v1.16.0` | 있음 (`TB_FILE` 열 1개·제약 1개, `USP_FILE_SAVE`, 시드 04·05·08) | **깨지는 변경**: `USP_FILE_SAVE`에 필수 파라미터 `@P_DETECTED_TYPE_CD`가 생겼습니다. 업로드는 `FileService.UploadAsync`만 씁니다(SP 직접 호출 금지). 배포 전 `db/ops/precheck-fw-v1.16.0.sql`이 0행이어야 합니다. 업무에서 `FILE_EXT`에 확장자를 추가했으면 `ATTR1`에 허용 형식(예: `XLSX,OOXML_ENC`)을 넣습니다. 본문 사진을 직접 내려주는 업무 코드는 `OpenInline` 대신 `OpenInlineAsync` |

### 8-2. 운영에서 알아 둘 것 (fw-v1.15.0)

- IP 바인딩이 켜져 있으면 접속 중 IP가 바뀌는 사용자(무선 AP 이동, VPN 재연결, IPv4·IPv6 혼용)는 다시 로그인해야 합니다. 이런 민원이 많으면 `SESSION.BIND_IP`를 N으로 바꿉니다(브라우저 바인딩은 유지).
- `HIJACK` 종료는 로그인 로그(접속기록 화면, 결과 "다른 브라우저·IP에서 온 세션 쿠키로 종료")에 요청 IP·브라우저와 함께 남습니다. 같은 사용자에게 반복되면 PC 악성코드·쿠키 유출을 점검합니다.
- 토큰 교체 주기는 `SESSION.ROTATE_MINUTES`(0이면 끔). 교체 직전 토큰은 60초 동안만 받습니다.

### 8-3. 첨부 형식 판정과 허용 형식 (fw-v1.16.0)

- 판정 형식 코드: `PDF`, `JPEG`, `PNG`, `GIF`, `DOCX`, `XLSX`, `PPTX`, `DOCM`, `XLSM`, `PPTM`, `OOXML`, `HWPX`, `ZIP`, `DOC`, `XLS`, `PPT`, `HWP`, `OOXML_ENC`(비밀번호 건 docx/xlsx/pptx), `OLE`, `TEXT`, `MARKUP`(받지 않음), `EXE`(받지 않음), `BIN`.
- 확장자별 허용 형식은 공통코드 `FILE_EXT`의 `ATTR1`(쉼표 구분)입니다. 비우거나 `ANY`면 `EXE`·`MARKUP`만 막습니다.
- 매크로 문서(docm 등)를 docx로 이름만 바꾸면 `DOCM`으로 판정되어 거부됩니다. 매크로 문서를 받아야 하면 `docm` 확장자와 `ATTR1 = DOCM`을 따로 추가합니다.
- 다운로드할 때마다 저장된 SHA-256을 확인합니다(`FILE.VERIFY_HASH`). `MSG.FILE_INTEGRITY` 오류가 나면 저장소 파일이 바뀐 것이므로 서버 로그(첨부 무결성 오류)의 파일 ID로 원인을 확인합니다.
- 이전 버전에서 올린 파일은 `DETECTED_TYPE_CD`가 비어 있습니다(다운로드 해시 확인은 그대로 적용).

## 9. 업무 기록 첨부의 기록 단위 권한 (fw-v1.17.0)

[첨부 파일 IDOR 요청서](20-file-idor-framework-request.md)에 대한 조치입니다. DB 재배포가 필요합니다(`USP_FILE_GROUP_ACCESS_GET`, 시드 05). **DB를 먼저(또는 함께) 배포합니다.** 웹만 새 버전이면 묶음 종류를 알 수 없어 모든 첨부가 404가 되고 오류 로그가 남습니다.

### 9-1. 동작

| 묶음 | 판단 |
| --- | --- |
| 확정 전 임시 묶음 | 올린 사람만 (그대로) |
| 게시글 첨부·본문 사진 | 글 보기 규칙 `UFN_POST_VISIBLE` (그대로) |
| 업무 기록 첨부, 정책 등록함 | 업무 SP가 `VIEW_YN = 'Y'`를 돌려줄 때만. 0행·오류면 거부 |
| 업무 기록 첨부, 정책 없음 | 설정 `FILE.RECORD_VIEW_STRICT`: `N`(기본)이면 예전처럼 프로그램 권한과 회사 격리까지만, `Y`면 거부 |

거부는 목록·다운로드·사진·ZIP·추가 업로드·삭제 모두 `MSG.NOT_FOUND`입니다(기록이 있는지 드러내지 않음).

### 9-2. 업무 저장소가 할 일

1. 첨부가 있는 업무 프로그램을 찾습니다.

   ```sql
   SELECT G.PROGRAM_ID, COUNT(*) AS GROUP_CNT
     FROM FW.TB_FILE_GROUP G
    WHERE G.CONFIRM_YN = 'Y'
      AND NOT EXISTS (SELECT 1 FROM FW.TB_POST P WHERE P.FILE_GROUP_ID = G.FILE_GROUP_ID OR P.IMAGE_GROUP_ID = G.FILE_GROUP_ID)
    GROUP BY G.PROGRAM_ID;
   ```

2. 프로그램마다 SP를 만듭니다. 조건은 **그 업무의 한 건 조회 SP와 같게** 둡니다(표·열 이름은 예).

   ```sql
   -- 반출 신청 첨부를 볼 수 있는지. 결과: VIEW_YN 1행
   CREATE PROCEDURE [GAT].[USP_CARRY_REQ_FILE_ACCESS_GET]
     @P_FILE_GROUP_ID  BIGINT,
     @P_MANAGER_YN     CHAR(1)     = 'N',   -- 묶음 프로그램의 UPDATE 권한 여부. 필요할 때만 쓴다
     @P_USER_ID        VARCHAR(30),
     @P_LANG_CD        VARCHAR(5),
     @P_CLIENT_IP      VARCHAR(45) = NULL
   AS
   BEGIN
     SET NOCOUNT ON;

     SELECT IIF(EXISTS (SELECT 1
                          FROM [GAT].[TB_CARRY_REQ] R
                          JOIN [FW].[UFN_DATA_SCOPE](@P_USER_ID, 'GAT_CARRY_REQ') S
                            ON R.[COMPANY_CD] = S.[COMPANY_CD]
                           AND (S.[DEPT_ID] IS NULL OR R.[DEPT_ID] = S.[DEPT_ID])
                           AND (S.[USER_ID] IS NULL OR R.[REG_ID] = S.[USER_ID])
                         WHERE R.[FILE_GROUP_ID] = @P_FILE_GROUP_ID
                           AND R.[DEL_YN] = 'N'), 'Y', 'N') AS [VIEW_YN];
   END
   ```

3. `src/Portal.Web/Program.cs`의 업무 등록 줄에 잇습니다. 프로그램 ID는 `USP_FILE_GROUP_CONFIRM_EXEC`에 넘기는 값입니다.

   ```csharp
   builder.Services.AddFileGroupAccessSp("GAT_CARRY_REQ", "GAT.USP_CARRY_REQ_FILE_ACCESS_GET"); // using Portal.Infrastructure;
   ```

   SP 하나로 판단하기 어려우면 `IFileGroupAccessPolicy`를 구현해 `AddScoped`로 등록합니다. 한 프로그램에 정책이 여럿이면 모두 허용해야 합니다.
4. 업무 표의 `FILE_GROUP_ID`에 색인이 없으면 추가합니다(첨부를 열 때마다 이 열로 찾습니다).
5. 1번의 프로그램을 모두 등록한 뒤 설정 관리에서 `FILE.RECORD_VIEW_STRICT`를 `Y`로 바꿉니다. 이후 정책을 빠뜨린 새 프로그램은 첨부가 열리지 않으므로 개발 중에 드러납니다. 새로 시작하는 업무 저장소는 처음부터 `Y`로 둡니다.
6. 통합 테스트: 기록을 볼 수 있는 사용자 `Y`, 볼 수 없는 같은 회사 사용자 `N`, 다른 회사 협력사 `N`, 삭제된 기록 `N`.

정책을 등록하기 전까지는 민감한 첨부를 별도 프로그램으로 나누어 권한으로 막습니다.

### 9-3. 요청서의 나머지 항목에 대한 판단

- **본사 사용자(EMP)의 회사 격리**: 의도한 정책이라 바꾸지 않았습니다. 설계서 6장 "회사 간 공개와 격리"대로 회사 격리는 협력사 사용자에게 적용하고, 본사 사용자는 협력사가 올린 묶음을 다뤄야 하므로 회사로 막지 않습니다. 본사 안에서 볼 수 있는 사람을 좁히는 일은 위 기록 단위 권한이 맡습니다.
- **번호(IDENTITY) 추측**: 접근 통제가 기록 단위로 되면 번호를 알아도 404만 받으므로 GUID로 바꾸지 않았습니다. 업무 표의 `FILE_GROUP_ID BIGINT`가 모두 깨지는 변경이기도 합니다. 정책이 없는 프로그램에서는 여전히 번호로 접근할 수 있으므로 9-2를 마쳐야 합니다.

## 10. 권한 주기와 세션 수명 보완 (fw-v1.18.0)

DB를 웹보다 먼저 또는 함께 배포합니다(표 1개, 함수 3개, SP 12개, 시드 05·08).

### 10-1. 달라진 동작

| 구분 | 예전 | 지금 |
|---|---|---|
| 부서 역할 | 부서 관리자가 자기 부서(또는 상위 부서)에 역할을 붙여 자기 권한을 늘릴 수 있었음 | 저장한 사람의 역할이 늘어나면 거부(`MSG.DEPT_SELF`) |
| 남에게 권한 주기 | 자기에게 없는 권한도 줄 수 있었음 | 자기에게 없는 시스템(`SYS_`)·로그(`LOG_`) 화면 권한, 자기보다 넓은 데이터 범위, `SYS_ADMIN`은 거부(`MSG.GRANT_BEYOND`). 사용자·부서·역할·권한 화면 모두 같은 규칙 |
| 보안 감사자 역할 | 포털 관리자도 줄 수 있었음 | 시스템 관리자만 줌(포털 관리자에게 감사 기록 화면 권한이 없음) |
| 세션 최대 시간 | 계속 쓰면 끝나지 않음 | 로그인 후 `SESSION.MAX_HOURS`(기본 12시간, 0 = 제한 없음)가 지나면 다시 로그인 |
| 교체된 옛 세션 토큰 | 60초 뒤 조용히 거절 | 새 토큰이 쓰인 뒤에 옛 토큰이 오면 복사된 쿠키로 보고 세션을 끝내고 `HIJACK`으로 기록 |
| 2단계 인증 초기화 | 열린 세션 유지 | 대상 사용자의 열린 세션 종료 |
| 권한 캐시 | 계속 쓰면 만료된 역할이 남음 | 5분마다 다시 읽음 |
| 메일·LDAP·외부 API 설정 | 서버 주소만 바꾸면 저장된 비밀값이 새 주소로 나감 | 주소·포트·SSL을 바꾸면 비밀값을 다시 입력해야 저장(`MSG.SECRET_REENTER`) |
| 비밀번호 변경 화면 | 현재 비밀번호를 제한 없이 시도 | 틀리면 로그인 실패 횟수에 세고, 잠기면 로그인과 같은 안내 |

업무 프로그램(`SYS_`·`LOG_`가 아닌 것)의 권한은 예전처럼 역할·권한 관리 화면을 쓰는 사람이 줄 수 있습니다.

### 10-2. 업무 저장소에서 할 일

1. 업무 SP가 `FW.TB_USER_ROLE`, `FW.TB_DEPT_ROLE`, `FW.TB_ROLE_PROGRAM_FUNC`, `FW.TB_USER_PROGRAM_FUNC`에 직접 쓰는지 찾습니다. 있으면 프레임워크 SP를 부르도록 바꾸거나, 쓰기 전에 `FW.UFN_GRANT_BLOCKED_ROLES`·`FW.UFN_GRANT_BLOCKED_FUNCS`로 확인합니다.
2. 하루 종일 켜 두는 현황판·상황실 계정이 있으면 12시간마다 다시 로그인해도 되는지 확인하고 `SESSION.MAX_HOURS`를 정합니다.
3. 업무에서 메일·외부 API 설정을 자동 스크립트로 저장한다면 주소를 바꿀 때 비밀값도 함께 넘깁니다.

### 10-3. 확인

- [ ] 포털 관리자가 자기 부서에 역할을 붙이면 거절된다.
- [ ] 포털 관리자가 다른 사람에게 보안 감사자를 주면 거절되고, 시스템 관리자는 줄 수 있다.
- [ ] 두 브라우저에 같은 쿠키를 넣고 15분 넘게 쓰면 한쪽이 옛 토큰을 보낸 뒤 둘 다 로그인 화면으로 간다.
- [ ] 메일 서버 주소만 바꿔 저장하면 비밀번호를 다시 입력하라는 안내가 나온다.
- [ ] 비밀번호 변경 화면에서 현재 비밀번호를 잠금 횟수만큼 틀리면 계정이 잠긴다.

## 11. 종합 점검 2차 조치 (fw-v1.19.0)

DB를 웹보다 먼저 또는 함께 배포합니다(색인 1개, 함수 2개, SP 13개, 시드 05·08).

### 11-1. 달라진 동작

| 구분 | 예전 | 지금 |
|---|---|---|
| 역할 위임 | 위임한 사람이 역할을 잃거나 퇴직해도 기간 끝까지 유지 | 위임한 사람이 사용 중이고 그 역할을 직접(부서·AD 그룹 포함) 가지고 있을 때만 유효. 위임받은 역할은 다시 위임되지 않음 |
| 부서·회사 관리 | 화면 권한만 있으면 모든 부서·회사 | 역할의 데이터 범위 안에서만. 새 회사는 전체(`ALL`) 범위가 있어야 등록 |
| 로그인 실패 문구 | 비밀번호가 맞으면 "잠긴 계정"이라고 알려 줌 | 없는 ID·틀린 비밀번호·잠긴 계정 모두 같은 문구. 잠금 여부는 로그인 기록(`FAIL_LOCKED`)과 사용자 관리에서 확인 |
| 다시 로그인 | 앞 세션이 서버에 남음 | 새 로그인이 성공하면 같은 브라우저의 앞 세션 종료 |
| 2단계 인증 대기표 | 5분 안에는 다른 브라우저에서도, 여러 번 사용 가능 | 받은 브라우저·IP에서만, 로그인이 끝나면 무효 |
| 인증 앱 첫 등록 | 비밀번호만 알면 등록 가능 | 이메일이 있는 계정은 이메일 인증번호를 먼저 확인(`AUTH.MFA_ENROLL_EMAIL`, `MAIL.ENABLED`가 Y인 서버) |
| 외부 API 비밀값 재발급 | 먼저 나간 토큰이 만료까지 유효 | 먼저 나간 토큰 거절(401 `invalid_token`). **이 버전을 배포한 직후에도 예전 토큰은 모두 거절되므로 클라이언트는 토큰을 다시 받아야 함** |
| 첨부 목록 응답 | 올린 사람 ID(`regId`) 포함 | 뺌(익명 게시판에서 글쓴이가 드러남). `FileItemDto.RegId`도 없어짐 |
| 임시 첨부 | 제한 없음 | 사용자별 하루 200개·1000MB(`FILE.TEMP_MAX_COUNT`, `FILE.TEMP_MAX_MB`) |
| 보안 설정 | 포털 관리자도 변경 | `AUTH.*`, `PWD.*`, `SESSION.*`, `FILE.VERIFY_HASH`, `FILE.RECORD_VIEW_STRICT`, `FILE.ZIP_INSPECT`, `LOG.RETENTION_YEARS`는 시스템 관리자만. 주요 값은 허용 범위도 확인 |
| 개인정보 화면 표시(`PII_YN`) | 프로그램 관리 권한으로 끌 수 있음 | 끄는 것은 시스템 관리자만 |

### 11-2. 업무 저장소에서 할 일

1. 기록 단위 권한 SP(9장)에 `EDIT_YN`을 더합니다. 결재 중이거나 끝난 문서처럼 첨부를 바꾸면 안 되는 상태면 `N`을 돌려줍니다. 이 열이 없으면 볼 수 있는 사람은 예전처럼 프로그램 권한과 소유자 규칙만 따릅니다. C#으로 구현한 정책은 `IFileGroupAccessPolicy.CanEditAsync`를 구현합니다.

   ```sql
   SELECT IIF(볼 수 있는 조건, 'Y', 'N') AS [VIEW_YN],
          IIF(R.[STAT_CD] = 'DRAFT' AND R.[REG_ID] = @P_USER_ID, 'Y', 'N') AS [EDIT_YN]
   ```
2. 업무 저장 SP가 `USP_FILE_GROUP_CONFIRM_EXEC`를 부를 때 `@P_RECORD_GROUP_ID = ISNULL(그 행이 지금 가진 묶음 ID, 0)`을 넘깁니다. 다른 기록의 묶음을 붙이려는 요청을 SP가 거절합니다. 이제 남이 올린 임시 묶음은 이 값과 상관없이 확정할 수 없으므로, 한 사람이 올리고 다른 사람이 저장하는 화면이 있으면 흐름을 바꿉니다.
3. 업무 코드가 `FileItemDto.RegId`나 `/File/List` 응답의 `regId`를 쓰면 업무 테이블의 등록자로 바꿉니다.
4. `Views/Account/Mfa.cshtml`을 복사해 고친 저장소는 새 뷰를 기준으로 다시 맞춥니다.
5. 부서 범위(`DEPT`, `DEPT_SUB`) 역할에 부서 관리·회사 관리 권한을 준 곳이 있으면 보이는 목록이 줄어드는지 담당자와 확인합니다.
6. 사용자가 엑셀 대신 첨부를 대량으로 올리는 업무가 있으면 임시 첨부 한도를 확인합니다.

### 11-3. 확인

- [ ] 잠긴 계정으로 맞는 비밀번호를 넣어도 틀렸을 때와 같은 문구가 나온다.
- [ ] 메일을 쓰는 서버에서 인증 앱을 처음 등록하는 계정은 이메일 인증번호를 넣은 뒤에 QR이 보인다.
- [ ] 포털 관리자가 `PWD.LOCK_COUNT`를 바꾸면 거절되고, 시스템 관리자는 1~10만 저장된다.
- [ ] 외부 API 비밀값을 재발급하면 먼저 받은 토큰으로 부른 요청이 401이다.
- [ ] 결재가 끝난 업무 문서의 첨부는 받을 수 있지만 추가·삭제가 거절된다.

## 12. SP 보안 규칙 테스트 (fw-v1.20.0)

같은 검사를 SP마다 따로 쓰다 보니 하나씩 빠지는 일이 반복됐습니다. 이제 단위 테스트 `SpSecurityRuleTests`가 `db/Portal.Database`의 **모든 스키마**(업무 스키마 포함) SP를 읽어 아래 규칙을 확인하고, 빠지면 빌드가 실패합니다. DB 없이 돌고 DB 재배포도 없습니다.

| 규칙 | 걸리는 SP | 필요한 것 |
|---|---|---|
| 권한부여 | 역할·권한 표에 쓰는 SP | `UFN_GRANT_BLOCKED_ROLES` 또는 `UFN_GRANT_BLOCKED_FUNCS` |
| 데이터범위 | `@P_TARGET_USER_ID`, `@P_DEPT_ID`, `@P_COMPANY_CD`를 받는 SP | `UFN_DATA_SCOPE` |
| 인증정보변경 | 비밀번호·2단계 인증 키를 바꾸는 SP | 그 사용자의 열린 세션 종료 |
| 첨부연결 | 화면이 넘긴 첨부 묶음을 저장하는 SP | `USP_FILE_GROUP_CONFIRM_EXEC`에 `@P_RECORD_GROUP_ID` 전달(또는 `TB_FILE_GROUP`으로 직접 확인) |
| 비밀값읽기 | 비밀번호 해시 등 비밀값 열을 쓰는 SP | 만들지 않음 |
| 보안표쓰기 | 설정·세션·인증번호·외부 API 클라이언트 표에 쓰는 SP | 프레임워크 SP를 부름 |
| 로그변경 | `LOG` 표를 고치거나 지우는 SP | 만들지 않음 |
| 동적SQL | `sp_executesql`, `EXEC (...)` | 만들지 않음 |

업무 저장소에서 할 일:

1. 병합한 뒤 `dotnet test tests/Portal.UnitTests`를 돌려 걸린 SP를 봅니다.
2. 검사가 정말 빠졌으면 넣습니다. 필요 없는 SP면 그 SP 파일에 이유를 적습니다. 이유가 없으면 예외로 치지 않습니다.

   ```sql
   -- SECURITY-OK(데이터범위): 모든 회사가 함께 보는 공용 조회 화면이고 회사 코드는 검색 조건으로만 쓴다
   ```
3. 코드 리뷰에서는 `git grep "SECURITY-OK"`로 새로 생긴 예외의 이유를 확인합니다.

이 테스트는 검사를 **부르는지**만 봅니다. 결과를 제대로 쓰는지는 거부되는 경우의 통합 테스트로 확인해야 하고, 규칙에 없는 새로운 종류의 실수는 잡지 못합니다.

## 13. SSO(Entra ID) 연동 (fw-v1.21.0)

프레임워크는 "외부에서 본인 확인이 끝난 사용자"의 포털 로그인을 마무리하는 `IExternalSignIn`만 제공합니다. Entra ID와 통신하고 외부 계정을 포털 사용자와 연결하는 일은 업무 저장소가 합니다. SSO를 쓰지 않으면 할 일이 없습니다.

**`CompleteAsync`는 넘긴 사용자 ID를 그대로 믿고 세션을 발급합니다.** 이 값을 잘못 넘기면 누구든 다른 사람으로 로그인할 수 있으므로 13-1을 모두 지킵니다.

### 13-1. 업무 저장소가 지킬 것

| # | 규칙 | 이유 |
| --- | --- | --- |
| 1 | 사용자 ID는 서버가 검증한 토큰의 `tid`+`oid`로 `FW.TB_USER_LOGIN_MAP`에서 찾는다. 주소·폼·일반 쿠키의 값을 넘기지 않는다 | 요청 값은 누구나 바꿀 수 있음 |
| 2 | `oid`만, 또는 UPN·이메일로 찾지 않는다 | UPN·이메일은 바뀌거나 다른 사람에게 다시 쓰일 수 있고, `oid`는 테넌트 안에서만 유일함 |
| 3 | `PROVIDER_CD`=`ENTRA`, `EXTERNAL_ID`=`<tid>:<oid>`. `EXTERNAL_LOGIN`에는 UPN·이메일 대신 포털 사용자 ID를 넣는다 | 개인정보를 저장하지 않는 원칙 |
| 4 | OIDC의 `SignInScheme`은 업무 전용 임시 쿠키로 두고, 마무리 Action에서 읽자마자 지운다 | 포털의 기본 인증은 외부 결과를 담을 수 없음(지정하지 않으면 오류) |
| 5 | `Authority`는 우리 테넌트 ID로 고정한다(`common`·`organizations` 금지) | 다른 회사 계정이 들어옴 |
| 6 | 클라이언트 비밀값은 운영 환경 변수나 비밀 저장소에만 둔다 | 저장소에 비밀값 금지 |
| 7 | 마무리 Action에 `[EnableRateLimiting(PortalWebExtensions.LoginRateLimitPolicy)]` | 로그인 요청 횟수 제한 |
| 8 | `IExternalSignIn`을 쓰는 파일에 `// SECURITY-OK(external-signin): 근거` 주석 | 없으면 단위 테스트 `SourceRuleTests`가 실패함 |
| 9 | 함께 쓰는 PC가 있으면 `Prompt = "select_account"` | 앞사람의 Entra 로그인으로 그냥 들어가는 것을 막음 |

예제입니다(패키지 `Microsoft.AspNetCore.Authentication.OpenIdConnect`는 허용 목록에 있고, `Microsoft.IdentityModel.*` 버전은 고정하지 않습니다).

```csharp
// Program.cs의 업무 등록 줄
builder.Services.AddAuthentication()
    .AddCookie("EntraTemp", o =>
    {
        o.Cookie.Name = "__Host-gat-entra";
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        o.ExpireTimeSpan = TimeSpan.FromMinutes(5);
        o.SlidingExpiration = false;
    })
    .AddOpenIdConnect("Entra", o =>
    {
        o.SignInScheme = "EntraTemp";
        o.Authority = $"https://login.microsoftonline.com/{builder.Configuration["Entra:TenantId"]}/v2.0";
        o.ClientId = builder.Configuration["Entra:ClientId"];
        o.ClientSecret = builder.Configuration["Entra:ClientSecret"];
        o.ResponseType = "code";
        o.MapInboundClaims = false; // tid, oid 이름을 그대로 쓴다
        o.SaveTokens = false;
    });
```

```csharp
// SECURITY-OK(external-signin): 서버가 검증한 Entra 토큰의 tid+oid로 TB_USER_LOGIN_MAP에서 찾은 사용자만 넘긴다
[AllowAnonymous]
public sealed class EntraController(IExternalSignIn signIn, IEntraLinkService links) : PortalController
{
    [HttpGet]
    public IActionResult Start(string? returnUrl) =>
        Challenge(new AuthenticationProperties { RedirectUri = Url.Action(nameof(Complete), new { returnUrl }) }, "Entra");

    [HttpGet, EnableRateLimiting(PortalWebExtensions.LoginRateLimitPolicy)]
    public async Task<IActionResult> Complete(string? returnUrl)
    {
        var entra = await HttpContext.AuthenticateAsync("EntraTemp");
        await HttpContext.SignOutAsync("EntraTemp");
        var userId = entra.Principal is { } p && p.FindFirst("tid") is { } tid && p.FindFirst("oid") is { } oid
            ? await links.FindUserIdAsync(tid.Value, oid.Value, HttpContext.RequestAborted)
            : null;
        return userId is null
            ? LocalRedirect("/Account/Login?reason=SSO.NOT_LINKED")
            : await signIn.CompleteAsync(HttpContext, userId, returnUrl, HttpContext.RequestAborted);
    }
}
```

### 13-2. 로그인 화면 버튼과 로그인 제한

버튼은 `ILoginMethodProvider`를 구현해 등록하면 ID/PW 입력칸 위에 나옵니다. 문구(`LabelKey`)와 사유(`SSO.NOT_LINKED` 등)는 업무 다국어 시드에 넣습니다. `reason`은 다국어에 등록된 `SSO.` 키만 화면에 나옵니다.

```csharp
// Program.cs: builder.Services.AddScoped<ILoginMethodProvider, EntraLoginMethod>();
public sealed class EntraLoginMethod(IConfiguration configuration) : ILoginMethodProvider
{
    public bool Enabled => !string.IsNullOrEmpty(configuration["Entra:ClientId"]);
    public string LabelKey => "SSO.ENTRA_LOGIN";
    public string StartUrl => "/Gat/Entra/Start"; // 같은 사이트 경로만. returnUrl은 프레임워크가 붙인다
}
```

| 설정 | 기본값 | 바꾸면 |
| --- | --- | --- |
| `AUTH.FORM_LOGIN` | `ALL` | `SYSTEM_ONLY`: `AUTH.SYSTEM_LOGIN_IDS`의 계정만 ID/PW 로그인. 입력칸은 "다른 방법으로 로그인"을 눌러야 보이고, 서버도 거절합니다(AD 비밀번호 로그인과 협력사 로그인 포함). 거절은 접속기록에 `FAIL_METHOD`로 남고 실패 횟수에는 넣지 않습니다 |
| `AUTH.PARTNER_LOGIN` | `Y` | `N`: 협력사 전용 로그인 화면만 닫습니다. 협력사 계정은 일반 로그인 화면으로 들어올 수 있습니다 |
| `PARTNER.JOIN_ENABLED` | `Y` | `N`: 가입 신청 화면이 404가 됩니다. 이미 받은 신청은 승인할 수 있습니다 |

`SYSTEM_ONLY`로 바꾸는 순서: ① SSO 로그인이 되는지 확인 ② `sysadmin` 같은 비상용 계정의 비밀번호와 2단계 인증으로 로그인되는지 확인 ③ 설정 변경. 이미 열린 ID/PW 세션은 끊기지 않고 만료될 때까지 갑니다. 켜진 SSO 버튼이 하나도 없으면 비상용 계정이 들어올 수 있게 입력칸을 펼쳐 둡니다.

### 13-3. 알아 둘 동작

- 2단계 인증: `AUTH.SSO_MFA`(기본 Y)면 포털 코드도 입력합니다. Entra에서 이미 다단계 인증을 강제하고 있을 때만 N으로 바꿉니다. 관리자 역할은 `AUTH.SSO_MFA`와 `AUTH.ADMIN_MFA` 중 하나라도 Y면 코드를 입력합니다(`AUTH.SSO_MFA`가 N이어도 `AUTH.ADMIN_MFA`가 Y면 입력).
- 시스템 유형 계정(`sysadmin` 등)은 `AUTH.SYSTEM_LOGIN_IDS`에 있어도 SSO로 들어올 수 없습니다. 비상용으로 ID/PW 로그인을 씁니다.
- 거절되면 로그인 화면에 사유를 보여 줍니다. ID/PW 로그인과 달리 잠긴 계정이라는 것도 알려 줍니다(본인 확인이 끝난 뒤라서).
- **Entra에서 계정을 막아도 이미 열린 포털 세션은 바로 끝나지 않습니다.** 길면 `SESSION.MAX_HOURS`(기본 12시간)까지 갑니다. 퇴사 처리는 포털 계정도 함께 잠가 주세요(잠그면 다음 요청에서 끝남).
- 포털에서 로그아웃해도 Entra 로그인은 남습니다.

### 13-4. 확인 (Entra 테넌트가 있는 개발 서버)

- [ ] SSO로 로그인하면 접속기록의 방식이 `SSO`, 2단계 인증을 거치면 `SSO_MFA`이다.
- [ ] `AUTH.SSO_MFA = Y`에서 Entra 로그인 직후 2단계 인증 화면이 "시간이 지났습니다" 안내 없이 열린다.
- [ ] 잠긴 계정, 만료된 계정, 연결되지 않은 Entra 계정은 세션 없이 로그인 화면으로 간다.
- [ ] 비밀번호가 없는 계정이 비밀번호 변경 화면으로 보내지지 않는다.
- [ ] `AUTH.FORM_LOGIN = SYSTEM_ONLY`에서 일반 계정은 비밀번호가 맞아도 거절되고, 비상용 계정은 "다른 방법으로 로그인"으로 들어온다.
- [ ] 비밀번호가 없는 계정에는 비밀번호 변경 링크가 보이지 않는다.
- [ ] 마무리 주소(`/…/Complete`)를 Entra 로그인 없이 직접 열면 로그인 화면으로 간다.
