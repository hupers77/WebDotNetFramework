-- 초기 데이터 (초기 데이터 정의서 6장). 없는 행만 추가하고, 운영자가 화면에서 바꾼 값은 덮어쓰지 않는다.
-- 여러 번 실행해도 결과가 같다. 이 파일을 바꾸면 docs/initial-data.md도 같은 변경에서 고친다.

-- SECRET 형식과 '(입력)' 항목은 값 없이 만들고, 설치 후 설정 관리 화면에서 입력한다.

-- 설정 키와 기본값
MERGE [FW].[TB_CONFIG] AS T
USING (VALUES
  (N'AUTH.MODE', N'BOTH', N'STRING', N'N', N'AUTH', N'FORM / AD / BOTH', N'N'),
  (N'AUTH.AD_AUTO_PROVISION', N'Y', N'BOOL', N'N', N'AUTH', N'AD 로그인 시 포털 계정 자동 생성', N'N'),
  (N'AUTH.PARTNER_MFA', N'Y', N'BOOL', N'N', N'AUTH', N'협력사 2단계 인증', N'N'),
  (N'AUTH.ADMIN_MFA', N'Y', N'BOOL', N'N', N'AUTH', N'관리자 역할 2단계 인증', N'N'),
  (N'AUTH.SYSTEM_LOGIN_IDS', N'sysadmin', N'STRING', N'N', N'AUTH', N'화면 로그인을 허용하는 시스템 유형 계정 ID (쉼표로 구분, 비우면 모두 거부)', N'N'),
  (N'AUTH.AD_MFA', N'Y', N'BOOL', N'N', N'AUTH', N'AD(외부 검증기) 로그인의 2단계 인증. Y: 사용, N: 생략. 관리자는 AUTH.ADMIN_MFA가 Y면 N이어도 사용', N'N'),
  (N'AUTH.SSO_MFA', N'Y', N'BOOL', N'N', N'AUTH', N'SSO 로그인 후 포털 2단계 인증. Y: 사용, N: 생략(Entra ID 등에서 이미 강제할 때만). 관리자는 AUTH.ADMIN_MFA가 Y면 N이어도 사용', N'N'),
  (N'AUTH.FORM_LOGIN', N'ALL', N'STRING', N'N', N'AUTH', N'ID/PW 로그인 범위. ALL: 모두, SYSTEM_ONLY: AUTH.SYSTEM_LOGIN_IDS의 계정만(나머지는 SSO). SYSTEM_ONLY로 바꾸기 전에 SSO 로그인과 비상용 계정 로그인을 먼저 확인', N'N'),
  (N'AUTH.PARTNER_LOGIN', N'Y', N'BOOL', N'N', N'AUTH', N'협력사 전용 로그인 화면 사용. N은 화면만 닫으며 협력사 계정은 일반 로그인 화면으로 들어올 수 있음(완전히 막으려면 AUTH.FORM_LOGIN = SYSTEM_ONLY)', N'N'),
  (N'AUTH.PARTNER_EMAIL_OTP', N'Y', N'BOOL', N'N', N'AUTH', N'협력사 2단계 인증에 이메일 인증번호 허용', N'N'),
  (N'AUTH.ADMIN_EMAIL_OTP', N'N', N'BOOL', N'N', N'AUTH', N'관리자 역할 2단계 인증에 이메일 인증번호 허용', N'N'),
  (N'AUTH.MFA_ENROLL_EMAIL', N'Y', N'BOOL', N'N', N'AUTH', N'인증 앱을 처음 등록할 때 이메일 인증번호로 본인 확인(이메일이 있는 계정이고 MAIL.ENABLED가 Y일 때만)', N'N'),
  (N'AUTH.LOGIN_RATE_PER_MIN', N'10', N'INT', N'N', N'AUTH', N'IP당 분당 로그인 시도 한도(1~100)', N'N'),
  (N'PWD.MIN_LEN_3TYPES', N'8', N'INT', N'N', N'PWD', N'3종류 조합 최소 길이(8 이상)', N'N'),
  (N'PWD.MIN_LEN_2TYPES', N'10', N'INT', N'N', N'PWD', N'2종류 조합 최소 길이(10 이상)', N'N'),
  (N'PWD.HISTORY_COUNT', N'3', N'INT', N'N', N'PWD', N'재사용 금지 이력 수', N'N'),
  (N'PWD.EXPIRE_DAYS', N'90', N'INT', N'N', N'PWD', N'변경 주기(일)', N'N'),
  (N'PWD.EXPIRE_NOTICE_DAYS', N'7', N'INT', N'N', N'PWD', N'비밀번호 만료 사전 안내(만료 며칠 전, 0 = 안내 안 함)', N'N'),
  (N'PWD.LOCK_COUNT', N'5', N'INT', N'N', N'PWD', N'실패 잠금 횟수(1~10)', N'N'),
  (N'PWD.LOCK_MINUTES', N'30', N'INT', N'N', N'PWD', N'자동 해제 시간(분, 0 = 관리자 해제만)', N'N'),
  (N'SESSION.IDLE_MINUTES', N'30', N'INT', N'N', N'SESSION', N'비활동 만료(분, 1~240)', N'N'),
  (N'SESSION.CONCURRENT_POLICY', N'KICK_OLD', N'STRING', N'N', N'SESSION', N'KICK_OLD / DENY_NEW / ALLOW', N'N'),
  (N'SESSION.KEEP_DAYS', N'30', N'INT', N'N', N'SESSION', N'끝난 세션 행 보관 기간(일, 로그인 기록은 별도 10년)', N'N'),
  (N'SESSION.BIND_UA', N'Y', N'BOOL', N'N', N'SESSION', N'세션을 로그인한 브라우저(User-Agent)에 묶기(Y면 다른 브라우저에서 온 같은 쿠키는 세션 종료)', N'N'),
  (N'SESSION.BIND_IP', N'Y', N'BOOL', N'N', N'SESSION', N'세션을 로그인한 IP에 묶기(Y면 다른 IP에서 온 같은 쿠키는 세션 종료. 프록시 뒤면 Portal:ForwardedHeaders 설정 필요)', N'N'),
  (N'SESSION.ROTATE_MINUTES', N'15', N'INT', N'N', N'SESSION', N'세션 토큰 교체 주기(분, 0 = 교체 안 함). 교체 직전 토큰은 60초 동안만 인정', N'N'),
  (N'SESSION.MAX_HOURS', N'12', N'INT', N'N', N'SESSION', N'로그인 후 최대 사용 시간(시간, 0 = 제한 없음). 계속 쓰고 있어도 지나면 다시 로그인', N'N'),
  (N'USER.DORMANT_DAYS', N'365', N'INT', N'N', N'USER', N'미접속 휴면 전환(일, 0 = 휴면 전환 안 함)', N'N'),
  (N'USER.DORMANT_NOTICE_DAYS', N'30', N'INT', N'N', N'USER', N'휴면 전환 사전 안내(전환 며칠 전, 안내 후 이 기간이 지나야 전환)', N'N'),
  (N'FILE.MAX_SIZE_MB', N'20', N'INT', N'N', N'FILE', N'파일 1개 최대 크기(MB)', N'N'),
  (N'FILE.MAX_COUNT', N'10', N'INT', N'N', N'FILE', N'첨부 묶음 하나의 최대 파일 수', N'N'),
  (N'FILE.TEMP_MAX_COUNT', N'200', N'INT', N'N', N'FILE', N'사용자 한 명이 하루 동안 둘 수 있는 저장 전·삭제한 첨부 수(0 = 제한 없음)', N'N'),
  (N'FILE.TEMP_MAX_MB', N'1000', N'INT', N'N', N'FILE', N'사용자 한 명이 하루 동안 둘 수 있는 저장 전·삭제한 첨부 크기 합(MB, 0 = 제한 없음)', N'N'),
  (N'FILE.DELETED_KEEP_DAYS', N'30', N'INT', N'N', N'FILE', N'삭제한 첨부 파일을 저장소에서 지우기까지 기간(일)', N'N'),
  (N'FILE.VERIFY_HASH', N'Y', N'BOOL', N'N', N'FILE', N'내려줄 때마다 저장된 SHA-256과 비교(다르면 내려주지 않고 보안 로그)', N'N'),
  (N'FILE.RECORD_VIEW_STRICT', N'N', N'BOOL', N'N', N'FILE', N'기록 단위 권한 정책이 없는 프로그램의 업무 기록 첨부 거부(N이면 프로그램 권한과 회사 격리까지만 확인)', N'N'),
  (N'FILE.ZIP_INSPECT', N'Y', N'BOOL', N'N', N'FILE', N'일반 ZIP 안에 차단 확장자·경로 조작 항목이 있으면 거부', N'N'),
  (N'FILE.ZIP_MAX_ENTRIES', N'10000', N'INT', N'N', N'FILE', N'ZIP 계열(zip, docx, xlsx, pptx, hwpx) 항목 수 한도', N'N'),
  (N'FILE.ZIP_MAX_UNCOMPRESSED_MB', N'1024', N'INT', N'N', N'FILE', N'ZIP 계열을 풀었을 때 크기 합 한도(MB, 압축 폭탄 방지)', N'N'),
  (N'UI.TAB_MODE', N'Y', N'BOOL', N'N', N'UI', N'멀티 탭 사용', N'N'),
  (N'UI.MAX_TABS', N'10', N'INT', N'N', N'UI', N'최대 탭 수', N'N'),
  (N'UI.PAGE_SIZE', N'50', N'INT', N'N', N'UI', N'그리드 기본 행 수', N'N'),
  (N'UI.DEFAULT_LANG', N'ko', N'STRING', N'N', N'UI', N'기본 언어', N'N'),
  (N'UI.AVATAR_TEXT', N'FIRST1', N'STRING', N'N', N'UI', N'상단 사용자 이름 표시. FIRST1: 앞 1자, FIRST2: 앞 2자, LAST2: 뒤 2자(홍길동 → 길동). 두 글자일 때 띄어 쓴 영문 이름은 머리글자(JS)', N'N'),
  (N'SITE.NAME', NULL, N'STRING', N'N', N'SITE', N'사이트명 (다국어 키 SITE.NAME을 우선 사용, 설치 시 입력)', N'N'),
  (N'SITE.MARK_TEXT', NULL, N'STRING', N'N', N'SITE', N'로고가 없을 때 상단·로그인 화면에 보이는 사이트 표시 글자(3자까지, 비우면 사이트명 첫 글자)', N'N'),
  (N'SITE.THEME_COLOR', NULL, N'STRING', N'N', N'SITE', N'브랜드 색상 덮어쓰기 (#RRGGBB, 비우면 디자인 프로필 색. 값이 있으면 프로필 색보다 우선)', N'N'),
  (N'SITE.BASE_URL', NULL, N'STRING', N'N', N'SITE', N'포털 주소 (메일 링크, 설치 시 입력. 예: https://portal.example.com)', N'N'),
  (N'MAIL.ENABLED', N'N', N'BOOL', N'N', N'MAIL', N'실제 발송 여부 (개발계 N)', N'N'),
  (N'MAIL.SMTP_HOST', NULL, N'STRING', N'N', N'MAIL', N'SMTP 서버', N'N'),
  (N'MAIL.SMTP_PORT', N'587', N'INT', N'N', N'MAIL', N'SMTP 포트', N'N'),
  (N'MAIL.SMTP_USER', NULL, N'STRING', N'N', N'MAIL', N'SMTP 계정 (비우면 인증 없이 발송)', N'N'),
  (N'MAIL.SMTP_SSL', N'Y', N'BOOL', N'N', N'MAIL', N'SMTP 암호화(STARTTLS) 사용', N'N'),
  (N'MAIL.SMTP_PASSWORD', NULL, N'SECRET', N'Y', N'MAIL', N'SMTP 계정 비밀번호', N'N'),
  (N'MAIL.FROM', NULL, N'STRING', N'N', N'MAIL', N'보내는 주소', N'N'),
  (N'MAIL.FROM_NAME', NULL, N'STRING', N'N', N'MAIL', N'보내는 사람 표시 이름 (템플릿에 따로 정하지 않았을 때)', N'N'),
  (N'MAIL.ALLOW_USER_FROM', N'N', N'BOOL', N'N', N'MAIL', N'보내는 사용자의 이메일을 보내는 주소로 사용 (메일 서버가 허용해야 함. N이면 MAIL.FROM으로 보내고 그 사용자 주소는 회신 주소)', N'N'),
  (N'MSG.KEEP_DAYS', N'90', N'INT', N'N', N'MSG', N'발송을 마친 메일 대기열 보관 기간(일)', N'N'),
  (N'PARTNER.JOIN_ENABLED', N'Y', N'BOOL', N'N', N'PARTNER', N'협력사 가입 신청 화면 사용. N이면 새 신청을 받지 않음(이미 받은 신청의 승인은 계속 가능)', N'N'),
  (N'PARTNER.JOIN_KEEP_DAYS', N'30', N'INT', N'N', N'PARTNER', N'처리한 가입 신청의 이메일 보관 기간(일)', N'N'),
  (N'PARTNER.JOIN_MAX_PENDING', N'20', N'INT', N'N', N'PARTNER', N'회사 하나의 처리 대기 가입 신청 최대 건수', N'N'),
  (N'PARTNER.EXPIRE_NOTICE_DAYS', N'7', N'INT', N'N', N'PARTNER', N'협력사 계정 만료 사전 안내(기한 며칠 전, 0 = 안내 안 함)', N'N'),
  (N'JOB.HIST_KEEP_DAYS', N'365', N'INT', N'N', N'JOB', N'배치 작업 실행 이력 보관 기간(일)', N'N'),
  (N'LOG.RETENTION_YEARS', N'10', N'INT', N'N', N'LOG', N'접속기록·감사 로그 보관 기간(년, 2 이상)', N'N'),
  (N'LOG.ERROR_RETENTION_DAYS', N'365', N'INT', N'N', N'LOG', N'오류 로그 보관 기간(일)', N'N'),
  (N'PII.RETENTION_DAYS', N'0', N'INT', N'N', N'LOG', N'업무 개인정보 기본 보관 기간(일, 0 = 업무가 정하기 전이라 파기하지 않음)', N'N'),
  (N'LOG.SLOW_SP_MS', N'1000', N'INT', N'N', N'LOG', N'느린 SP 기준(ms)', N'N'),
  (N'SP.COMMAND_TIMEOUT_SEC', N'30', N'INT', N'N', N'SP', N'SP 명령 타임아웃(초)', N'Y'),
  (N'PDF.MAX_CONCURRENCY', N'4', N'INT', N'N', N'PDF', N'동시 PDF 변환 수', N'Y'),
  (N'PDF.EDGE_PATH', N'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe', N'STRING', N'N', N'PDF', N'Edge 실행 파일 경로', N'N'),
  (N'API.TOKEN_MINUTES', N'30', N'INT', N'N', N'API', N'외부 API 토큰 유효 시간(분)', N'N'),
  (N'API.DEFAULT_RATE_PER_MIN', N'600', N'INT', N'N', N'API', N'클라이언트 기본 호출 한도', N'N'),
  (N'AD.SYNC_VIEW', NULL, N'STRING', N'N', N'AD', N'AD 마스터 뷰 이름 (조직·사용자 동기화 원본, 예: 스키마.뷰명)', N'N'),
  (N'LDAP.ENABLED', N'N', N'BOOL', N'N', N'AD', N'LDAP 조회 모듈 사용 (업무 사이트에서 켬)', N'N'),
  (N'LDAP.HOST', NULL, N'STRING', N'N', N'AD', N'LDAP 서버 주소', N'N'),
  (N'LDAP.PORT', N'636', N'INT', N'N', N'AD', N'LDAP 포트 (LDAPS 636, 일반 389)', N'N'),
  (N'LDAP.USE_SSL', N'Y', N'BOOL', N'N', N'AD', N'LDAPS(SSL) 사용', N'N'),
  (N'LDAP.BASE_DN', NULL, N'STRING', N'N', N'AD', N'검색 시작 위치 (예: DC=corp,DC=example,DC=com)', N'N'),
  (N'LDAP.BIND_DN', NULL, N'STRING', N'N', N'AD', N'조회용 계정 (Bind DN 또는 UPN, 비우면 익명 조회)', N'N'),
  (N'LDAP.BIND_PASSWORD', NULL, N'SECRET', N'Y', N'AD', N'조회용 계정 비밀번호', N'N'),
  (N'LDAP.USER_FILTER', N'(&(objectCategory=person)(objectClass=user)(sAMAccountName={0}))', N'STRING', N'N', N'AD', N'계정 한 명을 찾는 필터 ({0}=계정)', N'N'),
  (N'LDAP.USER_SEARCH_FILTER', N'(&(objectCategory=person)(objectClass=user)(|(sAMAccountName={0}*)(displayName=*{0}*)))', N'STRING', N'N', N'AD', N'사용자 검색 필터 ({0}=검색어)', N'N'),
  (N'LDAP.TIMEOUT_SEC', N'15', N'INT', N'N', N'AD', N'LDAP 응답 제한 시간(초)', N'N'),
  (N'APPROVAL.GATEWAY', N'NONE', N'STRING', N'N', N'APPROVAL', N'전자결재 연동 구현 이름 (업무 개발 시 지정)', N'Y'),
  (N'APPROVAL.VIEW_URL', NULL, N'STRING', N'N', N'APPROVAL', N'전자결재 화면 주소 (결재 문서 번호 자리에 {DOC_ID})', N'N'),
  (N'NOTIFY.POLL_SECONDS', N'60', N'INT', N'N', N'NOTIFY', N'알림 확인 주기(초)', N'N'),
  (N'NOTIFY.KEEP_DAYS', N'90', N'INT', N'N', N'NOTIFY', N'포털 알림 보관 기간(일, 읽었는지와 상관없이)', N'N'),
  (N'SYS.MAINTENANCE_MODE', N'N', N'BOOL', N'N', N'SYS', N'Y면 관리자만 접속', N'N')
) AS S ([CONFIG_KEY], [CONFIG_VAL], [VAL_TYPE_CD], [ENC_YN], [CATEGORY_CD], [DESCRIPTION], [RESTART_YN])
   ON T.[CONFIG_KEY] = S.[CONFIG_KEY]
WHEN MATCHED THEN UPDATE SET T.[VAL_TYPE_CD] = S.[VAL_TYPE_CD], T.[ENC_YN] = S.[ENC_YN], T.[CATEGORY_CD] = S.[CATEGORY_CD], T.[DESCRIPTION] = S.[DESCRIPTION], T.[RESTART_YN] = S.[RESTART_YN]
WHEN NOT MATCHED THEN INSERT ([CONFIG_KEY], [CONFIG_VAL], [VAL_TYPE_CD], [ENC_YN], [CATEGORY_CD], [DESCRIPTION], [RESTART_YN]) VALUES (S.[CONFIG_KEY], S.[CONFIG_VAL], S.[VAL_TYPE_CD], S.[ENC_YN], S.[CATEGORY_CD], S.[DESCRIPTION], S.[RESTART_YN]);
GO

-- 쓰지 않기로 한 설정 정리 (AD는 LDAPS가 아니라 AD 마스터 뷰로 동기화한다)
DELETE FROM [FW].[TB_CONFIG] WHERE [CONFIG_KEY] IN (N'AD.LDAP_SERVER', N'AD.BASE_DN', N'AD.BIND_PASSWORD');
GO

-- 브랜드 색은 디자인 프로필(appsettings Portal:Ui:Profile의 tokens.css)이 정한다(fw-v1.6.0).
-- 예전 기본값 그대로인 값은 비워 프로필 색을 가리지 않게 한다. 운영자가 바꾼 값은 그대로 둔다.
UPDATE [FW].[TB_CONFIG] SET [CONFIG_VAL] = NULL WHERE [CONFIG_KEY] = N'SITE.THEME_COLOR' AND [CONFIG_VAL] = N'#1F5FBF';
GO
