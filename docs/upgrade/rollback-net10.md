# .NET 10 되돌림 안내 (`fw-v1.8.0` → `fw-v1.9.0`)

작성: 2026-12-19. 대상: 프레임워크에서 시작한 업무 저장소 개발자, 개발 PC·GitLab 러너·웹 서버 담당자.

`fw-v1.9.0`은 `fw-v1.8.0`의 .NET 11 전환을 되돌려 .NET 10 LTS로 돌아온 버전입니다. **기능·DB(SP·표·시드)·화면·설정 키 변경은 없습니다.** `fw-v1.8.0` 태그는 붙이지 않았으므로, 업무 저장소는 대부분 `fw-v1.7.0`에서 바로 `fw-v1.9.0`으로 옵니다.

## 1. 되돌린 이유

| 문제 | 근거 |
| --- | --- |
| Visual Studio 2022는 .NET 11 SDK를 쓸 수 없음. VS 2026도 18.11 이상이어야 SDK가 로드되고, `net11.0` 대상은 18.12 이상만 지원(그 아래는 NETSDK1249 경고, 경고 = 오류 빌드에서 실패 가능) | [.NET SDK·MSBuild·Visual Studio 버전 표](https://learn.microsoft.com/dotnet/core/porting/versioning-sdk-msbuild-vs), [NETSDK1249](https://github.com/dotnet/docs/issues/57244) |
| SqlPackage(최신 170.6.60, 2026-11-24)는 .NET 8/10용만 있어, .NET 11에서는 `DOTNET_ROLL_FORWARD=Major`로 억지로 실행해야 했음. 스크립트 밖(수동 실행, Visual Studio)에서는 .NET 10 런타임이 없으면 실패 | [SqlPackage 릴리스 노트](https://learn.microsoft.com/sql/tools/sqlpackage/release-notes-sqlpackage) |
| .NET 11은 STS로 지원 종료일이 .NET 10 LTS와 같음(둘 다 2028-11-14). 올려서 지원 기간이 늘지 않음 | [.NET 지원 정책](https://dotnet.microsoft.com/platform/support/policy/dotnet-core) |

개발 도구는 **Visual Studio 2026**으로 정했습니다(사용자 결정 2026-12-19). 그래서 SDK는 VS 2022용 10.0.1xx 대역이 아니라 최신 **10.0.4xx 대역(10.0.405)**을 씁니다. 10.0.2xx 이상 대역은 Visual Studio 2026(18.0 이상)이 필요하고, 10.0.405는 VS 18.11.5에 들어 있습니다([.NET 10 다운로드](https://dotnet.microsoft.com/download/dotnet/10.0)).

## 2. 프레임워크에서 바뀐 파일

| 파일 | 변경 |
| --- | --- |
| `global.json` | SDK `11.0.100` → `10.0.405` (`rollForward: latestFeature` 그대로) |
| `Directory.Build.props` | `<TargetFramework>` `net11.0` → `net10.0`, `<Version>` `1.8.0` → `1.9.0` |
| `Directory.Packages.props` | Microsoft 패키지 4개 `11.0.0` → `10.0.16` (2026-12-08 보안 패치. `fw-v1.7.0`은 10.0.14) |
| `dotnet-tools.json` | SqlPackage `170.5.96` → `170.6.60` (.NET 10 빌드 포함 최신판) |
| `.gitlab-ci.yml`, `.github/workflows/ci.yml`, `db/ops/local-docker.sh`, `db/ops/local-setup.ps1` | `DOTNET_ROLL_FORWARD=Major` 삭제 (`fw-v1.7.0`과 같은 내용) |
| `tests/Portal.UnitTests/**` | 그대로. `fw-v1.8.0`의 CA2026 수정(`JsonElement.Parse`)은 .NET 10에도 있는 API라 유지 |

검증: .NET SDK 10.0.405로 `dotnet build Portal.sln -c Release`(경고 = 오류) 성공(경고 0), DB 프로젝트 빌드 성공, 단위 테스트 882건과 DB 없는 웹 테스트 252건 통과, 취약 패키지 0건, `dotnet sqlpackage /version`이 roll-forward 없이 170.6.60으로 실행됨. DB 통합 테스트는 단계 종료 통합 테스트 규칙에 따라 돌리지 않았습니다.

.NET 11에서 바뀌었던 동작([.NET 11 이관 안내](dotnet-11.md) 3.2절: BackgroundService 예외 시 종료 코드, double → decimal 정확한 반올림 등)은 모두 .NET 10 동작으로 돌아갑니다. `fw-v1.8.0` 기준으로 기대값을 바꾼 업무 테스트가 있다면 다시 확인합니다.

## 3. 적용 순서

### 3.1 개발 PC·빌드 서버

1. Visual Studio 2026을 최신으로 업데이트합니다(18.11 이상 권장). .NET SDK 10.0.405가 함께 설치됩니다. VS Code를 쓰면 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)를 따로 설치합니다.
2. 확인: 저장소 폴더에서 `dotnet --version` → `10.0.405` 이상.
3. GitLab Windows 러너에도 SDK 10.0.405 이상을 설치합니다. .NET 11 SDK는 지워도 되고 남겨도 됩니다(`global.json`이 10을 고름).

### 3.2 업무 저장소

```bash
git fetch framework --tags
git checkout develop && git checkout -b chore/framework-fw-v1.9.0
git merge fw-v1.9.0
dotnet build Portal.sln -c Release
dotnet test Portal.sln -c Release --filter "Category!=Integration"
```

- `fw-v1.8.0`을 병합했었다면: 업무 배포 스크립트·CI에 붙인 `DOTNET_ROLL_FORWARD=Major`를 지웁니다. 업무 프로젝트에서 `net11.0`, Microsoft 패키지 `11.0.x`로 바꾼 줄이 있으면 `net10.0`, `10.0.16`으로 맞춥니다. .NET 11에서만 있는 API를 썼다면 빌드 오류로 드러납니다.
- `fw-v1.7.0`에서 바로 오는 경우: SDK가 10.0.114 → 10.0.405로 바뀌므로 개발 PC를 3.1장대로 맞추면 됩니다. CA2026 수정은 테스트 코드라 업무 코드 영향이 없습니다.
- `global.json`, `Directory.Build.props`, `Directory.Packages.props`에서 충돌이 나면 SDK·대상 프레임워크·Microsoft 패키지 줄은 프레임워크 값(`10.0.405`, `net10.0`, `10.0.16`)을 택하고, `<Version>`과 업무 전용 패키지 줄은 업무 저장소 값을 둡니다.

### 3.3 웹 서버 (개발계 먼저, 확인 후 운영계)

1. **ASP.NET Core 10.0.16 Hosting Bundle**(또는 그 뒤 최신 패치)을 설치합니다: [다운로드](https://dotnet.microsoft.com/download/dotnet/10.0) → "Hosting Bundle". 10.0.14가 있던 서버도 보안 패치라 올립니다.
2. .NET 11 Hosting Bundle을 이미 설치했다면 **지우지 않아도 됩니다.** 앱은 빌드 대상(`net10.0`)의 런타임을 쓰고, 최신 번들의 IIS 모듈(ASP.NET Core Module V2)은 .NET 10 앱도 실행합니다. 꼭 지우려면 지운 뒤 10.0.16 번들을 "복구(Repair)"로 다시 실행하고 `iisreset` 합니다(최신 번들을 지우면 IIS 모듈이 함께 지워질 수 있음).
3. `iisreset`, `dotnet --list-runtimes`에 `Microsoft.AspNetCore.App 10.0.16` 확인.
4. `fw-v1.9.0` 기반 빌드를 배포하고 Portal.Worker 서비스를 교체·재시작합니다.
5. 서버 자신에서 `https://localhost/health`를 열어 버전 `1.9.0`, 로그인·메뉴·조회·엑셀·PDF·메일 발송을 확인합니다.

## 4. 나중에 다시 올릴 때

- 다음 LTS는 .NET 12(2027년 11월 예정)입니다. 2028-11-14 전에 옮겨야 합니다.
- 올리기 전에 확인: ① 개발 PC의 Visual Studio가 그 SDK를 지원하는지(위 버전 표), ② SqlPackage가 그 런타임용 빌드를 냈는지(릴리스 노트). 둘 다 되면 `dotnet-11.md`의 절차를 본떠 진행합니다.
