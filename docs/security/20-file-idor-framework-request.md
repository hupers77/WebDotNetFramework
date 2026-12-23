# 20. 프레임워크 요청 — 첨부 파일 IDOR (업무 기록 첨부, 기록 단위 접근제어 누락)

> **프레임워크 검토 결과 (2026-12-23, `fw-v1.17.0`)**: 프레임워크에서 고칠 문제가 맞습니다. 아래 본문은 요청 당시 내용 그대로입니다.
>
> | 요청 | 결과 |
> | --- | --- |
> | 4-1 업무 접근 확인 확장 지점 | 반영(안 A + SP 연결). `IFileGroupAccessPolicy`, `AddFileGroupAccessSp(프로그램 ID, SP)`. 정책 오류·0행은 거부. 정책 없는 프로그램은 설정 `FILE.RECORD_VIEW_STRICT`(기본 N = 예전 동작)로 점진 전환 |
> | 4-2 EMP 회사 격리 | 변경 없음. 설계서 6장의 의도한 정책(회사 격리는 협력사 대상)이라 문서와 SP 주석에 명시 |
> | 4-3 ID 순회 난이도 | 변경 없음. 기록 단위 권한이 있으면 번호를 알아도 404 |
> | 4-4 문서 정정 | 반영 |
>
> **업무 저장소가 정책을 등록해야 막힙니다.** 방법: [반영 방법 9장](apply-to-business-repos.md#9-업무-기록-첨부의-기록-단위-권한-fw-v1170)


발송: 업무 저장소(Dooinfo-dotWeb) → 프레임워크 팀. 근거 코드 기준: `fw-v1.16.0` 반영 후 트리(2026-12-21).
관련 문서: [19번 보안 조치 현황](19-security-remediation-status.md), 업스트림 `docs/security/apply-to-business-repos.md` 3-4절.

## 1. 요약

공통 첨부 API(`GET /File/Download`, `/File/DownloadZip`, `/File/List`, `/File/Image`)는 **프로그램 단위 READ 권한 + 회사 격리** 수준에서만 접근을 강제한다. 게시글(TB_POST)이 아닌 **확정(`CONFIRM_YN='Y'`) 업무 기록에 붙은 첨부 묶음은 기록 단위 권한 검사에서 무조건 `VIEW_YN='Y'`** 로 통과한다.

결국 해당 프로그램의 READ 기능 권한만 있는 사용자가 **같은 회사의 다른 업무 기록(반출 신청, 계약서 등) 첨부 파일을 `FILE_ID`를 순회해 열람·다운로드**할 수 있다(`FILE_ID`는 `IDENTITY(1,1)` 순차 값).

- 성격: **알려진 설계 한계의 미완성** — 업스트림 문서(`apply-to-business-repos.md:101`)가 "그 프로그램 읽기 권한이 있으면 같은 회사의 다른 기록 첨부도 번호로 받을 수 있다"고 스스로 인정하고, **해결을 위해 프레임워크에 확장 지점(묶음 프로그램별 업무 접근 확인 SP 연결)을 요청**해 두었지만 **코드에 그 호크가 존재하지 않는다**. 이 문서는 그 확장 지점 신설을 요청한다.
- 심각도: **Medium** (공격에 프로그램 READ 권한이 필요, 게시글 첨부는 `UFN_POST_VISIBLE`으로 제한됨). 민감 첨부 프로그램(보안 반출 등)이 운영되면 **High**로 격상.
- 회사 격리 맹점: `USP_FILE_GET`의 격리 조건은 **PARTNER만** 회사 체크를 받으므로, **EMP(내부) 사용자는 회사 조건 자체가 적용되지 않는다** — 다른 회사 EMP 간 접근도 성립할 여지가 있다.

## 2. 공격 경로 (현재 코드)

4개 엔드포인트 모두 동일한 3단계 검사만 수행한다 (`src/Portal.Web/Controllers/FileController.cs`):

1. `files.GetAsync(id)` → `USP_FILE_GET` — 유일한 접근 조건: `U.[USER_TYPE_CD] <> 'PARTNER' OR G.[COMPANY_CD] = U.[COMPANY_CD] OR G.[SHARE_YN] = 'Y'` (소유권 체크 없음, `USP_FILE_GET.sql:20`)
2. `DemandAnyFuncAsync(file.ProgramId, FuncCodes.Read)` — 프로그램 기능 권한
3. `DemandViewAsync(fileGroupId, ...)` → `USP_FILE_GROUP_ACCESS_GET` — 기록 단위 권한. 그런데:

```sql
-- USP_FILE_GROUP_ACCESS_GET.sql:25-34
CASE
  WHEN G.[CONFIRM_YN] = 'N' THEN IIF(G.[REG_ID] = @P_USER_ID, 'Y', 'N')   -- 임시 묶음: 본인
  WHEN EXISTS (...TB_POST의 FILE_GROUP_ID/IMAGE_GROUP_ID...)
    THEN IIF(EXISTS (...UFN_POST_VISIBLE...), 'Y', 'N')                  -- 게시글: 글 보기 규칙
  ELSE 'Y'                                                                -- ← 업무 기록 첨부: 무조건 통과
END AS [VIEW_YN]
```

SP 헤더 주석(6행)도 의도를 스스로 밝힌다: "그 밖의 확정된 묶음은 프로그램 권한과 회사 격리(파일 SP)로 판단한다('Y')".

**재현**: 회사 A EMP U1이 업무 기록 R1(프로그램 P, 확정)에 첨부 F1 업로드 → 회사 A의 다른 EMP U2(P READ 보유, R1 업무 접근 없음)가 `GET /File/Download/{F1}` 호출 → 200 OK + 원본 바이너리. `FILE_ID`가 `IDENTITY(1,1)`이라 1부터 순차 스캔으로 존재 유무(200/404)와 대상 파일 나열이 가능. `List`·`DownloadZip`·`Image`도 동일.

**미영향 확인**: 게시글 첨부·본문 사진 묶음은 `UFN_POST_VISIBLE`(비밀글·게시기간·공개 회사) 적용 → 안전. 확정 전 임시 묶음은 올린 사람만.

## 3. 프레임워크 수정 대상

| 파일 | 위치 | 내용 |
| --- | --- | --- |
| `db/Portal.Database/FW/StoredProcedures/USP_FILE_GROUP_ACCESS_GET.sql` | 25-34 | `ELSE 'Y'` 분기 — 기록 단위 규칙 부재의 핵심 |
| `db/Portal.Database/FW/StoredProcedures/USP_FILE_GET.sql` | 20 | 회사 격리가 PARTNER 한정 (EMP 우회) |
| `src/Portal.Web/Controllers/FileController.cs` | 96-153 | List/Download/Image/DownloadZip — 3단계 검사만 |
| `src/Portal.Infrastructure/Files/FileService.cs` | (호출부) | `GetAccessAsync` 등 — 호크가 들어갈 지점 |
| `db/Portal.Database/FW/Tables/TB_FILE.sql`, `TB_FILE_GROUP.sql` | 5 | `IDENTITY(1,1)` — ID 예측 가능 (보조) |
| `docs/security/apply-to-business-repos.md` | 3-4절 | 확장 지점 요청이 문서에만 있고 코드에 없음 (문서-코드 불일치) |

## 4. 요청 사항

### 4-1. (핵심) 묶음 프로그램별 업무 접근 확인 확장 지점

`ELSE 'Y'` 분기를, **그 기록을 볼 수 있는 사용자에게만 `VIEW_YN='Y'`** 가 되는 경로로 대체하는 호크 신설. 두 안:

- **안 A (권장) — C# 정책 호크**: 프레임워크에 프로그램 ID keyed 정책 인터페이스(예: `IFileGroupVisibilityPolicy`, `Task<bool> CanViewAsync(FileGroupInfo group, CurrentUser user)`)를 두고, 업무 저장소가 DI에 자기 업무의 가시성 판단(기존 데이터 범위 규칙 재사용)을 등록한다. `FileService.GetAccessAsync`가 `CONFIRM_YN='Y'` 비게시물 묶음에서 정책을 조회해 평가하고, **정책이 없거나 평가가 실패하면 `NOT_FOUND`(fail-closed)**.
- **안 B — DB lookup**: `TB_FILE_GROUP`에 원출처 기록 연결(`SOURCE_SCHEMA_CD`/`SOURCE_TABLE_CD`/`SOURCE_ROW_ID` 등)을 기록하고, 프로그램별 업무 확인 SP/함수(예: `UFN_BIZ_RECORD_VISIBLE(program_id, user_id, group_id)`)를 매핑 테이블에서 lookup해 SP에서 호출. 업스트림 문서가 "SP 연결"로 표현한 방향.

**과기(transition) 주의**: 기존 업무 프로그램의 첨부 뷰가 `ELSE 'Y'`에 의존하므로, 호크 도입과 동시에 전면 fail-closed로 가면 **기존 화면이 깨진다**. 프로그램별 opt-in(예: `FILE.STRICT_VIEW_PROGRAMS` 설정, 또는 "정책 미등록 프로그램만 기존 'Y'") 같은 점진 전환을 함께 설계해 달라.

실패 응답은 기존 `DemandViewAsync` 패턴대로 존재를 드러내지 않는 `MSG.NOT_FOUND`(404).

### 4-2. 회사 격리 정책 정정 (의결 필요)

`USP_FILE_GET.sql:20`의 `U.[USER_TYPE_CD] <> 'PARTNER' OR ...` — EMP가 회사 조건을 완전히 우회하는 것이 **의도된 공용 포털 정책인지** 확인해 달라. 의도된 것이면 문서에 명시, 아니라면 EMP에도 `G.[COMPANY_CD] = U.[COMPANY_CD] OR G.[SHARE_YN] = 'Y'` 적용.

### 4-3. (보조, 선택) ID 순회 난이도

파일·묶음 ID를 공개 값으로 GUID 토큰으로 발급·조회하거나, 최소한 단기간 다수 404에 대한 탐지 룰.

### 4-4. 문서 정정

`apply-to-business-repos.md` 3-4절의 "확장 지점 요청" 문구가 구현되면 갱신 (현재는 요청 상태로 남아 있음).

## 5. 업무 저장소의 중간 완화 (호크 배포 전)

업스트림 문서가 권장하는 그대로, **민감한 첨부(보안 반출 등)는 별도 프로그램 ID로 분리**해 READ 권한을 최소 인원에만 부여한다. (권한 기반 세분 격리 — 이번 조치와 별개로 적용 예정.)

## 6. 검증 기준 (프레임워크 PR)

- 게시글 첨부·본문 사진: 기존 접근 그대로(회귀 없음)
- 임시 묶음: 올린 사람만
- 업무 기록 첨부 + 정책 등록 프로그램: 기록을 볼 수 있는 사용자만 200, 나머지는 404
- 정책 미등록 프로그램: 전환 방식(4-1)에 따른 동작 확인
- `USP_FILE_GET` 변경 시 PARTNER 회사 격리 회귀 테스트
- 통합 테스트는 `db-integration`에 추가

## 부록. 증거 (현재 트리 원문)

**A. `USP_FILE_GET.sql:13-20` — 파일 조회의 유일한 접근 조건:**

```sql
  SELECT F.[FILE_ID], F.[FILE_GROUP_ID], G.[PROGRAM_ID], G.[COMPANY_CD], G.[SHARE_YN], ...
    FROM [FW].[TB_FILE] F
    JOIN [FW].[TB_FILE_GROUP] G ON G.[FILE_GROUP_ID] = F.[FILE_GROUP_ID]
    JOIN [FW].[TB_USER] U ON U.[USER_ID] = @P_USER_ID AND U.[USER_STAT_CD] = 'ACTIVE'
   WHERE F.[FILE_ID] = @P_FILE_ID
     AND F.[DEL_YN] = 'N'
     AND (U.[USER_TYPE_CD] <> 'PARTNER' OR G.[COMPANY_CD] = U.[COMPANY_CD] OR G.[SHARE_YN] = 'Y');
```

**B. `FileController.cs:105-115` — 다운로드 (나머지 3 엔드포인트 동일 패턴):**

```csharp
    [HttpGet]
    public async Task<IActionResult> Download(long id)
    {
        var file = await files.GetAsync(id, HttpContext.RequestAborted) ?? throw new BizException(MessageKeys.NotFound);
        await DemandAnyFuncAsync(file.ProgramId, FuncCodes.Read);
        await DemandViewAsync(file.FileGroupId, await CanAsync(file.ProgramId, FuncCodes.Update));
        var content = await files.OpenDownloadAsync(file, HttpContext.RequestAborted);
        Response.Headers.CacheControl = "no-store";
        return File(content, "application/octet-stream", file.OrgFileNm);
    }
```

**C. `TB_FILE.sql:5` / `TB_FILE_GROUP.sql:5`:**

```sql
  [FILE_ID] BIGINT IDENTITY(1,1) NOT NULL,
```

**D. `docs/security/apply-to-business-repos.md:101` (업스트림 문서, 한계 인정 + 호크 요청):**

> 업무 기록에 붙은 묶음은 묶음 프로그램 권한과 회사 격리까지만 확인합니다. 그 프로그램 읽기 권한이 있으면 같은 회사의 다른 기록 첨부도 번호로 받을 수 있습니다. … 프레임워크 저장소에 확장 지점(묶음 프로그램별 업무 접근 확인 SP 연결)을 먼저 요청합니다. 그 전까지는 민감한 첨부를 프로그램 단위로 나누어(예: 보안 반출 첨부는 별도 프로그램) 권한으로 막습니다.

**E. 호크 미실재 확인**: `src/`에서 `GROUP_ACCESS` 참조는 `FileService.cs`(호출), `FileController.cs`, `FileModels.cs`뿐 — 프로그램별 업무 접근 연결 지점이 코드에 없다.
