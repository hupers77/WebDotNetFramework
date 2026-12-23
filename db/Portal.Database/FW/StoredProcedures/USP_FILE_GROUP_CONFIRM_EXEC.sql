-- 첨부 묶음 확정. 업무 저장 SP가 업무 데이터에 FILE_GROUP_ID를 저장할 때 같은 트랜잭션에서 호출한다.
-- 확정하지 않은 묶음은 임시로 보고 정리 작업이 지운다. 묶음이 없거나 다른 프로그램의 것이면 오류다.
-- 협력사 사용자는 자기 회사 묶음만 확정할 수 있다.
-- 확정 전 임시 묶음은 올린 사람만 확정할 수 있다(fw-v1.19.0). 이미 확정된 묶음은 이 SP가 어느 기록의 것인지 알 수 없으므로
--   @P_RECORD_GROUP_ID에 그 기록이 지금 가진 묶음 ID를 넘긴다(없으면 0). 넘기면 다른 기록의 묶음은 MSG.NOT_FOUND로 거절한다. NULL이면 확인하지 않는다(예전과 같음).
--   @P_SHARE_YN: 'Y'면 다른 회사 사용자도 받을 수 있다(공지 첨부 등). NULL이면 그대로 둔다.
-- 결과: AFFECTED_CNT
CREATE PROCEDURE [FW].[USP_FILE_GROUP_CONFIRM_EXEC]
  @P_FILE_GROUP_ID  BIGINT,
  @P_PROGRAM_ID     VARCHAR(30),
  @P_SHARE_YN       CHAR(1)     = NULL,
  @P_USER_ID        VARCHAR(30),
  @P_LANG_CD        VARCHAR(5),
  @P_CLIENT_IP      VARCHAR(45) = NULL,
  @P_RECORD_GROUP_ID BIGINT     = NULL
AS
BEGIN
  SET NOCOUNT ON;

  IF @P_SHARE_YN IS NOT NULL AND @P_SHARE_YN NOT IN ('Y', 'N')
    THROW 50005, 'MSG.INVALID_INPUT', 1;

  UPDATE G
     SET G.[CONFIRM_YN] = 'Y', G.[SHARE_YN] = ISNULL(@P_SHARE_YN, G.[SHARE_YN]), G.[UPD_ID] = @P_USER_ID, G.[UPD_DT] = SYSUTCDATETIME()
    FROM [FW].[TB_FILE_GROUP] G
    JOIN [FW].[TB_USER] U ON U.[USER_ID] = @P_USER_ID AND U.[USER_STAT_CD] = 'ACTIVE'
   WHERE G.[FILE_GROUP_ID] = @P_FILE_GROUP_ID AND G.[PROGRAM_ID] = @P_PROGRAM_ID
     AND (U.[USER_TYPE_CD] <> 'PARTNER' OR G.[COMPANY_CD] = U.[COMPANY_CD])
     AND ((G.[CONFIRM_YN] = 'N' AND G.[REG_ID] = @P_USER_ID)
          OR (G.[CONFIRM_YN] = 'Y' AND (@P_RECORD_GROUP_ID IS NULL OR @P_RECORD_GROUP_ID = G.[FILE_GROUP_ID])));

  IF @@ROWCOUNT = 0
    THROW 50004, 'MSG.NOT_FOUND', 1;

  SELECT 1 AS [AFFECTED_CNT];
END
