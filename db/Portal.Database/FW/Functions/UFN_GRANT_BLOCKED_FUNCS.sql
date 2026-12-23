-- 이 사용자가 다른 사람이나 역할에 줄 수 없는 기능 (fw-v1.18.0). 권한을 주는 모든 저장 SP가 이 함수나 UFN_GRANT_BLOCKED_ROLES로 확인한다.
-- 규칙: 관리 프로그램(ID가 SYS_ 또는 LOG_로 시작)의 기능은 자기가 가진 것만 줄 수 있다. SYS_ADMIN은 제한이 없다(0행).
--       업무 프로그램은 막지 않는다(권한 관리자는 자기가 쓰지 않는 업무 화면의 권한도 나눠 줘야 하므로).
-- 자기 권한의 판단은 PermissionEvaluator와 같다: 역할 허용 또는 사용자 GRANT, 사용자 DENY 우선.
CREATE FUNCTION [FW].[UFN_GRANT_BLOCKED_FUNCS] (@P_USER_ID VARCHAR(30))
RETURNS TABLE
AS
RETURN
  SELECT F.[PROGRAM_ID], F.[FUNC_CD]
    FROM [FW].[TB_PROGRAM_FUNC] F
   WHERE (F.[PROGRAM_ID] LIKE 'SYS[_]%' OR F.[PROGRAM_ID] LIKE 'LOG[_]%')
     AND NOT EXISTS (SELECT 1 FROM [FW].[UFN_USER_ROLES](@P_USER_ID) A WHERE A.[ROLE_ID] = 'SYS_ADMIN')
     AND (NOT (EXISTS (SELECT 1 FROM [FW].[UFN_USER_ROLES](@P_USER_ID) R
                         JOIN [FW].[TB_ROLE_PROGRAM_FUNC] RF ON RF.[ROLE_ID] = R.[ROLE_ID]
                        WHERE RF.[PROGRAM_ID] = F.[PROGRAM_ID] AND RF.[FUNC_CD] = F.[FUNC_CD])
               OR EXISTS (SELECT 1 FROM [FW].[TB_USER_PROGRAM_FUNC] G
                           WHERE G.[USER_ID] = @P_USER_ID AND G.[PROGRAM_ID] = F.[PROGRAM_ID] AND G.[FUNC_CD] = F.[FUNC_CD]
                             AND G.[GRANT_TYPE] = 'GRANT' AND G.[END_DT] >= CAST(GETDATE() AS DATE)))
          OR EXISTS (SELECT 1 FROM [FW].[TB_USER_PROGRAM_FUNC] D
                      WHERE D.[USER_ID] = @P_USER_ID AND D.[PROGRAM_ID] = F.[PROGRAM_ID] AND D.[FUNC_CD] = F.[FUNC_CD]
                        AND D.[GRANT_TYPE] = 'DENY' AND D.[END_DT] >= CAST(GETDATE() AS DATE)));
