-- fw-v1.16.0 배포 전 점검 (읽기 전용). 결과가 0행이어야 배포한다.
-- TB_FILE에 표 제약 CK_TB_FILE_EXT_MATCH(원래 이름의 확장자 = FILE_EXT)를 새로 건다. 어긋난 행이 있으면 배포가 실패하므로
-- 먼저 이 결과를 보고 업무 담당자와 정한 뒤 고친다(FileService로 올린 파일은 항상 맞는다. 업무 저장소가 직접 넣은 행만 확인).
SELECT [FILE_ID], [FILE_GROUP_ID], [ORG_FILE_NM], [FILE_EXT], [REG_ID], [REG_DT]
  FROM [FW].[TB_FILE]
 WHERE NOT (CHARINDEX('.', REVERSE([ORG_FILE_NM])) > 1
            AND LOWER(RIGHT([ORG_FILE_NM], CHARINDEX('.', REVERSE([ORG_FILE_NM])) - 1)) = [FILE_EXT]);
