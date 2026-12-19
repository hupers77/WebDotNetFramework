# WebDotNetFramework

.NET 10 / Windows Server 2022 / MSSQL 2022 기반 엔터프라이즈 웹 포털 프레임워크입니다. 현재 버전 **`fw-v1.9.0`** ([기술 스펙](docs/tech-spec.md)).

## 문서

| 문서 | 내용 |
|---|---|
| [설계서](docs/framework-design.md) | 아키텍처, 보안·인증, 권한, DB 표준, 로그 보관, 백업·복구, 배포, 테스트 전략 |
| [개발 표준 가이드](docs/dev-guide.md) | 유지보수 개발자를 위한 코딩·화면·SP 작성 규칙과 절차 |
| [초기 데이터 정의서](docs/initial-data.md) | 초기 역할, 메뉴, 공통코드, 설정 키, 배치 작업 |
| [업무 개발 이관 문서](docs/handover/README.md) | 별도 업무 저장소에서 개발할 때 읽을 요약: 프레임워크 사용법·구현 현황, 업무(경비대 반출입) 분석 내용, 새 업무 저장소 시작·업데이트 방식, CLAUDE.md 초안 |
| [기술 스펙 (버전 표기)](docs/tech-spec.md) | 현재 프레임워크 버전, 서버·개발 환경·패키지·화면 라이브러리의 실제 버전 |
| [.NET 10 되돌림 안내](docs/upgrade/rollback-net10.md) | `fw-v1.8.0`(.NET 11)을 `fw-v1.9.0`(.NET 10)으로 되돌린 이유, 개발 PC·업무 저장소·서버 적용 순서 |
| [.NET 11 이관 안내 (철회)](docs/upgrade/dotnet-11.md) | `fw-v1.8.0` 당시 기록. 나중에 .NET 12 등으로 올릴 때 참고 |
| [보안 점검 보고서 (2026-10)](docs/security/2026-10-security-audit.md) | KISA 보안약점 49개·주통기반 웹 21개 항목·OWASP Top 10 자가진단, 발견 취약점과 조치, 운영 권고 |
| [보안 점검 반영 방법 (업무 저장소용)](docs/security/apply-to-business-repos.md) | 프레임워크에서 시작한 업무 저장소가 이번 보안 패치를 받는 순서와 직접 고칠 곳 |
| [보안 점검 skill `web-security-audit`](.claude/skills/web-security-audit/README.md) | 같은 점검을 다른 PC·다른 사내 시스템에서 Claude Code로 하는 방법, 점검 스크립트 |

## 빌드와 테스트

.NET 10 SDK 10.0.405 이상(Visual Studio 2026)만 있으면 됩니다(`global.json`으로 버전 고정). 버전 전체는 [기술 스펙](docs/tech-spec.md), `fw-v1.8.0`에서 옮겨 오는 방법은 [.NET 10 되돌림 안내](docs/upgrade/rollback-net10.md).

```powershell
dotnet build Portal.sln                                   # 분석기 경고도 오류로 처리
dotnet test Portal.sln --filter "Category!=Integration"   # 단위 + 아키텍처 테스트 (DB 불필요)
./db/ops/local-setup.ps1 -Server localhost -Database PORTAL_LOCAL   # 로컬 DB 생성·배포 (SQL Server 2022 Developer)
dotnet test tests/Portal.IntegrationTests                 # SP·데이터 범위·DB 권한 통합 테스트 (PORTAL_TEST_DB 또는 PORTAL_LOCAL)
dotnet run --project src/Portal.Web                       # https://localhost:5001/health
```

## 솔루션 구조

| 프로젝트 | 역할 |
|---|---|
| `src/Portal.Core` | 공통 계약: `ApiResult`, `PageResult`, `BizException`, 설정·메시지·기능 키, `ICurrentUser` |
| `src/Portal.Data` | `ISpExecutor`(SP 전용 실행기), TVP, 결과 매퍼, SP 오류 변환, 트랜잭션 범위 |
| `src/Portal.Security` | 로그인·세션·비밀번호·2단계 인증·권한 평가, LDAP 조회 모듈 |
| `src/Portal.Infrastructure` | 캐시, 설정, 다국어, 로그, 파일, 엑셀, HTML 필터, 메일 큐·발송, PDF, 스케줄러 |
| `src/Portal.Framework.Web` | 컨트롤러 기반, 권한 필터, 세션 인증, 보안 헤더, 접근 로그, 외부 API 관문, 셸 레이아웃 |
| `src/Portal.Web` | 웹 호스트와 공통 화면(시스템 관리, 협력사, 로그, 레포트, 게시판, 대시보드), `web.config` |
| `src/Portal.Worker` | 배치 Windows 서비스 (등록된 스케줄러 작업 실행) |
| `tests/Portal.Testing` | 테스트 공용 Fake (`FakeSpExecutor`, `FakeCurrentUser`, `FakeTimeProvider`) |
| `tests/Portal.UnitTests` | 단위 테스트 + 아키텍처 테스트(참조 방향, OSS 허용 목록, 금지 패턴) |
| `tests/Portal.IntegrationTests` | 웹 화면 테스트와 SQL Server 통합 테스트(`Category=Integration`, 테스트마다 롤백) |
| `db/Portal.Database` | SQL 프로젝트(DACPAC): FW·LOG 스키마 테이블, 함수, SP, 권한 역할 `portal_app` |
| `db/seed/FW` | 초기 데이터 `MERGE` 스크립트 (배포 후 자동 실행, 반복 실행 가능) |
| `db/ops` | DB 운영 스크립트 (로컬 DB 설치) |
| `.claude/skills/web-security-audit` | 보안 점검 skill과 점검 스크립트 |

## 규칙을 강제하는 장치

- `Directory.Build.props`: Nullable, 분석기(Recommended), 경고 = 오류
- `Directory.Packages.props` + `eng/allowed-packages.txt`: 중앙 버전 관리, 허용 목록 밖 패키지 금지
- `tests/Portal.UnitTests/Architecture`: 모듈 참조 방향, EF Core 금지, 인라인 SQL·`DateTime.Now`·`Html.Raw`·`innerHTML` 금지
- CI: `.github/workflows/ci.yml`(현재), `.gitlab-ci.yml`(운영 GitLab 이전용)

## 작업 기록

프레임워크에서 시작한 업무 저장소는 프레임워크를 병합할 때 이 기록과 해당 문서를 보고 할 일을 확인합니다(이관 문서 [04](docs/handover/04-new-business-repo.md) 7장). 버전을 바꾸는 PR은 같은 PR에서 이 표와 [기술 스펙](docs/tech-spec.md)을 고칩니다. 최신이 위입니다.

| 날짜 | 버전 | 내용 | 업무 저장소가 할 일 |
| --- | --- | --- | --- |
| 2026-12-19 | `fw-v1.13.0` | 2026-12 보안 점검 조치 4단계: ① 송신 API가 GET이면 `Idempotent: false`를 무시하고 재시도해 상대 쪽 기록(예: EAI 보고·취소)이 중복될 수 있던 문제(#20): `OutboundRequest.Idempotent`를 `bool?`로 바꿈. null(기본)은 예전처럼 메서드로 정하고, false면 메서드와 상관없이 1번만, true면 재시도. ② 앞단 프록시·부하 분산기 뒤에서 허용 IP가 프록시 주소로만 판단되던 문제(#18 API 클라이언트, #19 협력사 로그인): 새 설정 `Portal:ForwardedHeaders:KnownProxies`/`KnownNetworks`에 적은 주소에서 온 요청만 `X-Forwarded-For` 마지막 값으로 클라이언트 IP를 바꿈(로그인·토큰 횟수 제한, 접근 기록도 같이). 비우면(기본) 예전과 같음, 잘못된 주소면 기동 중지. ③ 엑셀 업로드 XXE(#22): OpenXml SDK 3.5.1은 관계 파트에 잘못된 주소가 있으면 DTD를 처리하며 먼저 읽는 경로가 있음을 확인(외부 개체는 불러오지 않았고 SDK도 결국 거절하지만 개체 확장 부하 가능). `ExcelReader`가 열기 전에 .xml·.rels·.vml 파트에 DOCTYPE이 있으면 거절. DB 변경 없음. 어셈블리 버전 1.13.0 | DB 재배포 없음. 업무 코드가 GET으로 상대 쪽에 기록을 남기는 호출을 하면 `Idempotent: false`를 명시(예전에 `Idempotent: false`를 적어 둔 GET 호출은 이제 재시도하지 않음). 서버가 프록시·부하 분산기 뒤에 있으면 `appsettings.json`에 그 장비 주소를 적고, 협력사·API 허용 IP 목록을 실제 클라이언트 주소로 정리(프록시 주소를 허용 목록에 넣어 두었다면 지움). 엑셀을 `ExcelReader` 말고 직접 여는 업무 코드가 있으면 같은 확인을 넣거나 `ExcelReader`로 바꿈 |
| 2026-12-19 | `fw-v1.12.0` | 2026-12 보안 점검 조치 3단계: ① 본인 비밀번호 변경 후에도 다른 PC·브라우저 세션이 살아 있던 문제(#8, #17): `USP_AUTH_PWD_CHANGE_EXEC`에 `@P_KEEP_SESSION_HASH`를 더해 지금 세션만 남기고 나머지를 `PWD_CHANGED`로 종료, `PasswordService.ChangeAsync`에 지금 세션 토큰을 받는 오버로드 추가. ② 점검 모드 `SYS.MAINTENANCE_MODE`가 저장만 되고 쓰이지 않던 문제(#12): Y이면 관리자(SYS_ADMIN, PORTAL_ADMIN, SECURITY_AUDITOR)가 아닌 사용자는 로그인이 막히고 기존 세션도 다음 요청에서 `MAINTENANCE`로 끝남. ③ 비밀번호가 있는 SYSTEM 계정이 화면 로그인을 할 수 있던 문제(#7): 새 설정 `AUTH.SYSTEM_LOGIN_IDS`(쉼표 목록, 기본 `sysadmin`, 비우면 모두 거절)에 있는 계정만 허용. ④ MFA 정책(`AUTH.ADMIN_MFA`, `AUTH.AD_MFA`, `AUTH.PARTNER_MFA`)을 켠 뒤에도 MFA 없이 만든 세션이 계속 쓰이던 문제: 세션 확인 SP가 `MFA_REQUIRED`로 끝내 다시 로그인하게 함. ⑤ AD 계정 로그인이 해시 계산을 건너뛰어 응답 시간으로 AD 계정인지 드러나던 문제(#33): 같은 계산을 한 번 더 함(외부 서버 응답 시간 차이는 남음). #23(잠금 갱신 알림)은 이번에 하지 않음(잠금 중에는 잠금 시간이 늘지 않는 기존 동작 확인). LOGIN_RESULT 코드 `PWD_CHANGED`·`MFA_REQUIRED`·`MAINTENANCE`와 다국어 문구 3개 추가. 어셈블리 버전 1.12.0 | DB 재배포 필요(`USP_AUTH_PWD_CHANGE_EXEC`, `USP_AUTH_SESSION_CHECK_EXEC`, 시드 04·05·08). `sysadmin` 말고 화면에서 로그인하는 SYSTEM 계정이 있으면 `AUTH.SYSTEM_LOGIN_IDS`에 추가. 업무 화면이 비밀번호를 바꾸면 `ChangeAsync(현재, 새, SessionCookie.Read(Request), ct)`를 써야 지금 세션이 남음(예전 오버로드는 모든 세션 종료). 점검 모드를 켜면 관리자 아닌 사용자는 즉시 로그아웃되므로 공지 후 사용. MFA 정책이 Y인 사이트는 배포 직후 MFA 없이 로그인한 사용자가 한 번 다시 로그인함 |
| 2026-12-19 | `fw-v1.11.0` | 2026-12 보안 점검 조치 2단계: ① 설정 비밀값(형식 SECRET, `MAIL.SMTP_PASSWORD`·`LDAP.BIND_PASSWORD`)을 읽을 API가 없어 `GetString`이 예외를 던졌고, 그래서 SMTP 계정을 쓰면 모든 메일과 이메일 인증번호가, LDAP 조회 계정을 쓰면 LDAP 조회가 실패하던 장애(#13). `IPortalConfig.GetProtected(키)` 추가(보호된 문자열을 돌려주고 `ISecretProtector.Unprotect`로 품), 메일 대기열은 설정 오류·비밀번호 복호화 실패를 원인 코드(`CONFIG_<키>`, `SMTP_PASSWORD_UNREADABLE`)로 기록. ② 메시지 템플릿 본문 금지어 검사가 HTML 엔티티·줄바꿈·탭으로 우회되던 문제(#4, #6): 저장 전 새 메일용 화이트리스트 필터 `HtmlSanitizer.SanitizeMail`(정해진 CSS 속성의 `style`, `href="{{LINK}}"` 치환 자리 허용)로 정제, 금지어가 보이는 입력은 예전처럼 거절. ③ 인증번호 메일 본문(다국어 문구 `MAIL.OTP_BODY`)을 그대로 HTML로 넣던 문제(#3): 같은 필터로 정제, 제목(`MAIL.OTP_SUBJECT`)은 제어 문자를 지워 한 줄로. DB·설정 키 변경 없음. 어셈블리 버전 1.11.0 | DB 재배포 없음. `IPortalConfig`를 직접 구현한 대역(테스트용 가짜 설정)이 있으면 `GetProtected`를 추가(프레임워크 `FakePortalConfig`는 `SetProtected`로 비밀값을 넣음). 업무 코드가 비밀값을 `GetString`으로 읽고 있었다면 `GetProtected`로 바꿈. 병합 후 메시지 템플릿 화면에서 메일 템플릿을 한 번씩 다시 저장해 기존 본문도 정제(이미 저장된 본문은 발송 때 다시 거르지 않음). 업무 템플릿이 `img`·허용 밖 `style`을 쓰고 있었다면 저장 시 지워지므로 확인 |
| 2026-12-19 | `fw-v1.10.0` | 2026-12 보안 점검(`docs/security/FINAL-REPORT.md`) 조치 1단계: ① 모델 검증 실패를 400으로 돌려주는 필터가 `Accept`·`X-Requested-With` 헤더가 JSON일 때만 동작해, 헤더를 빼면 `[StringLength]`·`[MaxLength]`·`[Range]` 상한을 건너뛸 수 있던 문제(#1, #16, #28, 업무 #14·#15·#27). 이제 `ApiResult`를 돌려주거나 `[FromBody]`를 받는 Action은 항상 검사하고, `Content-Type: application/json` 요청도 JSON 요청으로 봄. ② `HtmlSanitizer`가 닫는 태그마다 열린 태그 스택 전체를 훑어 중첩 태그 + 짝 없는 닫는 태그 입력에 제곱 시간이 걸리던 문제(#2): 이름별 개수로 바로 확인, 중첩 100단계를 넘는 여는 태그는 지우고 글자는 남김. ③ 게시판 목록 쪽 번호 상한 100000 → 1000(#26), 글 공개 대상 1000개 상한(#25). ④ 로그인 전 화면 폼의 CSRF 토큰 회귀 테스트(#5는 사실 아님: 폼 TagHelper가 토큰을 넣음). DB·설정 키 변경 없음. 어셈블리 버전 1.10.0 | DB 재배포 없음. 업무 저장소의 `ApiResult` Action에 붙인 검증 특성이 이제 항상 적용되므로, 화면에서 보내지 않는 값에 `[Required]`가 붙어 있지 않은지 확인(화면은 `fw.ajax`로 보내 예전에도 검사됨). 업무 일괄 처리(반입·반출 일괄 통과, 차량 숨김 등)는 서비스 안에서도 건수 상한 유지([개발 표준 가이드](docs/dev-guide.md) 7장). 업무 화면에서 `HtmlSanitizer`를 쓰면 100단계를 넘는 중첩이 잘리는지 확인 |
| 2026-12-19 | `fw-v1.9.0` | .NET 11 → .NET 10 LTS 되돌림: Visual Studio 2022·2026 18.11 이하가 .NET 11 SDK를 쓸 수 없고, SqlPackage(최신 170.6.60)도 .NET 8/10용만 있어 우회 설정이 필요했으며, .NET 11은 지원 종료일이 .NET 10과 같아(2028-11-14) 얻는 것이 적기 때문. `global.json` SDK 10.0.405(`latestFeature`), 대상 프레임워크 `net10.0`, Microsoft 패키지 4개 10.0.16(2026-12-08 보안 패치), SqlPackage 170.5.96 → 170.6.60, CI·`db/ops` 스크립트의 `DOTNET_ROLL_FORWARD=Major` 삭제. `fw-v1.8.0`의 CA2026 수정(`JsonElement.Parse`)은 .NET 10에서도 쓰는 API라 유지. 기능·DB·설정 키 변경 없음. `fw-v1.8.0` 태그는 붙이지 않음. 어셈블리 버전 1.9.0 | 개발 PC에 Visual Studio 2026(18.11 이상 권장)과 .NET SDK 10.0.405 이상, 웹 서버에 ASP.NET Core 10.0.16 Hosting Bundle. `fw-v1.8.0`을 이미 병합했다면 `fw-v1.9.0`을 병합하고 업무 스크립트에 붙인 `DOTNET_ROLL_FORWARD=Major`를 지움. 자세한 순서는 [.NET 10 되돌림 안내](docs/upgrade/rollback-net10.md) |
| 2026-11-25 | `fw-v1.8.0` (철회) | .NET 10 → .NET 11 전환: `global.json` SDK 11.0.100, 대상 프레임워크 `net11.0`, Microsoft 패키지 4개 11.0.0(`Hosting.WindowsServices`, `DirectoryServices.Protocols`, `Cryptography.Pkcs`, `Mvc.Testing`). 새 분석기 규칙 CA2026에 맞춰 테스트 11곳을 `JsonElement.Parse`로 수정. SqlPackage(net8/net10용)는 CI·`db/ops` 스크립트에서 `DOTNET_ROLL_FORWARD=Major`로 실행. 기능·DB·설정 키 변경 없음. .NET 11은 STS로 지원 종료가 .NET 10 LTS와 같은 2028-11-14. 변경점·영향·롤백은 [.NET 11 이관 안내](docs/upgrade/dotnet-11.md). 어셈블리 버전 1.8.0 | 개발 PC·러너에 .NET SDK 11.0.100 이상과 Visual Studio 2026 최신 업데이트, 웹 서버에 ASP.NET Core 11 Hosting Bundle 설치(10은 롤백용으로 남김). 병합 후 빌드 경고(CA2026, NU1510, `SYSLIB*`)를 고치고, 배포 스크립트의 SqlPackage 실행에 `DOTNET_ROLL_FORWARD=Major`. 금액 계산에 double→decimal 변환이 있으면 확인([이관 안내](docs/upgrade/dotnet-11.md) 3·4장) |
| 2026-11-09 | `fw-v1.7.0` | 샘플 디자인 프로필 3종 추가: `sample-dense`(IBM Carbon 원칙의 고밀도 업무형: 작은 모서리, 32px 버튼·입력, 본문 14px), `sample-office`(Microsoft Fluent 2 원칙의 오피스형: Segoe UI·맑은 고딕, 4px 모서리, 옅은 그림자), `sample-krds`(정부 디자인 시스템·웹 접근성 지침 원칙의 공공형: 본문 16px, 44px 클릭 영역). Noto Sans KR 웹 글꼴(OFL 1.1, 유니코드 범위별 woff2)을 `wwwroot/fonts/noto-sans-kr/`에 넣고 `sample-hig`와 `sample-krds`에 적용. 모든 샘플은 라이트·다크 명도 대비 4.5:1 단위 테스트 통과 대상. 어셈블리 버전 1.7.0 | 할 일 없음(기존 화면 그대로). 회사 프로필에서 Noto Sans KR을 쓰려면 `tokens.css` 맨 위에 `@import url("../fonts/noto-sans-kr/noto-sans-kr.css");`와 `--fw-font: "Noto Sans KR", ...`([개발 표준 가이드](docs/dev-guide.md) 12장 규칙 4) |
| 2026-11-09 | `fw-v1.6.0` | 설치 시 고르는 디자인 프로필: `appsettings.json`의 `Portal:Ui:Profile`(기본 `default`)이 `src/Portal.Web/Profiles/<이름>/` 폴더(`profile.json`, `tokens.css`, 로고, 파비콘, `report.css`, `mail-layout.html`)를 고르고, 화면은 `/profile/*`로 그 파일을 씁니다. 잘못된 프로필이면 기동이 멈춥니다. `portal.css`의 박힌 색·글꼴·크기를 `--fw-*` 변수로 정리(기본 화면은 그대로, 새 글 표시 N 배지만 명도 대비 때문에 조금 진한 빨강). 로고(밝은/다크/브랜드 배경), 파비콘(기본: 정보광장 아이콘), 로그인 배치(`split`/`center`), 레포트·PDF 머리말 로고와 추가 CSS, 메일 공통 머리말·꼬리말(대기열 메일·인증번호 메일). 샘플 `sample-hig`(Apple HIG 원칙: 시스템 글꼴, 큰 모서리, 반투명 상단 바, 가운데 로그인 카드). 설정 `SITE.THEME_COLOR`는 기본값을 비우고(프로필 색 사용), 값이 있으면 프로필 색보다 우선(예전 기본값 `#1F5FBF`는 시드가 비움). Portal.Worker는 `Portal:Ui`가 비어 있으면 메일 레이아웃 없이 보냄. 어셈블리 버전 1.6.0 | 병합 후 DB 재배포(시드). 회사 디자인이 필요하면 `Profiles/<시스템명>/`을 **새로 추가**하고(프레임워크 파일·`default`는 고치지 않음) 웹 `appsettings.Production.json`에 `Portal:Ui:Profile`을 지정. 메일 레이아웃을 쓰면 Portal.Worker에도 같은 `Profile`과 웹의 `Profiles` 폴더 경로(`ProfileRoot`)를 지정. `SITE.THEME_COLOR`를 사이트에서 바꿔 두었다면 프로필 색을 쓰려면 설정 관리에서 비움. 레이아웃 뷰를 복사해 쓰고 있었다면 프레임워크 것으로 교체([개발 표준 가이드](docs/dev-guide.md) 12장) |
| 2026-11-05 | `fw-v1.5.0` | 메일 보내는 사람 지정(업무 저장소 요청서 2): `FW.USP_MSG_QUEUE_SAVE`에 선택 파라미터 `@P_FROM_USER_ID`(발송 때 그 사용자의 업무 이메일 사용; `TB_MSG_QUEUE.FROM_USER_ID` 추가). 새 설정 `MAIL.FROM_NAME`(보내는 사람 표시 이름)과 `MAIL.ALLOW_USER_FROM`(기본 N: 보내는 주소는 `MAIL.FROM` 그대로, 그 사용자 주소는 Reply-To; Y: 그 사용자 주소를 보내는 주소로 사용하려면 메일 서버가 허용해야 함). 템플릿별 표시 이름 `TB_MSG_TEMPLATE.FROM_NAME`(메시지 템플릿 화면 입력, `USP_MSG_TEMPLATE_SAVE`에 선택 파라미터 `@P_FROM_NAME`). `MailMessageData`에 `FromAddress`/`FromName`/`ReplyTo`(선택). 파라미터를 안 주는 기존 호출은 그대로. 어셈블리 버전 1.5.0 | 병합 후 DB 재배포. 반출불가 처리 등에서 `FW.USP_MSG_QUEUE_SAVE`를 `@P_FROM_USER_ID = 처리한 경비원 ID`로 부름. 사이트에서 `MAIL.FROM_NAME`(예: 통합반출시스템)을 입력하고, 메일 서버가 사용자 주소로 보내기를 허용하는지 확인한 뒤에만 `MAIL.ALLOW_USER_FROM = Y` (허용 안 하면 N으로 두면 됨) |
| 2026-11-05 | `fw-v1.4.0` | AD 로그인 확장 지점(업무 저장소 요청서 1): `IExternalCredentialValidator`(`Portal.Security.Authentication`)를 DI에 등록하면 그 검증기가 맡는 사용자(`CanHandleAsync`)는 포털 비밀번호 해시 대신 검증기로 비밀번호를 확인(`PWD_HASH` NULL 허용). 검증기 서버 장애(`ExternalCredentialResult.Unavailable` 또는 예외)는 실패 횟수에 넣지 않고 `AUTH.EXTERNAL_UNAVAILABLE` 안내. AD 로그인 세션은 `AUTH_METHOD_CD` = `AD`/`AD_MFA`로 남고 비밀번호 변경을 강제하지 않음. 새 설정 `AUTH.AD_MFA`(기본 Y): AD 로그인 사용자의 2단계 인증(협력사 설정 `AUTH.PARTNER_MFA`는 AD 로그인에 적용 안 함, 관리자 역할 `AUTH.ADMIN_MFA`는 따로 유지). `AUTH.MODE = FORM`이면 검증기를 쓰지 않음. `USP_AUTH_SESSION_CHECK_EXEC`가 `AUTH_METHOD_CD`를 추가로 돌려줌. 로그인 화면이 ID·비밀번호를 브라우저에서 RSA-OAEP로 암호화해 보냄(`Enc`, 개발자도구에 평문 안 보임; WebCrypto가 없는 환경(HTTP)은 기존 방식). 어셈블리 버전 1.4.0 | 병합 후 DB 재배포(시드: `AUTH.AD_MFA`, 문구 `AUTH.EXTERNAL_UNAVAILABLE`). 업무 저장소에서 `IExternalCredentialValidator` 구현(LDAP bind, `TB_USER_LOGIN_MAP`의 `PROVIDER_CD='AD'`로 대상 판단)을 `IServiceCollection`에 등록하고 `AUTH.AD_MFA`를 사이트 정책에 맞게 설정. 로그인 화면에 `Enc` 필드가 추가됐으므로 업무 저장소가 로그인 뷰를 복사해 쓰고 있었다면 프레임워크 것으로 교체 |
| 2026-11-03 | `fw-v1.3.0` | 메뉴에 있었지만 주소가 404이던 표준 화면 6종 구현: 내 정보(`/My/Profile`, 화면 언어 변경), 메뉴 관리(`/Sys/Menu`, 트리·언어별 메뉴명), 다국어 문구 관리(`/Sys/Lang`, 키 단위 편집·엑셀 내보내기/업로드), 메시지 템플릿(`/Sys/MsgTemplate`), 레포트 관리(`/Rpt/Report`), 운영 모니터링(`/Sys/Monitor`). 새 SP 10개(`USP_MY_PROFILE_GET`, `USP_MENU_ADMIN_GET_LIST`·`USP_MENU_SAVE`, `USP_LANG_RESOURCE_ADMIN_GET_LIST`·`USP_LANG_RESOURCE_SAVE`, `USP_MSG_TEMPLATE_ADMIN_GET_LIST`·`USP_MSG_TEMPLATE_SAVE`, `USP_REPORT_ADMIN_GET_LIST`·`USP_REPORT_SAVE`, `USP_MONITOR_GET`), `TB_PROGRAM_API` 18행, 다국어 문구 약 120키(ko/en/zh-CN). 그리드 입력 칸에 `list`(입력 후보) 옵션 추가. 어셈블리 버전 1.3.0 | 병합 후 DB를 다시 배포(시드가 경로·문구를 채움)하고 `PORTAL_ADMIN`으로 6개 화면을 열어 확인. 업무 저장소가 같은 이름의 컨트롤러/뷰를 이미 만들었다면 프레임워크 것으로 교체. 메뉴·다국어 문구를 업무 저장소 시드에서 더하던 곳은 이제 화면으로도 관리 가능 |
| 2026-10-31 | `fw-v1.2.1` | 업무 저장소 DB 통합 테스트에서 드러난 수정(PR #68): 쪽 나눔 없는 목록 SP를 `QueryPageAsync`로 부르면 `P_PAGE_NO`·`P_PAGE_SIZE`가 없어 오류가 나던 문제(휴일·게시판 관리·위젯 관리·API 클라이언트·송신 대상 관리 화면 목록), 레포트 요청 삭제 직후 최대 1초 다시 보이던 문제, `TB_PROGRAM_API` 시드의 화면 경로 24행 누락, 업무 저장소가 역할·프로그램·메뉴를 더해도 깨지지 않도록 통합 테스트 정리. 어셈블리 버전 1.2.1 | 병합 후 `db/ops/local-setup.ps1`로 새 DB를 만들어 통합 테스트 확인. 쪽 나눔 없는 목록 SP를 부르는 서비스가 있으면 `P_PAGE_NO`·`P_PAGE_SIZE` 없이 불러도 됨(둘 다 주는 기존 호출은 그대로). 기존 테스트 DB에 이전 실행이 남긴 테스트 데이터(`t-new`, `T_ERP`)가 있으면 지움 |
| 2026-10-31 | `fw-v1.2.0` | 보안 점검(KISA·주통기반·OWASP)과 패치(PR #66): 게시판 댓글·첨부의 기록 단위 권한, 첨부 묶음 가로채기 차단, HTML 필터 서비스 거부 수정, .NET 10.0.14 보안 업데이트, IIS `web.config`, 오류·버전 노출 정리. 업무 저장소 반영 안내, 기술 스펙 문서, 보안 점검 skill 추가, 어셈블리 버전을 태그와 맞춤(1.2.0)(PR #67) | [보안 점검 반영 방법](docs/security/apply-to-business-repos.md) 1~5장. 댓글 SP·`IBoardService` 직접 호출, 첨부를 저장하는 업무 SP 확인. 서버에 Hosting Bundle 10.0.14 설치 |
| 2026-10-30 | `fw-v1.1.0` | 화면 디자인 개편, 게시판 서식 편집기·본문 사진, 대시보드 차트 위젯(PR #65) | 병합 후 화면 확인 |
| 2026-10-23 | `fw-v1.0.0` | 1단계(프레임워크) 완료(PR #64까지): 인증·권한·메뉴·공통코드·다국어·설정·로그, 게시판·파일·PDF·레포트·대시보드·외부 API·알림·스케줄러, LDAP 조회 모듈, 업무 개발 이관 문서 | 업무 저장소 시작 기준 버전 |
