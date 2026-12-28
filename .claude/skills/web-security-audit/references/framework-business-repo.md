# WebDotNetFramework로 만든 업무 시스템 점검 절차

대상이 이 프레임워크에서 시작한 업무 저장소면 SKILL.md 1장 다음에 이 순서로 본다. 알아보는 법: `src/Portal.Web`, `db/Portal.Database/FW`, `Directory.Build.props`의 `<Version>`이 있다.

핵심은 **프레임워크가 막아 주는 것과 업무 코드가 지켜야 하는 것을 나누는 것**이다. 프레임워크는 로그인·세션·화면 권한·CSRF·업로드 검사를 맡는다. "이 기록을 이 사람이 다뤄도 되나"는 업무 SP만 알 수 있으므로 취약점은 대부분 여기서 나온다.

## 1단계. 프레임워크 버전부터 맞추기

1. 반영된 버전을 본다: `Directory.Build.props`의 `<Version>`, `git log --oneline --grep=fw-v`.
2. 프레임워크 원격의 최신 태그와 견준다.

   ```bash
   git fetch framework --tags
   git tag --list 'fw-v*' --sort=-v:refname | head -3
   ```
3. 뒤처져 있으면 **그 사이 보안 변경이 이 시스템의 알려진 취약점**이다. `docs/tech-spec.md` 태그 표와 `docs/security/apply-to-business-repos.md`를 최신 태그 기준으로 읽어(`git show <최신 태그>:docs/security/apply-to-business-repos.md`) 반영하지 않은 장을 보고서 표에 쓴다. 병합만 하고 "업무 저장소에서 할 일"을 하지 않은 장도 미반영이다.
4. 서버의 .NET 런타임이 그 버전이 요구하는 Hosting Bundle 이상인지는 운영 확인으로 남긴다.

원격이 없거나 접근할 수 없으면 "비교 못 함"이라고 쓰고 현재 버전 기준으로 계속한다.

## 2단계. 점검 대상 목록 뽑기

```powershell
pwsh -File .claude/skills/web-security-audit/scripts/Get-SecurityInventory.ps1 -Path . -OutFile ./security-scan/inventory.md
```

업무 SP 전부, 화면 경로 전부, 첨부 권한 등록, 고친 프레임워크 파일, `SECURITY-OK` 예외가 표로 나온다. 규칙은 두 가지다.

- **모든 줄을 본다.** "먼저 볼 것"은 순서일 뿐이다. 2026-12 점검의 높음 등급(부서 역할로 자기 권한 늘리기)은 데이터 범위 검사가 있는 SP라 이 표시가 붙지 않는다.
- 보고서에 "SP n개 중 n개 확인"이라고 쓴다. 다 못 봤으면 남은 것을 적는다.

스크립트를 못 돌리면 `git ls-files 'db/Portal.Database/*/StoredProcedures/*.sql' ':!db/Portal.Database/FW' ':!db/Portal.Database/LOG'`와 `git ls-files 'src/Portal.Web/Areas/*Controller.cs'`로 목록을 만든다.

## 3단계. 자동 규칙 테스트

```bash
dotnet test tests/Portal.UnitTests -c Release
```

`SpSecurityRuleTests`(fw-v1.20.0부터)가 권한 부여, 데이터 범위, 인증 정보 변경, 첨부 연결, 비밀값 읽기, 보안 표 쓰기, 로그 변경, 동적 SQL을 모든 업무 SP에서 확인한다.

- 걸린 SP는 취약 후보다. 테스트나 규칙을 고쳐서 통과시키지 않는다.
- `git grep -n "SECURITY-OK"`의 이유를 하나씩 코드와 맞춰 본다. "나중에 고침", "내부용"은 이유가 아니다.
- 통과해도 검사를 **부르는지**만 본 것이다. 결과를 제대로 쓰는지는 4단계에서 본다.

## 4단계. 업무 코드에서 볼 것

[access-matrices.md](access-matrices.md)의 표 B를 업무 대상마다 채우고, 업무가 권한·계정·외부 연동을 다루면 표 A·C·D도 채운다. 이 프레임워크에서 구체적으로 볼 것은 다음과 같다.

| 볼 것 | 바른 모양 | 흔한 실수 |
| --- | --- | --- |
| 데이터 범위 | 목록·한 건 조회·저장·삭제·엑셀 SP가 모두 `FW.UFN_DATA_SCOPE(@P_USER_ID, '프로그램 ID')`를 **회사·부서·사용자 세 열로** JOIN | 목록에만 넣음. 회사 열만 봄. 다른 화면의 프로그램 ID를 넘김 |
| 자식 기록 | 상세 행 SP가 부모 ID를 받고 JOIN으로 확인 | 상세 행 ID만 받음 |
| 상태 확인 | 승인·마감 뒤 저장·삭제를 SP가 거절 | 화면에서 버튼만 숨김 |
| 첨부 붙이기 | `USP_FILE_GROUP_CONFIRM_EXEC`에 `@P_RECORD_GROUP_ID = ISNULL(지금 가진 묶음, 0)` | 값을 안 넘기거나 화면이 넘긴 값을 그대로 넘김 |
| 첨부 보기 | 프로그램마다 `AddFileGroupAccessSp` 등록, SP 조건 = 한 건 조회 SP 조건, 상태에 따라 `EDIT_YN` | 등록 안 함. `FILE.RECORD_VIEW_STRICT`가 `N`이라 드러나지 않음 |
| 권한 없음 응답 | `MSG.NOT_FOUND` | "권한이 없습니다"로 기록이 있음을 알려 줌 |
| 기능 권한 | 바꾸는 Action마다 `[HttpPost, Func(...)]`, `TB_PROGRAM_API` 시드 | `[Func]`가 없으면 **읽기 권한만으로** 실행됨 |
| 화면이 보낸 값 | 작성자·회사·상태·금액은 서버가 정함 | 요청 모델에 그런 속성이 있고 그대로 저장 |
| 프레임워크 표 | 역할·권한·설정·세션 표는 프레임워크 SP로만 | 이관·초기화 SP가 직접 씀 |
| 업무 JS | `fw.ajax`·`fw.upload` | `fetch`를 직접 써서 `X-Portal-User`가 빠짐 |
| 외부 호출 | 프레임워크 송신 기능(`OutboundRequest`), 보고·취소는 `Idempotent: false` | `HttpClient` 직접 사용 |
| SSO 마무리(`git grep IExternalSignIn`) | 검증한 토큰의 `tid`+`oid`로 연결 표에서 찾은 사용자만 `CompleteAsync`에 넘김, 임시 쿠키를 바로 지움, `docs/security/apply-to-business-repos.md` 13-1을 모두 지킴 | 주소의 `userId`를 넘김(누구로든 로그인됨). UPN·이메일로 찾음. `Authority`가 `common` |
| 비밀값 | `TB_CONFIG` SECRET + `GetProtected` | `appsettings.json`이나 시드에 값 |
| 복사한 화면 | 로그인·`Mfa.cshtml`을 복사해 고친 것이 없음 | 프레임워크의 보안 수정이 전달되지 않음 |
| 개인정보 | 저장하지 않음. 꼭 필요하면 암호화·마스킹·보관 기간·파기 작업 | 기존 표를 옮기면서 주민번호·전화번호가 따라옴 |
| 업무 시드가 주는 프레임워크 권한 | 업무 역할에 `SYS_*` 같은 공용 관리 프로그램의 바꾸는 기능(`UPDATE`·`UPLOAD`·`DELETE`)을 주지 않음 | "업무 코드만 관리"하려고 공통코드·설정 화면 권한을 줌. 그룹·항목별 제한이 없어 **전체**를 고칠 수 있음 |
| 같은 데이터를 만드는 길 | 등록 SP의 검사를 처리 겸 등록 SP·일괄·연동 SP도 똑같이 함 | 마스터 저장 SP만 고치고 접수 SP의 신규 등록 분기는 그대로 |
| 동시성 검사 | `@P_ROW_VER IS NULL OR` 를 함께 씀(또는 서비스·모델에서 필수) | `행버전 <> @P_ROW_VER` 만 씀. 값을 빼고 보내면 NULL 비교라 통과 |
| 외부 인증 검증기 | TLS(LDAPS) 기본, 빈 비밀번호 거부 | 평문 바인딩이 코드 기본값 |
| 기존 시스템 연동 | 기존 업무 표도 신규 SP의 범위 조건으로만 읽음 | 기존 표에 회사·부서 열이 없어 조건을 생략 |

업무 시드에서 프레임워크 프로그램에 권한을 주는 줄을 모두 찾아 보고서에 쓴다.

```bash
git grep -n -E "N?'(SYS|LOG)_[A-Z_]+'" -- db/seed ':!db/seed/FW'
```

줄마다 그 프로그램이 업무 데이터만 다루게 제한되는지 SP를 열어 확인한다. 시드에서 권한을 빼도 MERGE 시드는 **이미 들어간 권한 행을 지우지 않는다**. 배포한 DB는 화면에서 회수하라고 보고서에 쓴다.

업무 규칙 체크리스트 `docs/handover/05-apply-and-integration-test.md` 5장(5-1~5-12)도 한 줄씩 판정한다.

## 5단계. 고칠 곳 가르기

| 취약점이 있는 곳 | 할 일 |
| --- | --- |
| 업무 파일(`Areas/<업무>`, `db/Portal.Database/<업무 스키마>`, `db/seed/<업무>`, 업무 JS) | 사용자가 요청했으면 이 저장소에서 고치고 테스트를 붙인다 |
| 프레임워크 파일 | 고치지 않는다. 보고서 "프레임워크에 전달" 표에 재현 방법과 함께 쓴다. 급하면 업무 쪽에서 임시로 막는 방법(메뉴 끄기, 권한 빼기, 설정 변경)을 함께 제안한다 |
| 프레임워크 파일을 업무 저장소가 고쳐서 생긴 것 | 프레임워크 원본으로 되돌리는 것을 권고한다 |
| 서버·DB 설정 | 운영 권고(R-번호). `AllowedHosts`, HTTPS 인증서, Hosting Bundle, `FILE.RECORD_VIEW_STRICT`, DB 계정 권한 |

프레임워크 소유 경로는 `docs/handover/04-new-business-repo.md` 4장에 있다.

## 6단계. 같은 실수가 다시 나오지 않게

- 고친 취약점마다 업무 통합 테스트(`tests/Portal.IntegrationTests/<업무>/`)에 거부 1개, 정상 1개를 둔다.
- 행 버전 검사는 "값 없이 보낸 요청" 거부 테스트를 함께 둔다.
- 같은 종류가 두 곳 이상에서 나왔으면 한 곳씩 고치는 것으로 끝내지 않는다. 공통 함수로 모으고, 그 함수를 부르지 않으면 실패하는 테스트를 붙인다.
- 여러 업무에 해당하는 규칙이면 프레임워크의 `SpSecurityRuleTests`에 더하자고 프레임워크 저장소에 올린다.
