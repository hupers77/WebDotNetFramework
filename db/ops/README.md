# db/ops

운영·개발 DB 작업 스크립트. 운영 DB를 직접 고치지 않고, 이 폴더의 스크립트와 파이프라인으로만 작업합니다(설계서 16·17장).

| 스크립트 | 용도 | 상태 |
|---|---|---|
| `local-setup.ps1` | 개발 PC(Windows) 로컬 DB 생성·배포 | 사용 가능 |
| `precheck-fw-v1.16.0.sql` | fw-v1.16.0 배포 전 점검: 첨부 이름과 확장자가 어긋난 행(0행이어야 배포) | 사용 가능 |
| `local-docker.sh` | 맥/리눅스 docker SQL Server에 `PORTAL_LOCAL` 생성·배포·관리자 생성·실행·통합 테스트 | 사용 가능 |
| 백업·복원(`restore-plan.sql` 등), 마스킹, 파티션 관리 | 설계서 16장 절차 | 이후 단계에서 추가 |

배포 옵션은 `db/Portal.Database/Portal.Database.publish.xml` 하나를 모든 환경에서 같이 씁니다.
로그 파티션 경계는 배치가 매월 추가하므로, 배포가 로그 테이블을 재구성하지 않도록 파티션·인덱스 옵션 비교를 끕니다.
