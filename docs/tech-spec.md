# 기술 스펙 (버전 표기)

기준 시점: 2027-01-01, 프레임워크 **`fw-v1.23.0`** (상단 표시 글자 설정, 메뉴 탭 줄의 세로 스크롤바 제거; `fw-v1.10.0`~`fw-v1.22.2`는 1장 표; `fw-v1.9.0`은 .NET 10으로 되돌림; 직전 `fw-v1.8.0`은 .NET 11 전환(철회); 직전 `fw-v1.7.0`은 샘플 디자인 프로필 3종과 Noto Sans KR 웹 글꼴 추가; 직전 `fw-v1.6.0`은 설치 시 고르는 디자인 프로필; 직전 `fw-v1.5.0`은 메일 보내는 사람 지정; 직전 `fw-v1.4.0`은 AD 로그인 확장 지점; 직전 `fw-v1.3.0`은 표준 화면 6종 추가; 직전 `fw-v1.2.1`은 PR #66 보안 패치, PR #67 문서·도구, PR #68 통합 테스트 정리). 이 문서는 프레임워크가 쓰는 플랫폼·도구·패키지의 **실제 버전**을 한곳에 적은 것입니다. 업무 저장소(프레임워크에서 시작한 저장소)는 프레임워크를 병합할 때 이 문서를 보고 개발 PC·빌드 서버·운영 서버의 버전을 맞춥니다.

설계 배경과 선택 이유는 [설계서](framework-design.md) 1·2장에 있습니다. 설계서와 이 문서의 버전이 다르면 **이 문서가 현재 상태**입니다.

## 1. 프레임워크 버전

| 항목 | 값 |
| --- | --- |
| 현재 버전 | `fw-v1.23.0` (태그는 사용자가 붙임) |
| 어셈블리 버전 | `Directory.Build.props`의 `<Version>` = `1.23.0`. 서버 자신(localhost)에서 `/health`를 부르면 이 값이 보입니다 |
| 버전 규칙 | `fw-v주.부.수`. 버그·보안 수정과 문서는 `수`, 기능 추가(업무 코드 수정 불필요)는 `부`, 깨지는 변경(SP 파라미터·결과, 공통 JS API, 설정 키 이름)은 `주` ([04-new-business-repo.md](handover/04-new-business-repo.md) 2장) |
| 변경 기록 | [README 작업 기록](../README.md#작업-기록) |

| 태그 | 커밋 | 날짜 | 내용 |
| --- | --- | --- | --- |
| `fw-v1.0.0` | `2d5af00` | 2026-10-23 | 1단계(프레임워크) 완료 |
| `fw-v1.1.0` | `cd5a01d` | 2026-10-30 | 화면 디자인 개편, 게시판 서식 편집기·본문 사진, 차트 위젯 |
| `fw-v1.2.0` | `491a95f` | 2026-10-31 | 보안 점검과 취약점 패치, .NET 10.0.14 (PR #66), 반영 안내·점검 skill·기술 스펙 (PR #67) |
| `fw-v1.2.1` | `5248831` | 2026-10-31 | 쪽 나눔 없는 목록 조회, 레포트 요청 삭제 시각, 경로 시드 누락, 통합 테스트 정리 (PR #68). 태그가 가리키는 커밋의 어셈블리 버전은 아직 1.2.0이고, 1.2.1은 이 표기 정리 PR부터 |
| `fw-v1.23.0` | (병합 후 태그) | 2027-01-01 | 상단 표시 글자 설정 `SITE.MARK_TEXT`·`UI.AVATAR_TEXT`, 윈도우에서 메뉴 탭 줄에 생기던 세로 스크롤바 제거. DB 재배포(시드 05) |
| `fw-v1.22.2` | `7816991` | 2027-01-01 | 엑셀 올리기 한도(200열, 압축 푼 크기 20MB, 태그 100만 개), 쪽 번호 한도 100,000, 업무 설정 키 접두어 `BIZ.` 허용 등 시험 정리, 보안 점검표 보강. DB 변경 없음 |
| `fw-v1.22.1` | `89ca21a` | 2026-12-28 | 설정 관리 화면의 설명 줄바꿈(그리드 컬럼 옵션 `wrap`), `AUTH.SSO_MFA`·`AUTH.AD_MFA` 설명 문구 정리. DB 재배포(시드 05의 설명만) |
| `fw-v1.22.0` | `140a3f2` | 2026-12-28 | 화면 새 탭 열기: 탭 안 `a[data-tab="Y"]`, `openUrl`의 `reload` 옵션, 대시보드·내 정보 링크. DB 변경 없음 |
| `fw-v1.21.0` | `a40693d` | 2026-12-28 | SSO(Entra ID 등) 연동 확장 지점: `IExternalSignIn`, 로그인 방식 `SSO`·`SSO_MFA`, 설정 `AUTH.SSO_MFA`, 2단계 인증 대기표 쿠키 `SameSite=Lax`, OIDC 패키지 허용, 로그인 화면 SSO 버튼(`ILoginMethodProvider`), 설정 `AUTH.FORM_LOGIN`·`AUTH.PARTNER_LOGIN`·`PARTNER.JOIN_ENABLED`. DB 재배포(SP 3개, 시드 04·05·08) |
| `fw-v1.20.1` | `bdc2af1` | 2026-12-23 | 보안 점검 skill `web-security-audit` 보강: 업무 저장소 점검 순서, 권한·세션 전수 점검표, 회고 기록, 대상 목록 스크립트 `Get-SecurityInventory.ps1`. 실행 코드와 DB는 `fw-v1.20.0`과 같음 |
| `fw-v1.20.0` | `3b10538` | 2026-12-23 | SP 보안 규칙 테스트(`SpSecurityRuleTests`, 규칙 8개)와 역할 부여 표 테스트. 실행 코드와 DB는 `fw-v1.19.0`과 같음 |
| `fw-v1.19.0` | `6e6dff0` | 2026-12-23 | 권한·세션 종합 점검 2차 조치: 위임·부서·회사 데이터 범위, 2단계 인증 대기표 묶기와 첫 등록 이메일 확인(`AUTH.MFA_ENROLL_EMAIL`), 외부 API 토큰의 비밀값 버전(`sv`), 첨부 `EDIT_YN`과 임시 첨부 한도(`FILE.TEMP_MAX_COUNT`·`FILE.TEMP_MAX_MB`), 보안 설정은 시스템 관리자 전용. DB 재배포(색인 1개, 함수 2개, SP 13개, 시드 05·08) |
| `fw-v1.18.0` | `80fe6eb` | 2026-12-23 | 권한·세션 종합 점검 1차 조치: 권한 주기 공통 검사(함수 3개), 설정 `SESSION.MAX_HOURS`(기본 12), 옛 세션 토큰 재사용 감지(표 `TB_USER_SESSION_OLD`), 서버 주소 변경 시 비밀값 재입력. DB 재배포(표 1개, 함수 3개, SP 12개, 시드 05·08) |
| `fw-v1.17.0` | (병합 후 태그) | 2026-12-23 | 업무 기록 첨부의 기록 단위 권한: 확장 지점 `IFileGroupAccessPolicy`·`AddFileGroupAccessSp`, 설정 `FILE.RECORD_VIEW_STRICT`(기본 N), `USP_FILE_GROUP_ACCESS_GET` 결과에 `PROGRAM_ID`·`RULE_CD`. DB 재배포(SP 1개, 시드 05) |
| `fw-v1.16.0` | (병합 후 태그) | 2026-12-20 | 첨부 확장자 변조 방지: 내용 기반 형식 판정 `FileTypeDetector`(ZIP 계열은 `[Content_Types].xml`·`mimetype`, OLE 계열은 스트림 이름), `USP_FILE_SAVE @P_DETECTED_TYPE_CD`(공통코드 `FILE_EXT.ATTR1` 허용 형식과 비교, 깨지는 변경), `TB_FILE.DETECTED_TYPE_CD`·표 제약 `CK_TB_FILE_EXT_MATCH`, ZIP 한도·내부 검사(`FILE.ZIP_*`), 내려줄 때마다 SHA-256 확인(`FILE.VERIFY_HASH` Y, `MSG.FILE_INTEGRITY`), `FileService.OpenInlineAsync`. DB 재배포(표 1개, SP 1개, 시드 04·05·08), 배포 전 `db/ops/precheck-fw-v1.16.0.sql` |
| `fw-v1.15.0` | (병합 후 태그) | 2026-12-20 | 세션 바꿔치기 대응: 세션을 로그인한 브라우저·IP에 묶음(`SESSION.BIND_UA`·`SESSION.BIND_IP` 기본 Y, 다르면 `HIJACK`으로 종료·로그인 로그), 토큰 주기 교체(`SESSION.ROTATE_MINUTES` 15, 이전 토큰 60초), 화면 사용자 확인 헤더 `X-Portal-User`(다르면 409 `MSG.USER_CHANGED`), 로그아웃 `Clear-Site-Data`, 본문 사진 `no-cache`+ETag. DB 재배포(표 1개 열 3개, SP 4개, 시드 04·05·08) |
| `fw-v1.14.0` | (병합 후 태그) | 2026-12-19 | 2026-12 보안 점검 조치 5(마지막): 게시판 주소가 다른 글 조회 시 조회 수 기록 전 NOT_FOUND(`USP_POST_GET @P_BOARD_CD`, `IBoardService.GetPostAsync` 인자 추가), 댓글 0행이면 알림 없음, 즐겨찾기는 보이는 메뉴만, 회사별 가입 신청 대기 상한 `PARTNER.JOIN_MAX_PENDING`, 개인정보 파기 기준 `PII.RETENTION_DAYS`·`FW.UFN_PII_PURGE_BEFORE`, #34 위험 수용 기록, 업무 저장소 안내 7장. DB 재배포(SP 3개·함수 1개·설정·다국어 문구) |
| `fw-v1.13.0` | (병합 후 태그) | 2026-12-19 | 2026-12 보안 점검 조치 4: 송신 API `OutboundRequest.Idempotent`를 `bool?`로(false면 GET도 1번만), 앞단 프록시 설정 `Portal:ForwardedHeaders`(선택, 믿는 프록시의 `X-Forwarded-For`만 사용), 엑셀 업로드 DOCTYPE 거절. DB 변경 없음 |
| `fw-v1.12.0` | (병합 후 태그) | 2026-12-19 | 2026-12 보안 점검 조치 3: 비밀번호 변경 시 다른 세션 종료, 점검 모드(`SYS.MAINTENANCE_MODE`) 적용, SYSTEM 계정 로그인 허용 목록(`AUTH.SYSTEM_LOGIN_IDS`), MFA 정책을 켜면 MFA 없이 만든 세션 재로그인, AD 로그인 응답 시간 보정. DB 재배포(SP 2개·코드·설정·다국어 문구) |
| `fw-v1.11.0` | (병합 후 태그) | 2026-12-19 | 2026-12 보안 점검 조치 2: 설정 비밀값 API `IPortalConfig.GetProtected`(SMTP·LDAP 비밀번호를 읽지 못하던 장애), 메일 본문 화이트리스트 필터 `HtmlSanitizer.SanitizeMail`(메시지 템플릿 저장·인증번호 메일), 인증번호 메일 제목 제어 문자 제거. DB 변경 없음 |
| `fw-v1.10.0` | (병합 후 태그) | 2026-12-19 | 2026-12 보안 점검 조치 1: API Action 입력 검증을 요청 헤더와 무관하게 적용, JSON 본문 요청은 JSON 요청으로 판단, HTML 필터 닫는 태그 처리 선형 시간·중첩 한도 100, 게시판 쪽 번호 1000·공개 대상 1000개 상한. DB 변경 없음. [조치 계획](security/SECURITY-REMEDIATION.md) |
| `fw-v1.9.0` | (병합 후 태그) | 2026-12-19 | .NET 11 → .NET 10 되돌림 (SDK 10.0.405, `net10.0`, Microsoft 패키지 10.0.16, SqlPackage 170.6.60, `DOTNET_ROLL_FORWARD` 삭제). CA2026 수정은 유지. 기능·DB 변경 없음. [.NET 10 되돌림 안내](upgrade/rollback-net10.md) |
| `fw-v1.8.0` | (태그 붙이지 않음, 철회) | 2026-11-25 | .NET 10 → .NET 11 (SDK 11.0.100, `net11.0`, Microsoft 패키지 11.0.0). `fw-v1.9.0`에서 되돌림. [.NET 11 이관 안내](upgrade/dotnet-11.md) |
| `fw-v1.7.0` | (병합 후 태그) | 2026-11-09 | 샘플 프로필 `sample-dense`(Carbon 원칙), `sample-office`(Fluent 2 원칙), `sample-krds`(KRDS·KWCAG 원칙), Noto Sans KR 웹 글꼴(`wwwroot/fonts/noto-sans-kr`, OFL 1.1)을 `sample-hig`·`sample-krds`에 적용 |
| `fw-v1.6.0` | (병합 후 태그) | 2026-11-09 | 디자인 프로필(`Portal:Ui:Profile`, `Profiles/<이름>/`): 색·글꼴 변수, 로고, 파비콘, 로그인 배치, 레포트·메일 서식. 샘플 `sample-hig` |
| `fw-v1.5.0` | (병합 후 태그) | 2026-11-05 | 메일 보내는 사람 지정(`@P_FROM_USER_ID`, `MAIL.FROM_NAME`, `MAIL.ALLOW_USER_FROM`, 템플릿 표시 이름) |
| `fw-v1.4.0` | (병합 후 태그) | 2026-11-05 | AD 로그인 확장 지점(`IExternalCredentialValidator`, `AUTH.AD_MFA`), 로그인 입력 브라우저 암호화 |
| `fw-v1.3.0` | (병합 후 태그) | 2026-11-03 | 404이던 표준 화면 6종 구현: 내 정보, 메뉴 관리, 다국어 관리, 메시지 템플릿, 레포트 관리, 운영 모니터링 |

## 2. 운영 환경 (서버)

| 구분 | 제품 | 버전 | 비고 |
| --- | --- | --- | --- |
| OS | Windows Server | 2022 | 최신 누적 업데이트 |
| 웹 서버 | IIS + ASP.NET Core Module V2 | IIS 10, In-Process 호스팅 | `src/Portal.Web/web.config` |
| 런타임 | **ASP.NET Core Hosting Bundle** | **10.0.16 이상** (패치가 나오면 최신) | .NET 10 LTS (지원 종료 2028-11-14). 10.0.16은 2026-12-08 보안 패치. .NET 11 번들을 설치했다면 지우지 않아도 됨([되돌림 안내](upgrade/rollback-net10.md) 3장) |
| 배치 서비스 | Portal.Worker (Windows 서비스) | 같은 런타임 | `Microsoft.Extensions.Hosting.WindowsServices` |
| DB | SQL Server | 2022 (호환성 수준 160) | Standard 이상 권장. 데이터 정렬 `Korean_Wansung_CI_AS`, `READ_COMMITTED_SNAPSHOT ON` |
| PDF 변환 | Microsoft Edge | 서버 설치본 최신 | 헤드리스로 HTML→PDF. 경로 기본값 `C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe` |
| 구성 | 운영계·개발계 각 웹 1대 + DB 1대 | | |

확인 명령 (서버에서):

```powershell
dotnet --list-runtimes          # Microsoft.AspNetCore.App 10.0.16 이상
Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Microsoft SQL Server\MSSQL16.*\Setup' | Select-Object PatchLevel
```

## 3. 개발·빌드 환경

| 구분 | 제품 | 버전 | 어디에 고정 |
| --- | --- | --- | --- |
| SDK | .NET SDK | **10.0.405 이상** (10.0.4xx 대역, 상위 기능 밴드 허용) | `global.json` (`rollForward: latestFeature`) |
| 대상 프레임워크 | `net10.0` | | `Directory.Build.props` |
| 언어 | C# | `latest` (.NET 10 기준 C# 14) | `Directory.Build.props` |
| 코드 규칙 | Nullable, 경고 = 오류, 분석기 `Recommended`, 코드 스타일 빌드 검사 | | `Directory.Build.props`, `.editorconfig` |
| DB 프로젝트 | Microsoft.Build.Sql SDK | 2.3.0 | `db/Portal.Database/Portal.Database.sqlproj` |
| DB 배포 | SqlPackage (dotnet tool) | 170.6.60 | `dotnet-tools.json` (`dotnet tool restore`). .NET 10 런타임에서 그대로 실행 |
| 운영 스크립트 | PowerShell | 5.1 이상 (7 권장) | `db/ops/*.ps1` |
| IDE | Visual Studio 2026 (SDK 10.0.4xx는 18.0 이상, 최신 10.0.405는 18.11에 포함) 또는 VS Code + C# 확장 | | Visual Studio 2022는 SDK 10.0.1xx만 쓸 수 있어 이 `global.json`과 맞지 않음 |
| CI (현재) | GitHub Actions | `ubuntu-latest`, `actions/setup-dotnet@v4` (global.json 따름) | `.github/workflows/ci.yml` |
| CI (운영 이전용) | GitLab CI | Windows Runner (PowerShell shell executor) | `.gitlab-ci.yml` |
| 개발 DB | SQL Server 2022 Developer | | `db/ops/local-setup.ps1` |
| 브라우저 (사용자) | Microsoft Edge, Chrome | 최신 2개 버전 | 해상도 1366px 이상 |

## 4. NuGet 패키지

모든 버전은 `Directory.Packages.props`에서 중앙 관리하고(전이 의존성도 고정), 허용 목록 `eng/allowed-packages.txt` 밖의 패키지는 아키텍처 테스트가 막습니다.

| 패키지 | 버전 | 라이선스 | 용도 | 배포물 포함 |
| --- | --- | --- | --- | --- |
| Microsoft.Data.SqlClient | 7.1.1 | MIT | DB 접근 (SP 실행기) | 예 |
| DocumentFormat.OpenXml | 3.5.1 | MIT | 엑셀 올리기·내려받기 | 예 |
| Microsoft.Extensions.Hosting.WindowsServices | 10.0.16 | MIT | Portal.Worker Windows 서비스 | 예 |
| System.DirectoryServices.Protocols | 10.0.16 | MIT | LDAP 조회 모듈(선택 사용) | 예 |
| Microsoft.AspNetCore.Authentication.OpenIdConnect | 10.0.16 | MIT | 업무 저장소의 SSO(Entra ID, OIDC) 연동. 프레임워크 프로젝트는 참조하지 않음 | 아니요(업무 저장소가 참조하면 예) |
| Microsoft.Bcl.Cryptography | 10.0.16 | MIT | 위 패키지의 전이 의존성 보안 패치 고정(GHSA-jhxf-6qff-p2jg) | 아니요(업무 저장소가 참조하면 예) |
| System.Security.Cryptography.Pkcs | 10.0.16 | MIT | SqlClient 전이 의존성 보안 패치 고정 | 예 |
| QRCoder | 1.6.0 | MIT | 2단계 인증 QR (의존성 없는 마지막 판) | 예 |
| Microsoft.AspNetCore.Mvc.Testing | 10.0.16 | MIT | 웹 통합 테스트 | 아니요 |
| Microsoft.NET.Test.Sdk | 18.11.0 | MIT | 테스트 | 아니요 |
| xunit.v3 | 3.2.2 | Apache 2.0 | 테스트 | 아니요 |
| xunit.runner.visualstudio | 3.1.5 | Apache 2.0 | 테스트 | 아니요 |
| Microsoft.SqlServer.Dacpacs.Master | 160.2.2 | MIT | DB 프로젝트 master 참조 | 아니요 |

ASP.NET Core MVC, Data Protection, 메모리 캐시, 로깅, 암호화(`System.Security.Cryptography`)는 런타임(공유 프레임워크)에 들어 있어 따로 패키지가 없습니다. 허용 목록의 PDFsharp·MigraDoc은 아직 쓰지 않습니다(필요할 때 추가).

## 5. 화면(프런트엔드)

| 구분 | 내용 |
| --- | --- |
| 렌더링 | 서버 렌더링(Razor) + `fetch` 부분 갱신. SPA 프레임워크 없음 |
| 공통 스크립트 | 자체 Vanilla JS: `fw.js`(호출·메시지), `fw-grid.js`(그리드), `fw-tree.js`(트리), `fw-shell.js`(셸·탭), `fw-file.js`(첨부), `fw-editor.js`(서식 편집기) |
| 스타일 | 자체 CSS: `portal.css`, `report.css`. 색·글꼴·모서리는 `--fw-*` 변수 |
| 디자인 프로필 | `src/Portal.Web/Profiles/<이름>/`(`profile.json` 형식 1, `tokens.css`, 로고, 파비콘, `report.css`, `mail-layout.html`)를 `appsettings.json`의 `Portal:Ui:Profile`로 하나 고릅니다(기본 `default`, 샘플 `sample-hig`·`sample-dense`·`sample-office`·`sample-krds`). 만드는 법과 변수 목록은 [개발 표준 가이드](dev-guide.md) 12장 |
| 웹 글꼴 | Noto Sans KR 가변 굵기(Google, SIL Open Font License 1.1). Fontsource 5.3.1 분할본 124개 woff2(합계 약 3.7MB, 화면에 나온 글자의 파일만 받음)를 `wwwroot/fonts/noto-sans-kr/`에 포함. 프로필이 `@import`로 고를 때만 씀(`default`는 쓰지 않음) |
| 차트 | 대시보드 차트 위젯은 자체 구현(`js/dash/home.js`) |
| 외부 라이브러리·CDN | **없음**. CSP `script-src 'self'`로 외부 스크립트를 막습니다. 설계서 2장의 Bootstrap·Chart.js는 쓰지 않고 자체 구현으로 대신했습니다 |
| 다국어 | ko / en / zh (간체), `/i18n/{언어}.json` |

## 6. DB 구성

| 구분 | 내용 |
| --- | --- |
| 스키마 | `FW`(프레임워크 표·SP), `LOG`(접속·감사·작업 로그, 월 단위 분할), 업무 저장소는 업무 스키마를 더함(예: `GAT`) |
| 접근 방식 | SP 전용, 앱 계정은 `portal_app` 역할(EXECUTE만) |
| 분할 | `PF_LOG_MONTH` / `PS_LOG_MONTH` (로그 월 분할, 10년 보관) |
| 형상 관리 | SQL 프로젝트 → DACPAC → SqlPackage 배포, 초기 데이터 `db/seed/FW` (`MERGE`, 반복 실행 가능) |

## 7. 보안 기준

- 점검 결과: [2026-10 보안 점검 보고서](security/2026-10-security-audit.md) (KISA 49개 항목, 주통기반 웹 21개 항목, OWASP Top 10)
- 업무 저장소 반영: [보안 점검 반영 방법](security/apply-to-business-repos.md)
- 점검 도구: Claude Code skill [`web-security-audit`](../.claude/skills/web-security-audit/README.md)
- .NET 보안 업데이트는 매월 둘째 화요일(미국 시간, 한국 시간 수요일)에 나옵니다. 보안 릴리스가 나오면 `Directory.Packages.props`의 Microsoft 패키지, `global.json` SDK, 서버 Hosting Bundle을 함께 올리고 이 문서를 고칩니다.

## 8. 이 문서 고치는 방법

1. 버전을 바꾸는 PR(패키지, SDK, 런타임, 서버 요구 사항, 프레임워크 태그)은 **같은 PR에서 이 문서와 [README 작업 기록](../README.md#작업-기록)을 고칩니다**.
2. 프레임워크 태그를 붙이기 전에 `Directory.Build.props`의 `<Version>`을 태그와 같게 맞춥니다(`fw-v1.5.0` → `1.5.0`).
3. 맨 위 "기준 시점"과 1장 태그 표를 고칩니다.
