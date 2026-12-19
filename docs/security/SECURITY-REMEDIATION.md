# 보안 점검 결과 조치 계획 (프레임워크 요청 / 업무화면 수정)

근거: FINAL-REPORT.md (34건, high 7 / medium 15 / low 12, 기능 결함 포함).
표기: `#n` = 리포트 Findings 번호.

> 주의: 리포트는 모델이 만든 주장이며 2건은 인용 위치가 checkout에 없음(#22, #27). 착수 전 해당 코드를 직접 확인할 것.
> 아래 "공통 원인"을 프레임워크에서 고치면 여러 건이 한 번에 닫힌다. 업무 쪽 개별 수정은 방어 심층(defense in depth)용이다.

---

## 0. 한눈에 보는 우선순위

| 순위 | 항목 | 담당 | 관련 # |
|---|---|---|---|
| P0 | 로그인/MFA/Join 폼에 antiforgery 토큰 없음 → 400 (사실이면 전 사용자 로그인 불가) | 프레임워크 | #5 (+ 반박·비보안 처리된 로그아웃/언어/프로필 폼) |
| P0 | JSON 아닌 요청이면 모델 검증(400)을 건너뛰는 `ApiExceptionFilter` | 프레임워크 | #1,#14,#15,#16,#27,#28 |
| P1 | HtmlSanitizer 2차 시간 복잡도 | 프레임워크 | #1,#2 |
| P1 | 메일 HTML 본문 필터 부재/우회 (Lang 문구, 템플릿 블랙리스트) | 프레임워크(공통 포털) | #3,#4,#6 |
| P1 | 비밀번호 변경 시 기존 세션 미해지 | 프레임워크 | #8,#17 |
| P1 | SECRET 설정값(SMTP 비밀번호) 읽기 불가 → 메일/OTP 전면 실패 | 프레임워크 | #13 |
| P2 | 신뢰 프록시 기반 클라이언트 IP 해석 | 프레임워크+인프라 | #18,#19 |
| P2 | GAT 이력조회 기간 상한/인덱스, 배치 건수 상한, 차량 개명 시 이력 혼선 | 업무(GAT) | #9,#10,#14,#15,#11 |
| P2 | EAI 호출 재시도/응답 위변조 | 업무+프레임워크 | #20,#21 |
| P3 | 나머지 low | 각 담당 | #22~#34 |

---

## 1. 프레임워크 팀 수정 요청

대상: `Portal.Framework.Web`, `Portal.Infrastructure`, `Portal.Security`, `Portal.Data`, `Portal.Core`, `db/Portal.Database/FW`, 공용 레이아웃/JS.

### F-1. 인증 페이지 antiforgery 발급 (#5) — 최우선 확인
- 현상: `_AuthLayout.cshtml`이 `GetAndStoreTokens`를 호출하지 않아 `__Host-portal-csrf` 쿠키와 `csrf-token` 메타가 없고, `login-encrypt.js`는 `form.submit()`으로 네이티브 제출한다. 전역 `AutoValidateAntiforgeryToken`(PortalWebExtensions.cs:86)이 POST를 400으로 거부한다는 주장.
- 먼저 할 일: 실제 환경에서 로그인 POST가 400인지 재현. (기존 통합테스트가 로그인을 통과시킨다면 리포트가 틀린 것.)
- 요청:
  1. `_AuthLayout`에서 `_PortalLayout.cshtml:28`과 동일하게 토큰 발급.
  2. 폼 공통 처리: `fw.js`에서 `method=post` 폼 제출 시 토큰 hidden 필드를 자동 주입하거나, 폼용 TagHelper(`<fw-form>`)로 `@Html.AntiForgeryToken()`을 자동 삽입. 개별 화면에서 빠뜨리지 않게 한다.
  3. 같은 원인의 비보안 처리 항목(헤더 로그아웃/언어 폼 `_PortalLayout.cshtml:84-103`, 내 프로필 언어 폼 `Profile.cshtml:42`)도 한 번에 해결됨.
  4. `/Account/Join`이 #5 대상에 포함되는지 확인 (리포트 Facts 항목).

### F-2. 요청 종류와 무관한 모델 검증 (#1,#14,#15,#16,#27,#28 공통 원인)
- 현상: `ApiExceptionFilter.cs:68`이 `RequestKind.WantsJson`일 때만 invalid ModelState → 400. `Accept`/`X-Requested-With`를 빼면 `[StringLength]`, `[MaxLength(200)]`, `[Length(1,200)]` 등 모든 상한이 무력화됨.
- 요청:
  1. `[FromBody]` JSON 액션은 `WantsJson` 여부와 관계없이 ModelState 오류 시 400 반환.
  2. `RequestKind.WantsJson` 판정을 클라이언트 헤더에만 의존하지 않게 (Content-Type이 JSON이거나 `[FromBody]` 액션이면 JSON으로 간주).
  3. 전역 요청 본문 상한(web.config `maxAllowedContentLength` 30MB)을 낮추고 업로드 액션만 `[RequestSizeLimit]`으로 개별 상향.
- 효과: 업무 쪽 #14,#15 및 시스템 메뉴/언어 저장(#16,#28), 게시글 본문 길이 상한이 한 번에 복구된다.

### F-3. HtmlSanitizer 성능 (#2, #1)
- `HtmlSanitizer.cs:211` `CloseTo`가 닫는 태그마다 `Stack.Contains`(O(깊이))를 수행. 이름별 카운트 `Dictionary<string,int>`를 스택과 병행 유지해 O(1)로, 추가로 최대 중첩 깊이/입력 길이 상한 적용.
- 참고: "저장된 글 재조회 시 재살균도 2차" 주장은 반박됨(저장 시 LIFO로 닫혀서 안전).

### F-4. 메일 본문 HTML 안전성 (#3,#4,#6 + Facts의 CRLF)
- #4/#6: `IsSafeBody`(MsgTemplateAdminService.cs:86-90)와 `USP_MSG_TEMPLATE_SAVE.sql:40-44`의 문자열 블랙리스트는 HTML 엔티티 인코딩(`&#61;`, `&#58;`)으로 우회됨. 블랙리스트를 버리고 기존 `HtmlSanitizer`(화이트리스트)로 저장 전 정제. SP 쪽 LIKE 필터는 보조로만 둔다.
- #3: `MfaCodeMailer.cs:46`이 Lang 문구 `MAIL.OTP_BODY`를 그대로 HTML 본문에 삽입. 치환 인자는 인코딩하고, 문구 자체는 저장 시(`LangAdminService.SaveAsync`, `PreviewUploadAsync`) 정제하거나 OTP 메일 본문을 템플릿 경로(정제됨)로 통일.
- Facts 연계: `MfaCodeMailer.cs:48`의 제목(`MAIL.OTP_SUBJECT`, `SITE.NAME`)에서 CR/LF 제거. .NET의 `MailMessage.Subject` 처리 확인 전에는 방어적으로 제거.
- #6은 수신 메일 클라이언트가 활성 HTML을 렌더링하는 경우에만 성립(조건부).

### F-5. 세션 수명주기 (#8,#17 + Primitive X-994bb071af)
- `USP_AUTH_PWD_CHANGE_EXEC`가 `TB_USER_SESSION`을 건드리지 않음. `USP_AUTH_ADMIN_INIT_EXEC.sql:43-46`처럼 같은 트랜잭션에서 사용자의 다른 활성 세션을 종료(현재 세션만 제외 가능).
- `USP_AUTH_SESSION_CHECK_EXEC`는 MFA 정책 변경도 재평가하지 않음(Primitive). MFA를 켠 뒤 기존 세션 만료/재인증을 정책으로 정할지 결정.

### F-6. 계정 유형과 점검 모드 (#7, #12)
- #7: 로그인 경로에 `USER_TYPE_CD` 제한이 없음. 단, 설치용 sysadmin이 `SYSTEM` 유형으로 로그인하는 것이 문서화된 정상 흐름(반박 항목 X-1fa21b8d38)이므로 "SYSTEM 전면 차단"이 아니라 허용 목록(예: 지정 계정만) 또는 설정 키로 제한. 실제 DB에 비밀번호가 있는 다른 SYSTEM 계정이 있는지 먼저 조회(조건부 항목).
- #12: `SYS.MAINTENANCE_MODE`가 시드/상수/문서에만 있고 어디서도 읽히지 않음. `PortalSessionHandler`(CheckSessionAsync 직후) 또는 세션 체크 SP에서 'Y'면 비관리자 거부하도록 구현하거나, 사용하지 않는다면 설정/문서에서 제거.

### F-7. 설정 비밀값 읽기 (#13) — 기능 장애
- `PortalConfig.GetString`이 `ENC_YN='Y'`이면 예외를 던지고 `IPortalConfig`에 비밀값 API가 없어 `MAIL.SMTP_PASSWORD`, `LDAP.BIND_PASSWORD`를 읽지 못함 → 인증 SMTP 사용 시 모든 메일과 이메일 OTP 실패, 큐 행은 3회 후 주소 삭제되며 폐기.
- 요청: `IPortalConfig.GetSecret`(복호화) 추가 또는 `GetString`이 보호값을 반환하게 하여 `secrets.Unprotect`가 도달 가능하게. `MailQueueSender`의 catch 범위도 `ConfigValueException`까지 넓혀 원인을 기록. SECRET 키 읽기 단위 테스트 추가.

### F-8. 신뢰 프록시/클라이언트 IP (#18, #19)
- 파이프라인에 ForwardedHeaders가 없어 `Connection.RemoteIpAddress`가 TCP 상대. 프록시/LB 뒤라면 API 클라이언트 IP 허용목록(#18), 파트너 로그인 IP 허용목록(#19), 토큰 발급 레이트 키가 모두 프록시 주소로 수렴.
- 먼저 인프라에 확인: IIS 앞에 프록시/LB가 있는가. 있으면 `UseForwardedHeaders` + `KnownProxies/KnownNetworks`를 명시. 없으면 "직접 연결 전제"를 문서화.
- `/health` 버전 노출 및 로그인 레이트는 inprocess 호스팅이면 실제 IP가 보여 반박됨(프록시가 없을 때 한정).

### F-9. 엑셀 업로드 XXE (#22)
- `ExcelReader.Read` 전에 업로드 스트림을 zip으로 열어 DOCTYPE(`<!DOCTYPE`, 대소문자 무시)이 있는 항목이 있으면 거부. 인용 경로가 외부 SDK 소스(deps)라 "checkout에 없음"으로 표시됨 → 실제 SDK 버전에서 `.rels` 로딩 방식을 먼저 재현 테스트.

### F-10. 아웃바운드 재시도 정책 (#20)
- `OutboundApiClient.cs:111-113`이 GET이면 `Idempotent:false`를 무시하고 재시도. `Idempotent:false`는 메서드와 무관하게 attempts=1로 처리. `RetryCount` 기본값(UI `api-outbound.js:117`, 모델, DB DEFAULT 2)도 재검토.

### F-11. 낮은 우선순위(프레임워크/공통 포털)
| # | 요청 |
|---|---|
| #23 | 잠금 임계 도달 시 운영 알림, 계정별(IP 무관) 시도 제한 검토 |
| #33 | AD 분기에도 더미 PBKDF2/지연 보정(인증 시간 균일화) |
| #34 | GET으로 카운터/읽음 기록(`Board/View`, `File/Download`) → POST 비콘으로 분리 또는 위험 수용 결정 |
| #29 | 파트너 가입 요청 총량/회사별 대기 건수 상한, REQUESTED 행 정리 배치 |
| #32 | PII 보존기간 설정키와 파기 잡(JOB 프레임워크) 신설 (GAT 연락처 포함) |
| #30 | `USP_USER_FAVORITE_SAVE`에서 사용자 가시 메뉴 트리 검증 |
| #31 | `USP_COMMENT_SAVE` INSERT 건수 확인 후 알림 큐잉 |

---

## 2. 업무화면(GAT 등) 수정 사항

대상: `Areas/Gat`, `db/Portal.Database/GAT`, 레거시 DB(`dooinfoiv`) 연계.
F-2가 적용되어도 서비스 계층 상한은 별도로 둬서 헤더/프레임워크 설정에 의존하지 않게 한다.

### G-1. 배치 건수 상한 (#14, #15, #27)
| 위치 | 수정 |
|---|---|
| `CarryInMultiService.PassAsync` / `CarryOutMultiService.RunAsync` (InMulti/OutMulti Pass·Fail) | `request.Items.Count > 200` → `BizException(MSG.INVALID_INPUT)` |
| `VehicleMasterService.SetUseAsync` (Hide/Unhide) | `rows.Count` 1~200 검증. `USP_VEHICLE_DEL`에도 행 수 상한 |

### G-2. 이력 조회/엑셀 부하 (#9, #10)
- `USP_CARRY_IN_GET_LIST`, `USP_CARRY_OUT_GET_LIST`: `TO<FROM`만 검사. `USP_VEHICLE_IO_GET_LIST`의 `HIST_MAX_DAYS` 방식으로 최대 조회기간 상한 추가(설정 키화).
- 엑셀 내보내기 루프(최대 20회 호출)에 총 건수/기간 상한 적용.
- 인덱스: `CARRY_IN10`(GATE_DATE/REQ_DATE), `CARRY_OUT10`(REQ_DATE/GATE_DATE/OUT_RSVDT). 레거시 DB 소유 팀/DBA와 협의 필요(운영 중 테이블이라 온라인 인덱스 생성 검토).

### G-3. 차량 마스터 개명 시 이력 혼선 (#11)
- `USP_VEHICLE_SAVE.sql:73-76` 중복 검사가 `USE_YN='Y'`만 봄. 숨김 마스터가 미종결 `TB_VEHICLE_IO`(OUT_DT IS NULL)를 가진 번호로 신규 등록/개명하는 것을 insert/update 양쪽에서 거부(`USP_VEHICLE_DEL.sql:32-42`의 해제 시 검사와 동일 로직).

### G-4. EAI 연동 (#20, #21)
- `EaiGateway.cs:54`: 보고/취소(I_GUBUN=2/3)는 상태 변경이므로 POST + `Idempotent:false`로 전송, 조회(I_GUBUN=1)만 GET. 문서(07-eai-test-results.md)에 EAI가 POST를 받는다고 명시됨.
- 운영 등록 시 EAI 대상 RetryCount=0 확인(F-10 적용 전 임시 방편).
- #21: 평문 HTTP·무인증 채널이므로 EAI 앞 TLS 종단 후 https 대상 등록, 가능하면 요청 ID 에코 검증. THREAT-MODEL W4에 이미 등재된 위험이라 수용/완화 결정만 필요. EAI 연동 자체가 아직 GAT 흐름에 연결되지 않음(`CarryInService.cs:8`)이므로 연결 시점에 반영.

### G-5. 연락처 PII 보존 (#32)
- `TB_VEHICLE.CONTACT_ENC`와 이력 연락처의 보존기간 결정 후 파기 잡 구현(F-11과 공동, 업무 담당이 기간 정의).

### G-6. 확인 필요 사실(코드로 판단 불가)
- MES 전송/재시도 SP(`USP_VEHICLE_MES_SEND_EXEC`, `USP_JOB_VEHICLE_MES_RETRY_EXEC`)가 `MES_ENABLED` 확인, 중복 방지, 재시도 상한을 갖는지 (저장소 밖).

---

## 3. 공통 포털 화면 (Board / Sys) — 프레임워크팀 또는 포털 담당

| # | 파일 | 수정 |
|---|---|---|
| #16 | `MenuAdminService.SaveAsync` | Rows 500 초과 거부 |
| #28 | `LangAdminService.SaveAsync` | Rows 500 초과 거부 |
| #25 | `BoardModels.cs:235` / `BoardService.SaveAsync` | Targets 개수 상한 추가 |
| #26 | `BoardModels.cs:57` / `USP_POST_GET_LIST` | PageNo 상한 또는 오프셋 상한 |
| #24 | `USP_POST_GET` / `BoardController.View` | 게시판 코드 필터를 SP에 추가하거나 게시판 일치 확인 후 카운트 |

---

## 4. 확인/결정이 필요한 사항

1. 로그인 400이 실제로 재현되는가 (F-1).
2. 프록시/LB가 IIS 앞에 있는가 (F-8: #18,#19).
3. DB에 비밀번호가 있는 SYSTEM 계정이 설치용 sysadmin 외에 있는가 (F-6).
4. 수신 메일 클라이언트의 활성 HTML 렌더링 여부 (#6).
5. 레거시 DB 인덱스 추가 가능 여부와 담당 (G-2).
6. AD 동기화 배치가 `TB_CACHE_VERSION('AUTH')`를 갱신하는지, 퇴사자 계정을 잠그는지 (저장소 밖, 리포트 Facts).

## 5. 이 계획의 한계
- 리포트에서 가져온 내용이며 코드 확인은 하지 않았다. 2건은 인용 위치가 checkout에 없다(#22, #27; #27은 `ApiResultFilter.cs`가 아니라 `ApiExceptionFilter.cs:68`로 보임).
- 수정 순서는 F-1, F-2 → F-3, F-4, F-5, F-7 → 나머지를 권장한다. F-2는 6건을 함께 해결한다.

## 6. 프레임워크 조치 결과 (2026-12-19 추가)

위 1~5장은 올린 원본 그대로 두고, 프레임워크 저장소에서 실제로 한 조치만 여기에 적는다. 업무 저장소가 할 일은 [apply-to-business-repos.md](apply-to-business-repos.md) 7장에 있다.

| # | 조치 버전 | 조치 |
|---|---|---|
| #5 (+로그아웃·언어·프로필 폼) | 조치 불필요 (`fw-v1.10.0`에서 회귀 테스트만) | 사실 아님: 폼 TagHelper가 토큰 hidden 필드와 CSRF 쿠키를 자동으로 넣고, 기존 화면 테스트가 그 토큰으로 로그인한다 |
| #1, #16, #28 (+업무 #14, #15, #27 우회 경로) | `fw-v1.10.0` | `ApiResult`를 돌려주거나 `[FromBody]`를 받는 Action은 요청 헤더와 무관하게 잘못된 입력이면 400. JSON 본문 요청도 JSON 요청으로 판단 |
| #2 | `fw-v1.10.0` | `HtmlSanitizer` 닫는 태그 처리 O(1), 중첩 한도 100 |
| #25, #26 | `fw-v1.10.0` | 게시판 공개 대상 1000개, 쪽 번호 1000 상한 |
| #13 | `fw-v1.11.0` | `IPortalConfig.GetProtected`, SMTP·LDAP 비밀번호를 읽도록 수정 |
| #3, #4, #6, OTP 제목 CR/LF | `fw-v1.11.0` | 메일용 화이트리스트 필터 `HtmlSanitizer.SanitizeMail`(메시지 템플릿 저장, 인증번호 메일), 제목 제어 문자 제거 |
| #8, #17 | `fw-v1.12.0` | 본인 비밀번호 변경 시 지금 세션만 남기고 다른 세션 종료 |
| MFA 정책 (Primitive) | `fw-v1.12.0` | MFA 정책을 켜면 MFA 없이 만든 세션은 `MFA_REQUIRED`로 끝나 다시 로그인 |
| #12 | `fw-v1.12.0` | `SYS.MAINTENANCE_MODE`=Y면 관리자 역할만 로그인·사용 |
| #7 | `fw-v1.12.0` | `AUTH.SYSTEM_LOGIN_IDS`(기본 `sysadmin`)에 있는 SYSTEM 계정만 화면 로그인 |
| #33 | `fw-v1.12.0` | AD 경로에도 더미 해시 계산 (외부 서버 응답 시간 차이는 남음) |
| #23 | 보류 | 잠금 중에는 잠금 시간이 늘지 않는 기존 동작 확인. 잠금 도달 운영 알림은 하지 않음 |
| #20 | `fw-v1.13.0` | `OutboundRequest.Idempotent`를 `bool?`로: false면 GET도 1번만 |
| #18, #19 | `fw-v1.13.0` | `Portal:ForwardedHeaders:KnownProxies`/`KnownNetworks`(선택): 믿는 프록시의 `X-Forwarded-For`만 사용 |
| #22 | `fw-v1.13.0` | 엑셀을 열기 전에 XML·관계 파트의 DOCTYPE 거절. OpenXml SDK 3.5.1에 DTD를 먼저 처리하는 경로가 있음을 확인(외부 개체 요청은 관찰되지 않음) |
| #24 | `fw-v1.14.0` | `USP_POST_GET @P_BOARD_CD`: 다른 게시판 주소로 열면 조회 수·조회자 기록 전에 NOT_FOUND |
| #31 | `fw-v1.14.0` | `USP_COMMENT_SAVE`: 댓글이 들어가지 않으면 NOT_FOUND, 알림을 쌓지 않음 |
| #30 | `fw-v1.14.0` | 즐겨찾기 추가는 지금 메뉴 트리에 보이는 메뉴만 (해제는 그대로) |
| #29 | `fw-v1.14.0` | 회사별 처리 대기 가입 신청 상한 `PARTNER.JOIN_MAX_PENDING`(기본 20). IP당 분당 10건 제한은 그대로 |
| #32 | `fw-v1.14.0` (틀만) | 기본 보관 기간 설정 `PII.RETENTION_DAYS`(기본 0 = 파기 안 함)와 기준 시각 함수 `FW.UFN_PII_PURGE_BEFORE`. 기간·대상·파기 작업은 업무 저장소(G-5) |
| #34 | 위험 수용 (`fw-v1.14.0`에 기록) | GET으로 조회 수·조회자 기록(게시판 보기, 첨부 받기). 남이 링크를 열게 해도 그 사람 이름으로 조회 수 1이 오르는 정도이고, 볼 권한이 없는 글은 #24 조치로 기록되지 않음. POST 비콘은 만들지 않음 |
| #9, #10, #11, #14, #15, #21, #27(서비스 상한), G-1~G-6 | 업무 저장소 | 프레임워크 저장소에 코드가 없음 |
