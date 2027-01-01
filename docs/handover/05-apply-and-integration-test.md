# 05. 업무 시스템 반영과 개발 서버 통합 테스트 체크리스트

기준 시점: 2026-12-20, `main` 커밋 `5130512` (프레임워크 `fw-v1.16.0`, PR #86까지).

이 문서는 프레임워크에서 시작한 업무 저장소(경비대 반출입 등, 이하 "업무 저장소")가 **프레임워크 새 버전을 받아 개발 서버에 배포하고 통합 테스트를 마칠 때까지** 빠짐없이 따라 할 수 있도록 한곳에 모은 체크리스트입니다. 업무 저장소 개발자(사람 또는 Claude Code)와 운영 담당이 같이 씁니다.

- 흩어져 있던 내용(이관 문서 04 7장, [보안 점검 반영 방법](../security/apply-to-business-repos.md), [README 작업 기록](../../README.md#작업-기록), [기술 스펙](../tech-spec.md), 단계 종료 통합 테스트 확인 목록)을 **순서대로** 엮었습니다. 자세한 설명은 각 원본 문서에 있고, 여기에는 "무엇을, 어떤 순서로, 무엇을 보고 통과로 볼지"만 적습니다.
- 각 장의 `- [ ]` 목록을 그대로 복사해 **반영 MR 본문**에 붙이고 하나씩 체크합니다(9장 양식). 해당 없는 항목은 지우지 말고 "해당 없음"과 이유를 적습니다.
- 프레임워크가 새 버전을 내면 이 문서의 4장 표와 7·8장 항목을 같은 PR에서 고칩니다(이관 문서 [README](README.md) "갱신 방법").

## 1. 전체 흐름

| 단계 | 할 일 | 누가 | 장 |
| --- | --- | --- | --- |
| 1 | 지금 버전과 받을 버전 확인, 개발 PC·러너·서버 버전 맞추기 | 업무 개발자, 운영 담당 | 2 |
| 2 | 프레임워크 태그 병합과 충돌 정리 | 업무 개발자 | 3 |
| 3 | 건너온 버전마다 업무 저장소가 할 일 반영 | 업무 개발자 | 4 |
| 4 | 업무 코드가 프레임워크 공통 규칙을 지키는지 점검 | 업무 개발자 | 5 |
| 5 | 로컬 빌드·단위 테스트·DB 통합 테스트 | 업무 개발자 | 6 |
| 6 | 개발 서버 배포(DB → 웹 → Worker) | 업무 개발자, 운영 담당 | 7 |
| 7 | 개발 서버 통합 테스트(서버·설정, 공통 화면, 업무 화면, 보안) | 업무 개발자, 현업 확인자 | 8 |
| 8 | 결과 기록, 운영 반영 판단, 문제를 프레임워크에 올리기 | 업무 개발자 | 9, 10 |

**하지 않을 것** (모든 단계 공통)

- 프레임워크 커밋 일부만 골라 가져오기(cherry-pick). 항상 태그 단위로 병합합니다.
- 업무 저장소에서 프레임워크 파일(이관 문서 [04](04-new-business-repo.md) 4장 "프레임워크 소유") 직접 수정. 프레임워크 버그는 프레임워크 저장소에 올리고 다음 태그로 받습니다(10장).
- 연결 문자열·비밀번호·서버 주소·개인 이름을 저장소, MR 본문, 테스트 결과 캡처에 넣기.
- 운영 DB에 통합 테스트 실행, 운영 DB 직접 수정.

## 2. 반영 전 준비

### 2-1. 버전 확인

- [ ] 업무 저장소가 지금 가진 프레임워크 버전을 확인했다: `git describe --tags --match "fw-v*" --abbrev=0` (또는 업무 README 첫 부분의 프레임워크 버전).
- [ ] 받을 버전을 정했다. 버전 사이를 건너뛰어도 되지만(예: `fw-v1.9.0` → `fw-v1.16.0` 한 번에), **건너온 모든 버전의 할 일**을 4장 표에서 확인한다.
- [ ] [README 작업 기록](../../README.md#작업-기록)에서 지금 버전 다음부터 받을 버전까지의 "업무 저장소가 할 일"을 읽었다.
- [ ] 받을 태그가 프레임워크 저장소에 실제로 붙어 있다(`git ls-remote --tags framework "fw-v*"`). 태그는 프레임워크 사용자가 직접 붙입니다. 없으면 붙여 달라고 요청하고 기다립니다(커밋 번호로 병합하지 않음).

### 2-2. 개발 PC·빌드 러너·서버 버전 ([기술 스펙](../tech-spec.md) 2·3장)

| 대상 | 필요한 버전 (`fw-v1.16.0` 기준) | 확인 명령 | 체크 |
| --- | --- | --- | --- |
| 개발 PC | Visual Studio 2026(18.11 이상 권장), .NET SDK **10.0.405 이상** | 저장소 폴더에서 `dotnet --version` | - [ ] |
| GitLab 러너 | .NET SDK 10.0.405 이상, `dotnet tool restore`로 SqlPackage 170.6.60 | `dotnet --version`, `dotnet tool list` | - [ ] |
| 개발·운영 웹 서버 | ASP.NET Core **Hosting Bundle 10.0.16 이상**, 설치 후 `iisreset` | `dotnet --list-runtimes` → `Microsoft.AspNetCore.App 10.0.16` 이상 | - [ ] |
| 웹 서버 | Microsoft Edge 최신(PDF 변환), 한국어·중국어 글꼴 | Edge 버전, `C:\Windows\Fonts` | - [ ] |
| DB 서버 | SQL Server 2022 최신 CU, 호환성 수준 160, `READ_COMMITTED_SNAPSHOT ON` | `SELECT @@VERSION`, `sys.databases` | - [ ] |

- Visual Studio 2022는 SDK 10.0.1xx만 쓸 수 있어 지금 `global.json`과 맞지 않습니다([.NET 10 되돌림 안내](../upgrade/rollback-net10.md)).
- 업무 시스템마다 웹 서버가 따로 있으면 서버마다 설치합니다.

### 2-3. 미리 받아 둘 것

- [ ] 개발 DB의 `COPY_ONLY` 전체 백업(7-1). DB 재배포가 있는 버전이면 필수.
- [ ] 개발 웹 서버의 현재 배포 폴더, `appsettings.Production.json`, Data Protection 키 폴더 사본.
- [ ] 개발 서버 테스트 계정: 본사 관리자(`PORTAL_ADMIN`), 본사 일반 사용자 2명(다른 부서), 협력사 사용자 2명(다른 회사), 읽기 권한만 있는 사용자, AD 계정(회사 PC에서만), 이메일이 등록된 협력사 계정. 계정 이름과 비밀번호는 문서·MR에 적지 않습니다.
- [ ] 통합 테스트용 DB를 **개발 DB와 따로** 준비했다(예: 개발 DB 서버의 `PORTAL_IT` 또는 개발 PC docker의 `PORTAL_LOCAL`). 통합 테스트는 테스트마다 롤백하지만 표 제약을 잠시 끄는 테스트가 있어 데이터가 있는 개발 DB에는 돌리지 않습니다.

## 3. 프레임워크 병합 (주의사항)

```bash
git fetch framework --tags
git checkout develop && git pull
git checkout -b chore/framework-fw-v1.16.0
git merge fw-v1.16.0
```

### 3-1. 충돌이 날 수 있는 파일과 푸는 기준

충돌은 이관 문서 [04](04-new-business-repo.md) 5장의 "공유 접점"에서만 나야 정상입니다. 그 밖의 프레임워크 파일에서 충돌이 나면 업무 저장소가 프레임워크 파일을 고친 것이므로, **프레임워크 쪽을 택하고** 업무 쪽 수정은 10장대로 프레임워크에 올립니다.

| 파일 | 푸는 기준 |
| --- | --- |
| `global.json`, `Directory.Build.props`, `Directory.Packages.props` | SDK·대상 프레임워크·Microsoft 패키지·보안 고정 줄은 **프레임워크 값**. `<Version>`과 업무 전용 패키지 줄은 업무 값 |
| `db/Portal.Database/Scripts/PostDeployment.sql` | 프레임워크 내용 그대로 두고 업무 시드 `:r` 줄을 맨 끝에 다시 붙임 |
| `src/Portal.Web/Program.cs`, `src/Portal.Worker/WorkerServices.cs` | 프레임워크 내용 그대로 두고 업무 등록 줄(업무 Service, `IExternalCredentialValidator`, 업무 `MapApi`, 업무 작업)을 맨 끝 쪽에 다시 붙임 |
| `src/Portal.Web/appsettings.json` | 프레임워크 키를 모두 남김(`Portal:ForwardedHeaders`, `Portal:Ui`, `Portal:Pdf` 등). 서버별 값은 이 파일이 아니라 서버의 `appsettings.Production.json`에 둠 |
| `src/Portal.Web/web.config` | 프레임워크 파일 기준, 업무에 꼭 필요한 설정만 더함. 첨부 한도를 30MB보다 크게 쓰면 `maxAllowedContentLength`만 올림 |
| `eng/allowed-packages.txt` | 프레임워크 값. 업무 전용 패키지는 프레임워크 허용 목록에 먼저 넣어 달라고 요청 |
| 로그인·레이아웃 뷰를 복사해 쓴 업무 뷰 | 프레임워크 뷰로 교체(로그인 `Enc` 필드, `<meta name="fw-user">`가 빠지면 로그인·세션 확인이 깨짐) |

### 3-2. 병합 직후 확인

- [ ] `git diff --stat fw-v<이전> fw-v<새> -- db/Portal.Database db/seed` 로 DB 변경 파일 목록을 보고 4장 표와 맞는지 확인했다.
- [ ] 업무 저장소가 덮어쓴 프레임워크 SP가 없는지 확인했다. 아래 결과가 있으면 프레임워크 쪽을 기준으로 다시 합친다.

```bash
# 프레임워크 SP를 업무 폴더에서 같은 이름으로 다시 만든 경우
git grep -n -E "CREATE (OR ALTER )?PROCEDURE \[?FW\]?\." -- 'db/Portal.Database' ':!db/Portal.Database/FW'
```

- [ ] `<Version>`(업무 값), 업무 README의 프레임워크 버전 표기를 새 태그로 고쳤다.
- [ ] 업무 저장소의 `CLAUDE.md`를 이관 문서 [new-repo-CLAUDE.md](new-repo-CLAUDE.md)의 새 규칙과 맞췄다.

## 4. 버전별로 업무 저장소가 할 일 (누적표)

지금 버전 다음 줄부터 받을 버전까지 **모든 줄**을 처리합니다. "DB 재배포"가 하나라도 "있음"이면 7-1의 DB 배포를 합니다. 자세한 설명은 오른쪽 링크입니다.

| 버전 | DB 재배포 | 깨지는 변경 | 업무 저장소가 할 일 | 자세히 |
| --- | --- | --- | --- | --- |
| `fw-v1.1.0` | 있음 | 없음 | 화면 디자인 개편 후 업무 화면 모양 확인 | README |
| `fw-v1.2.0` | 있음 | 댓글 SP 3개 `@P_BOARD_CD`, `IBoardService` 댓글 메서드 `boardCd` | 첨부 묶음 저장 업무 SP 검증(5-1), 기록 단위 권한(5-2), `web.config` | [보안 반영](../security/apply-to-business-repos.md) 1~5장 |
| `fw-v1.2.1` | 있음 | 없음 | 쪽 나눔 없는 목록 SP는 `P_PAGE_NO` 없이 호출 가능 | README |
| `fw-v1.3.0` | 있음(시드) | 없음 | 같은 이름의 업무 컨트롤러·뷰(내 정보, 메뉴·다국어 관리 등)가 있으면 프레임워크 것으로 교체 | README |
| `fw-v1.4.0` | 있음(시드) | 로그인 뷰 `Enc` 필드 | AD 로그인 쓰면 `IExternalCredentialValidator` 구현·등록, `AUTH.AD_MFA` 설정. 로그인 뷰 복사본 교체 | README |
| `fw-v1.5.0` | 있음 | 없음 | 업무 메일은 `USP_MSG_QUEUE_SAVE @P_FROM_USER_ID`, `MAIL.FROM_NAME`, 메일 서버 허용 시에만 `MAIL.ALLOW_USER_FROM = Y` | README |
| `fw-v1.6.0` | 있음(시드) | 레이아웃 뷰 복사본 | 회사 디자인은 `Profiles/<시스템명>/` 새로 추가, 서버 `Portal:Ui:Profile`, Worker에도 `Profile`·`ProfileRoot` | [개발 가이드](../dev-guide.md) 12장 |
| `fw-v1.7.0` | 없음 | 없음 | 할 일 없음(웹 글꼴은 선택) | README |
| `fw-v1.8.0` | - | - | **철회된 버전**. 이미 병합했으면 `fw-v1.9.0`을 받고 `DOTNET_ROLL_FORWARD=Major` 삭제 | [되돌림 안내](../upgrade/rollback-net10.md) |
| `fw-v1.9.0` | 없음 | SDK·런타임 | VS 2026, SDK 10.0.405, 서버 Hosting Bundle 10.0.16 (2-2) | [되돌림 안내](../upgrade/rollback-net10.md) |
| `fw-v1.10.0` | 없음 | 검증이 항상 적용 | `ApiResult`·`[FromBody]` Action에서 화면이 보내지 않는 값의 `[Required]` 제거. 일괄 처리 건수 상한은 서비스에도 | [보안 반영](../security/apply-to-business-repos.md) 7장 |
| `fw-v1.11.0` | 없음 | `IPortalConfig.GetProtected` | 비밀값(SECRET) 설정은 `GetProtected`로 읽음, 테스트 대역에 메서드 추가, 메일 템플릿 한 번씩 다시 저장 | 같은 곳 7-1 |
| `fw-v1.12.0` | 있음 | `PasswordService.ChangeAsync` 오버로드 | 화면 로그인하는 SYSTEM 계정은 `AUTH.SYSTEM_LOGIN_IDS`에, 업무 화면 비밀번호 변경은 `ChangeAsync(현재, 새, SessionCookie.Read(Request), ct)` | 같은 곳 7-1 |
| `fw-v1.13.0` | 없음 | `OutboundRequest.Idempotent`가 `bool?` | 상대에 기록이 남는 GET 송신은 `Idempotent: false`(가능하면 POST), 프록시·L4 뒤면 `Portal:ForwardedHeaders`, 엑셀은 `ExcelReader`로만 | 같은 곳 7-1 |
| `fw-v1.14.0` | 있음 | `IBoardService.GetPostAsync(postId, boardCd, …)` | 부르는 곳 수정, 개인정보 저장 업무는 파기 작업(5-7), GAT 보안 항목(5-8) | 같은 곳 7-2, 7-3 |
| `fw-v1.15.0` | 있음 | 세션이 브라우저·IP에 묶임 | 업무 JS는 `fw.ajax`·`fw.upload`만(5-3), 프록시 뒤면 `Portal:ForwardedHeaders` 필수, 세션 SP를 덮어썼으면 다시 합침 | 같은 곳 8장 |
| `fw-v1.16.0` | 있음 | `USP_FILE_SAVE @P_DETECTED_TYPE_CD` 필수 | 업로드는 `FileService.UploadAsync`만, 업무 확장자는 `FILE_EXT.ATTR1`, **배포 전 `db/ops/precheck-fw-v1.16.0.sql` 0행**, `OpenInline` → `OpenInlineAsync` | 같은 곳 8장 |
| `fw-v1.17.0` | 있음 | 없음(웹보다 DB 먼저) | 첨부를 쓰는 업무 프로그램마다 기록 단위 권한 SP 작성·`AddFileGroupAccessSp` 등록(5-12), 모두 등록한 뒤 `FILE.RECORD_VIEW_STRICT = Y` | 같은 곳 9장 |
| `fw-v1.18.0` | 있음 | 없음(DB 먼저 또는 함께) | 감사자 역할을 주는 사람을 시스템 관리자로 바꾸고, 12시간 넘게 켜 두는 현황판 계정이 있으면 `SESSION.MAX_HOURS` 검토. 업무 SP가 역할·권한 표에 직접 쓰면 공통 검사 함수 사용 | 같은 곳 10장 |
| `fw-v1.19.0` | 있음 | 2단계 인증 뷰(`Mfa.cshtml`) 복사본이 있으면 교체(DB 먼저 또는 함께) | 보안 설정을 바꾸는 담당자가 시스템 관리자인지 확인, 외부 API 클라이언트에 토큰 재발급 안내, 업무 첨부 SP에 `EDIT_YN`과 `@P_RECORD_GROUP_ID` 반영 | 같은 곳 11장 |
| `fw-v1.20.0` | 없음 | 없음(테스트만) | 단위 테스트 `SpSecurityRuleTests`에 걸린 업무 SP를 고치거나 이유를 적음 | 같은 곳 12장 |
| `fw-v1.20.1` | 없음 | 없음(점검 도구만) | 업무 저장소에서 `/web-security-audit`로 업무 영역을 한 번 점검(8-7) | 같은 곳 6장 |
| `fw-v1.21.0` | 있음 | 로그인·비밀번호 변경 뷰 복사본이 있으면 교체(DB 먼저 또는 함께) | SSO를 쓰는 저장소만: `IExternalSignIn`으로 로그인 마무리, `ILoginMethodProvider`로 버튼 등록, `AUTH.SSO_MFA`·`AUTH.FORM_LOGIN` 결정. 안 쓰면 할 일 없음 | 같은 곳 13장 |
| `fw-v1.22.0` | 없음 | 없음 | 새 탭으로 열 업무 링크에 `data-tab="Y"`. 같은 일을 하던 업무 스크립트는 정리(선택) | README, [개발 가이드](../dev-guide.md) 5장 |
| `fw-v1.22.1` | 있음(시드 05, 설명만) | 없음 | 없음. 긴 글 칸이 있는 업무 그리드는 `wrap: true`(선택) | README |
| `fw-v1.22.2` | 없음 | 200열·20MB를 넘는 엑셀은 거절 | 엑셀 임시 조치(예: `ExcelGuard`) 삭제, 업무 모델의 `PageNo`는 `Range(1, 100000)` 이하, 업무 설정 키는 `BIZ.`으로 시작 | README, [개발 가이드](../dev-guide.md) |
| `fw-v1.23.0` | 있음(시드 05, 설정 키 2개) | 없음 | 필요하면 설정 관리에서 `SITE.MARK_TEXT`·`UI.AVATAR_TEXT`를 정함. 레이아웃 뷰나 `portal.css`를 복사해 쓰는 곳이 있으면 맞춤 | README, [개발 가이드](../dev-guide.md) 12장 |

깨지는 변경을 한 번에 찾는 명령(업무 코드에서 결과가 있으면 고침):

```bash
git grep -n -E "USP_COMMENT_(GET_LIST|SAVE|DEL)|GetCommentsAsync|SaveCommentAsync|DeleteCommentAsync|GetPostAsync\(|USP_POST_GET|USP_FILE_SAVE|OpenInline\(|ChangeAsync\(|Idempotent|GetString\(\"(MAIL|LDAP|API)\." \
  -- 'src' 'db/Portal.Database' ':!src/Portal.Core' ':!src/Portal.Data' ':!src/Portal.Security' ':!src/Portal.Infrastructure' ':!src/Portal.Framework.Web' ':!src/Portal.Web/Areas/Board' ':!src/Portal.Web/Areas/Sys' ':!db/Portal.Database/FW' ':!db/Portal.Database/LOG'
git grep -n -E "\bfetch\(|XMLHttpRequest" -- 'src/Portal.Web/wwwroot/js' ':!src/Portal.Web/wwwroot/js/fw*.js'
git grep -n -E "ErrorMessage\s*=\s*\"" -- 'src/**/*.cs'
```

## 5. 업무 코드 공통 규칙 점검

프레임워크가 강제하지 못하고 업무 코드가 지켜야 하는 규칙입니다. 반영 때마다 새로 생긴 업무 코드까지 다시 봅니다.

| # | 규칙 | 확인 방법 | 체크 |
| --- | --- | --- | --- |
| 5-1 | 업무 표에 `FILE_GROUP_ID`를 저장하는 SP는 "그 행이 이미 가진 묶음" 또는 "본인이 올린 확정 전 묶음"만 받음 | `git grep -l USP_FILE_GROUP_CONFIRM_EXEC -- db/Portal.Database ':!db/Portal.Database/FW'` 결과 SP마다 확인 코드와 통합 테스트 3종 | - [ ] |
| 5-2 | 기록 단위 권한: 한 건 조회·수정·삭제 SP도 목록과 같은 회사·부서·본인 조건, 자식 기록은 부모를 JOIN으로 확인, 권한 없으면 `MSG.NOT_FOUND` | 업무 SP 목록과 대조 | - [ ] |
| 5-3 | 업무 JS는 `fw.ajax`·`fw.upload`만 사용. 꼭 `fetch`를 쓰면 `X-Portal-User` 헤더(`<meta name="fw-user">` 값)를 붙이고 409면 새로 고침 | 4장 두 번째 grep | - [ ] |
| 5-4 | 첨부는 `FileService`(`UploadAsync`·`OpenDownloadAsync`·`OpenInlineAsync`·`OpenZipAsync`)만. SP `USP_FILE_SAVE` 직접 호출, `TB_FILE` 직접 INSERT 없음 | 4장 첫 grep | - [ ] |
| 5-5 | 엑셀은 `ExcelReader`, HTML 본문은 `HtmlSanitizer.Sanitize`, 메일 본문은 `SanitizeMail`. 정규식으로 HTML을 거르지 않음 | `git grep -n -E "SpreadsheetDocument.Open|Regex.*<" -- 'src/Portal.Web/Areas'` | - [ ] |
| 5-6 | 입력 검증 메시지는 다국어 키(`MSG.GAT_...`), 문구는 업무 시드 `TB_LANG_RESOURCE`에 ko/en/zh | 4장 세 번째 grep | - [ ] |
| 5-7 | 개인정보를 저장하는 업무는 보관 기간 설정 키와 파기 작업(`스키마.USP_JOB_..._PII_PURGE_EXEC`, `TB_JOB` 시드) | [보안 반영](../security/apply-to-business-repos.md) 7-3 | - [ ] |
| 5-8 | GAT 보안 항목: 일괄 처리 건수 상한(1~200) 서비스 코드에도, 이력·엑셀 조회 기간·건수 상한, 차량 개명 시 숨김 이력 확인, EAI 보고·취소 POST + `Idempotent: false` + https | [보안 반영](../security/apply-to-business-repos.md) 7-2 | - [ ] |
| 5-9 | 비밀값은 `TB_CONFIG` 형식 SECRET + `GetProtected`. 저장소·`appsettings.json`에 비밀값 없음 | `git grep -n -i -E "password=|pwd=|secret\"\s*:" -- ':!tests'` | - [ ] |
| 5-10 | 업무 경로(`/Gat/...`)가 모두 `TB_PROGRAM_API` 시드에 있고 권한 매트릭스 테스트가 통과 | `PermissionMatrixTests` | - [ ] |
| 5-11 | 연결 문자열에 `Encrypt=False` 없음(드라이버 기본 `Encrypt=True` 유지). DB 통신 암호화는 이 기본값에 기대고 코드로 강제하지 않음 | 서버 `appsettings.Production.json`, CI 변수 | - [ ] |
| 5-12 | 업무 기록 첨부의 기록 단위 권한: 첨부를 쓰는 프로그램마다 `AddFileGroupAccessSp`(또는 `IFileGroupAccessPolicy`) 등록, SP 조건은 한 건 조회 SP와 같음 | `git grep -n AddFileGroupAccessSp -- src/Portal.Web/Program.cs`를 [보안 반영](../security/apply-to-business-repos.md) 9-2의 프로그램 조회 결과와 대조 | - [ ] |

## 6. 로컬 테스트 (개발 PC)

테스트 규칙: 기능 MR은 단위 테스트만, 프레임워크 반영 MR과 단계 종료는 DB 통합 테스트까지 돌립니다. 단위 테스트가 실패하거나 문제를 드러내면 통합 테스트도 돌립니다.

- [ ] `dotnet build Portal.sln -c Release` (경고 0, 경고 = 오류)
- [ ] `dotnet test Portal.sln -c Release --no-build --filter "Category!=Integration"` (단위·아키텍처·웹 화면 테스트)
- [ ] 통합 테스트용 DB를 새로 만들어 배포: Windows `./db/ops/local-setup.ps1 -Server localhost -Database PORTAL_LOCAL`, 맥·리눅스 `./db/ops/local-docker.sh setup`
- [ ] `dotnet test tests/Portal.IntegrationTests -c Release` (`PORTAL_TEST_DB` 또는 `local-docker.sh test`). 기준: 실패 0. PDF 브라우저 테스트 2건은 `PORTAL_PDF_BROWSER`가 없으면 건너뜀(정상)
- [ ] 업무 통합 테스트(`tests/Portal.IntegrationTests/Gat/`)도 같은 실행에 포함되어 통과
- [ ] 실패가 있으면 그 테스트만 다시 돌리며 고친다. 프레임워크 테스트가 실패하면 업무 저장소에서 테스트를 고치지 말고 10장대로 올린다
- [ ] `dotnet list package --vulnerable --include-transitive` 결과 없음
- [ ] 로컬 실행(`dotnet run --project src/Portal.Web`)으로 로그인·업무 화면 한 바퀴

## 7. 개발 서버 배포

설계서 [17장](../framework-design.md) 운영 배포 절차를 개발 서버에 그대로 적용합니다. 개발 서버에서 연습한 순서를 운영 배포 때 그대로 씁니다.

### 7-1. DB 배포 (DB 재배포가 있는 버전)

- [ ] 개발 DB `COPY_ONLY` 전체 백업을 받았다.
- [ ] 받는 버전에 배포 전 점검 스크립트가 있으면 실행했고 결과가 기준대로다. `fw-v1.16.0`: `db/ops/precheck-fw-v1.16.0.sql` **0행**. 행이 나오면 업무 담당자와 정해 고친 뒤 배포(그대로 배포하면 `CK_TB_FILE_EXT_MATCH` 생성이 실패).
- [ ] 변경 스크립트를 만들어 검토했다. 데이터 손실 경고가 있으면 중단하고 원인을 확인한다.

```powershell
dotnet tool restore
dotnet build db/Portal.Database -c Release
dotnet sqlpackage /Action:Script /SourceFile:db/Portal.Database/bin/Release/Portal.Database.dacpac `
  /Profile:db/Portal.Database/Portal.Database.publish.xml /TargetConnectionString:"<개발 DB 연결 문자열>" /OutputPath:deploy-dev.sql
```

- [ ] 검토할 점: 표 재작성(열 추가 위치) 경고와 데이터 보존, 새 제약이 기존 데이터에 걸리지 않는지, 업무 표(`GAT` 등)·레거시 표를 건드리는 문장이 없는지(레거시 표는 배포 대상이 아님), 로그 파티션 경계를 바꾸는 문장이 없는지.
- [ ] 같은 dacpac으로 `/Action:Publish` 배포했다. 배포 후 시드(`MERGE`)가 자동 실행되어 새 설정 키·다국어 문구·공통코드가 들어갔다.
- [ ] 배포 후 확인 쿼리:

```sql
-- 새 설정 키가 들어갔는지 (fw-v1.15.0~1.16.0 예)
SELECT CONFIG_KEY, CONFIG_VAL FROM FW.TB_CONFIG
 WHERE CONFIG_KEY IN ('SESSION.BIND_UA','SESSION.BIND_IP','SESSION.ROTATE_MINUTES','FILE.VERIFY_HASH','FILE.ZIP_INSPECT');
-- 사이트에서 바꿔 둔 설정이 시드로 덮이지 않았는지 (MAIL.*, AUTH.*, FILE.MAX_SIZE_MB, SITE.* 등 사이트 값과 비교)
-- 앱 계정 권한: portal_app 역할만, EXECUTE 외 권한 없음
```

### 7-2. 웹 배포

- [ ] 사이트 루트에 `app_offline.htm`을 두고 앱 풀을 멈췄다.
- [ ] 현재 배포 폴더를 `releases\<이전버전>`으로 남기고, 새 `dotnet publish -c Release` 결과를 `releases\<새버전>`에 풀어 IIS 경로를 바꿨다.
- [ ] 서버의 `appsettings.Production.json`(저장소에 넣지 않음)을 확인했다.

| 키 | 확인 |
| --- | --- |
| `ConnectionStrings:Portal` | `Encrypt=False` 없음. 앱 계정은 `portal_app` 역할만 가진 SQL 계정 또는 앱 풀 계정 |
| `Portal:DataProtection:KeyPath` | 웹·Worker가 **같은 폴더**, 앱 풀 계정 쓰기 권한, 백업 대상. 이 키를 잃으면 모든 사용자 재로그인·암호화 설정값 재입력 |
| `Portal:File:StorageRoot` | 첨부 저장 폴더, 앱 풀 계정 쓰기 권한, 웹 루트 밖, 백업 대상 |
| `Portal:Ui:Profile`, `ProfileRoot` | 회사 프로필 이름(기본 `default`) |
| `Portal:ForwardedHeaders:KnownProxies` / `KnownNetworks` | 프록시·L4·WAF 뒤면 **반드시** 장비 주소. 없으면 모든 요청 IP가 장비 IP가 되어 IP 바인딩·허용 IP·접속기록이 무의미. 직접 붙는 서버는 비움 |
| `Portal:Pdf:BrowserPath` | 서버 Edge 경로(기본값과 다를 때) |
| `Api__SigningKey` (환경 변수) | 외부 API를 쓰면 Base64 32바이트 이상. 운영 모드에서 비면 시작 실패 |

- [ ] 앱 풀 시작 → 서버 자신에서 `https://localhost/health`가 새 버전(`1.16.0` 등)을 보인다 → `app_offline.htm` 제거.

### 7-3. Worker(배치) 배포

- [ ] `Portal.Worker` Windows 서비스를 멈추고 새 빌드로 바꾼 뒤 시작했다.
- [ ] Worker의 `appsettings.Production.json`: 웹과 같은 연결 문자열·`DataProtection:KeyPath`·`File:StorageRoot`, 메일 레이아웃을 쓰면 `Ui:Profile`과 웹 `Profiles` 폴더 경로(`ProfileRoot`), `Scheduler:TimeZone`.
- [ ] 서비스 복구 옵션(`sc.exe failure`)이 설정되어 있다.
- [ ] 작업 관리 화면에서 작업 하나를 [지금 실행]해 실행 이력이 "성공"으로 남는다.

## 8. 개발 서버 통합 테스트 확인 사항

Edge(최신)로 확인합니다. 결과는 9장 양식에 "통과 / 실패(내용) / 해당 없음(이유)"으로 남깁니다. 실패는 캡처하되 개인 이름·사번·사업자번호가 보이면 가립니다.

### 8-1. 서버·설정

- [ ] `/health`: 서버 자신에서는 버전이 보이고, 다른 PC에서는 버전이 보이지 않는다.
- [ ] 응답 헤더: `Server`·`X-Powered-By` 없음, `Strict-Transport-Security: max-age=31536000; includeSubDomains`, CSP `script-src 'self'`.
- [ ] `TRACE`·`PROPFIND` 요청 405/404, `/App_Data/`·`/keys/`·`/logs/` 404, 디렉터리 목록 없음, 한도보다 큰 업로드 413.
- [ ] 위 세 줄은 점검 도구로 한 번에: `Test-WebSecurity.ps1 -Url https://<개발 서버> -OutFile result.md` (`.claude/skills/web-security-audit/scripts/`, 사내 인증서면 `-SkipCertificateCheck`).
- [ ] 접근 기록 화면에서 내 PC의 실제 IP가 보인다(장비 IP가 아님). 프록시 뒤 서버면 `ForwardedHeaders` 설정 확인.
- [ ] DB 통신 암호화: DB 서버에서 아래 쿼리로 웹 서버 연결이 `encrypt_option = TRUE`. 필요하면 패킷 캡처로 SP 이름이 평문으로 보이지 않는지 확인(1433 포트).

```sql
SELECT c.client_net_address, c.encrypt_option, s.program_name
  FROM sys.dm_exec_connections c JOIN sys.dm_exec_sessions s ON s.session_id = c.session_id
 WHERE s.program_name LIKE '%SqlClient%' OR s.login_name = '<앱 계정>';
```

### 8-2. 로그인·세션 (fw-v1.4.0, 1.12.0, 1.15.0)

- [ ] 본사 ID/PW 로그인, 첫 로그인 비밀번호 변경, 5회 실패 잠금(`PWD.LOCK_COUNT`)과 관리자 해제.
- [ ] 협력사 전용 로그인(`/Account/PartnerLogin`): 협력사 성공, 본사 계정 거절, 2단계 인증(인증 앱, 이메일 인증번호).
- [ ] AD 로그인(회사 PC, AD를 쓰는 업무만): 사번 로그인, `AUTH.AD_MFA` 설정대로 MFA, AD 서버가 안 될 때 안내 문구.
- [ ] SSO 로그인(SSO를 쓰는 업무만, 실제 Entra 테넌트): [보안 반영](../security/apply-to-business-repos.md) 13-4의 확인 항목.
- [ ] 로그인 요청 본문에 ID·비밀번호 평문이 없다(개발자 도구 네트워크 탭, `Enc` 필드).
- [ ] 브라우저 A에서 로그인한 세션 쿠키를 다른 브라우저 B에 복사하면 B는 로그인 화면으로 가고, 접속기록에 `HIJACK` 종료가 남는다(`SESSION.BIND_UA`).
- [ ] 같은 PC에서 사용자 1로 화면을 연 뒤 다른 탭에서 사용자 2로 다시 로그인하면, 첫 탭의 다음 저장·조회가 "사용자가 바뀌었습니다" 안내 후 새로 고침된다(409 `MSG.USER_CHANGED`).
- [ ] 16분 이상 화면을 쓰는 동안 세션이 끊기지 않는다(`SESSION.ROTATE_MINUTES` 토큰 교체). 여러 탭에서 동시에 조회해도 로그아웃되지 않는다.
- [ ] 무선 AP 이동·VPN 재연결 사용자가 있는 사이트면 IP가 바뀔 때 재로그인되는지 확인하고, 민원이 예상되면 `SESSION.BIND_IP` 결정을 기록한다.
- [ ] 브라우저 2개로 로그인 → 한쪽에서 비밀번호 변경 → 다른 쪽은 다음 클릭에서 로그인 화면.
- [ ] 로그아웃 후 뒤로 가기로 이전 화면 내용이 보이지 않는다.
- [ ] `SYS.MAINTENANCE_MODE = Y`: 일반 사용자 로그아웃·로그인 거절, 관리자는 계속 사용 → N으로 되돌림.

### 8-3. 권한·메뉴·공통 화면

- [ ] 역할별 메뉴 트리가 권한대로 보이고, 권한 없는 주소를 직접 열면 403, 읽기만 있는 사용자에게 저장·삭제 버튼이 없고 API를 직접 불러도 403.
- [ ] 즐겨찾기 추가·해제, 다국어(ko/en/zh) 전환 시 업무 화면 문구·메시지가 모두 바뀐다(키가 그대로 보이면 문구 누락).
- [ ] 공통코드·설정 관리·메뉴 관리 저장, 공지 팝업, 대시보드 위젯.
- [ ] 게시판: 글 쓰기·수정·답글·댓글·첨부, 주소의 게시판 코드를 바꿔 열면 404이고 조회 수 그대로, 협력사 계정은 공개 대상 회사 글만.
- [ ] 회사 디자인 프로필(쓰는 경우): 로고·파비콘·색·로그인 배치·레포트·메일 서식.

### 8-4. 첨부 (fw-v1.2.0, 1.16.0, 1.17.0)

- [ ] 업무 화면과 게시판에서 허용 확장자(pdf, xlsx, hwp, 사진 등) 올리기·받기·지우기.
- [ ] `exe`를 `pdf`로 이름만 바꿔 올리면 거부(`MSG.FILE_CONTENT_MISMATCH`), 매크로 문서(docm)를 docx로 바꾸면 거부, HTML·스크립트가 든 txt 거부.
- [ ] 비밀번호를 건 xlsx·docx는 허용 형식에 `OOXML_ENC`가 있을 때만 올라간다(업무 정책과 맞는지).
- [ ] 업무에서 추가한 확장자의 `FILE_EXT.ATTR1`이 채워져 있고 실제 파일이 올라간다.
- [ ] 남의 비밀글·남의 확정 전 묶음 파일 번호로 `/File/Download?fileId=…` → 404. 읽기만 있는 사용자가 남의 첨부 삭제 → 403.
- [ ] 업무 기록을 볼 수 없는 같은 회사 사용자(프로그램 읽기 권한은 있음)가 그 기록의 첨부 번호로 목록·다운로드·사진·ZIP → 404, 볼 수 있는 사용자는 정상(fw-v1.17.0, 5-12).
- [ ] 업무 저장 API에 남의 `FILE_GROUP_ID`를 넣어 보내면 `MSG.NOT_FOUND`(5-1).
- [ ] 저장소의 파일 하나를 바꿔 두고 받으면 `MSG.FILE_INTEGRITY`와 오류 로그(첨부 무결성 오류). 확인 뒤 원래 파일로 되돌린다.
- [ ] 이전 버전에서 올린 첨부도 그대로 받아진다.

### 8-5. 엑셀·레포트·PDF·메일·배치·외부 API

- [ ] 업무 엑셀 업로드: Excel과 한셀에서 저장한 파일 모두 성공, 잘못된 행 안내, 엑셀 다운로드(개인정보 화면이면 사유 입력과 접속기록).
- [ ] 레포트 미리보기·PDF(서버 Edge 헤드리스, 한국어·중국어 글꼴, 바닥글·쪽 번호), 백그라운드 생성과 내 레포트 내려받기. IIS 앱 풀 계정에서 Edge가 뜨는지가 핵심.
- [ ] 메일: 설정 관리에 SMTP 계정·비밀번호를 넣고 메일 대기열 발송, 이메일 인증번호 메일 도착, 보내는 사람 표시(`MAIL.FROM_NAME`).
- [ ] 배치: 업무 작업과 프레임워크 작업(로그 파티션, 휴면 안내 등)이 [지금 실행]으로 성공. 개발 DB에서 휴면·협력사 만료·비밀번호 만료 안내 작업의 대상 수를 먼저 조회해 한꺼번에 메일이 나가지 않는지 확인.
- [ ] 개인정보 파기 작업(있으면): 보관 기간 0이면 아무것도 지우지 않고, 기간을 정하면 기준보다 오래된 값만 비운다.
- [ ] 외부 API(쓰면): `/api/v1/token` → 업무 API, 허용 IP가 실제 클라이언트 주소로 판단, `LOG.TB_API_LOG`에 민감 값이 가려짐. 송신(EAI)은 실제 대상 하나로 인증·제한 시간·재시도 없음(`Idempotent: false`) 확인.

### 8-6. 업무 화면 (업무마다 채움)

업무 저장소의 `docs/business/`에 화면별 시나리오를 두고 여기서 체크합니다. 최소 기준:

- [ ] 화면마다 조회·등록·수정·삭제·엑셀·인쇄가 권한대로 동작한다.
- [ ] 회사·부서·본인 범위: 다른 회사 사용자로 같은 기록 번호를 주소·API에 넣으면 `MSG.NOT_FOUND`(5-2).
- [ ] 일괄 처리에 201건을 보내면 400, 이력 조회에 최대 기간을 넘는 조건을 주면 안내(5-8).
- [ ] 레거시 업무 표를 읽고 쓰는 화면이 기존 시스템과 같은 결과를 낸다(같은 조건으로 건수·합계 비교).
- [ ] 응답 속도: 주요 조회 화면 2초 이내(개발 DB 데이터량 기준, 느린 SP는 실행 계획 확인).

### 8-7. 보안 재점검

- [ ] 업무 저장소에서 Claude Code로 `/web-security-audit 업무 영역(Areas/Gat, db/Portal.Database/GAT)만 점검해줘` 실행, 결과 `docs/security/<날짜>-security-audit.md`에 취약 0건(또는 조치 계획).
- [ ] 접속기록·감사 로그·개인정보 접속기록에 이번 테스트 동작이 남았다(로그 10년 보관 대상).

### 8-8. 되돌리기 연습 (DB 변경이 있는 반영이면 권장)

- [ ] IIS 경로를 `releases\<이전버전>`으로 되돌려 1분 안에 이전 버전이 뜨는지 확인했다(DB 변경이 이전 프로그램과 호환되는지).
- [ ] DB까지 되돌려야 할 때 7-1의 백업으로 복원하는 순서를 기록했다.

## 9. 결과 기록과 운영 반영 판단

반영 MR 본문 양식:

```markdown
## 프레임워크 반영: fw-v<이전> → fw-v<새>

### 반영한 할 일 (4장)
- fw-v1.15.0: fetch 직접 호출 2곳 fw.ajax로 변경 (gat/carry-list.js, ...)
- fw-v1.16.0: precheck 0행 확인, FILE_EXT ATTR1에 HWPX 추가
- 해당 없음: fw-v1.14.0 GetPostAsync (호출 없음)

### 테스트 결과
- 빌드 경고 0 / 단위 N건 통과 / 통합 N건 통과, 0 실패, 2 건너뜀(PDF)
- 개발 서버 배포: <날짜>, DB 변경 스크립트 검토자 <역할>
- 8장 체크리스트: 통과 N / 실패 N / 해당 없음 N (실패·해당 없음 항목과 이유)

### 운영 반영 때 주의
- (예) 운영도 L4 뒤 → KnownProxies 값 운영 장비로
```

운영 반영 기준:

- [ ] 6장 테스트 실패 0, 8장 필수 항목 실패 0(실패가 있으면 원인과 처리 계획을 적고 운영 반영을 미룸).
- [ ] 운영 서버도 2-2 버전을 맞췄다(Hosting Bundle은 운영 배포 전에 따로 설치·`iisreset`).
- [ ] 운영 DB에서도 배포 전 점검 스크립트 0행, 변경 스크립트를 운영 DB 대상으로 다시 만들어 검토.
- [ ] 정기 점검 시간 공지(공지 팝업), 운영 `COPY_ONLY` 백업, 7장 순서 그대로.
- [ ] 운영 첫 실행 주의: 휴면·협력사 만료·비밀번호 만료 안내 작업은 운영 데이터로 대상 수를 먼저 확인, MFA 정책 Y 사이트는 배포 직후 사용자가 한 번 다시 로그인, IP 바인딩으로 재로그인 민원 가능(8-2).

## 10. 문제를 찾았을 때

| 상황 | 할 일 |
| --- | --- |
| 프레임워크 파일·프레임워크 테스트의 버그 | 업무 저장소에서 고치지 않고 프레임워크 저장소에 이슈나 요청서(예: `docs/framework-request-<주제>.md`)를 올림. 운영 긴급이라 업무 저장소에서 먼저 고쳤다면 같은 수정을 바로 프레임워크에 올리고 다음 병합 때 프레임워크 쪽을 택함 |
| 업무 코드가 새 규칙에 걸림 | 4·5장 해당 줄대로 업무 코드를 고침 |
| 설정값이 사이트와 맞지 않음(예: IP 바인딩 민원, 허용 형식) | 설정 관리 화면·공통코드에서 바꾸고 결정 내용을 업무 `docs/business/`에 남김. 모든 업무에 필요한 기본값 변경이면 프레임워크에 요청 |
| 실제 서버에서만 나는 문제(IIS 권한, Edge, 프록시, 글꼴) | 원인과 해결을 업무 저장소 운영 문서에 남기고, 프레임워크 문서(이 문서, 기술 스펙)에 넣을 내용이면 프레임워크에 요청 |

## 11. 프레임워크 쪽에서 아직 실제 서버로 확인하지 못한 항목

프레임워크는 로컬 SQL Server 컨테이너에서 DB 통합 테스트까지 마쳤지만(`fw-v1.16.0`: 727 통과, PDF 2건 건너뜀), 아래는 **실제 Windows Server·IIS·Edge·사내망**에서만 확인할 수 있어 첫 업무 시스템의 개발 서버 테스트에서 함께 봅니다. 결과는 프레임워크 저장소에 알려 주세요.

| 항목 | 확인 내용 | 8장 |
| --- | --- | --- |
| PDF 변환 | IIS 앱 풀 계정(프로필 없음, 세션 0)에서 Edge 헤드리스 실행, `%TEMP%\portal-pdf` 쓰기, 백신 차단 여부 | 8-5 |
| 로그 파티션 작업 | `EXECUTE AS OWNER`로 앱 계정이 경계 추가·비우기 가능한지, 배포가 경계 차이를 무시하는지 | 8-5 |
| 날짜 기준 | 협력사 만료·팝업·API 기한이 DB 서버 현지 날짜/UTC 기준. DB 서버 시간대가 한국이 아니면 하루 어긋남 | 8-5 |
| 프록시·L4 | `X-Forwarded-For`/`X-Forwarded-Proto`, https 리디렉트 반복 없음 | 8-1 |
| 웹 보안 설정 | `web.config` 헤더·메서드·경로 차단, HSTS, 413 | 8-1 |
| 점검 스크립트 | Windows PowerShell 5.1에서 `Test-WebSecurity.ps1`·`Invoke-SourceScan.ps1` 실행 | 8-1 |
| LDAP·AD | 실제 AD(LDAPS) 조회·로그인, `LDAP.BIND_PASSWORD` 저장 후 조회 | 8-2 |
| 메일 | SMTP 계정 인증 발송, Outlook에서 인증번호 메일 모양 | 8-5 |
| 레포트 대량 | 운영 데이터량에서 월별 접속기록 집계가 SP 제한 시간(30초) 안인지 | 8-5 |
