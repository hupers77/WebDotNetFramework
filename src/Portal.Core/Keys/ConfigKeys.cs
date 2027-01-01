namespace Portal.Core.Keys;

/// <summary>
/// <c>FW.TB_CONFIG</c> 설정 키. 코드에서는 이 상수로만 설정을 읽고, 기본값은 초기 데이터 스크립트(<c>db/seed</c>)에 둔다.
/// 키를 추가하면 초기 데이터 정의서 6장과 시드 스크립트도 같은 변경에서 고친다.
/// </summary>
public static class ConfigKeys
{
    /// <summary>인증 모드: FORM / AD / BOTH.</summary>
    public const string AuthMode = "AUTH.MODE";

    /// <summary>AD 로그인 시 포털 계정 자동 생성.</summary>
    public const string AuthAdAutoProvision = "AUTH.AD_AUTO_PROVISION";

    /// <summary>협력사 2단계 인증.</summary>
    public const string AuthPartnerMfa = "AUTH.PARTNER_MFA";

    /// <summary>AD(외부 검증기)로 로그인한 사용자의 2단계 인증 (관리자 역할은 <c>AUTH.ADMIN_MFA</c>가 따로 적용).</summary>
    public const string AuthAdMfa = "AUTH.AD_MFA";

    /// <summary>SSO(<c>IExternalSignIn</c>)로 로그인한 사용자의 2단계 인증 (관리자 역할은 <c>AUTH.ADMIN_MFA</c>가 따로 적용). N일 때만 끈다.</summary>
    public const string AuthSsoMfa = "AUTH.SSO_MFA";

    /// <summary>ID/PW 로그인 범위: <c>ALL</c>(기본) 또는 <c>SYSTEM_ONLY</c>(<c>AUTH.SYSTEM_LOGIN_IDS</c>의 계정만, 나머지는 SSO).</summary>
    public const string AuthFormLogin = "AUTH.FORM_LOGIN";

    /// <summary>협력사 전용 로그인 화면 사용. N일 때만 끈다.</summary>
    public const string AuthPartnerLogin = "AUTH.PARTNER_LOGIN";

    /// <summary>협력사 가입 신청 사용. N일 때만 끈다.</summary>
    public const string PartnerJoinEnabled = "PARTNER.JOIN_ENABLED";

    /// <summary>관리자 역할 2단계 인증.</summary>
    public const string AuthAdminMfa = "AUTH.ADMIN_MFA";

    /// <summary>화면 로그인을 허용하는 시스템 유형(<c>USER_TYPE_CD = SYSTEM</c>) 계정 ID 목록 (쉼표로 구분, 기본 <c>sysadmin</c>). 비우면 모두 거부.</summary>
    public const string AuthSystemLoginIds = "AUTH.SYSTEM_LOGIN_IDS";

    /// <summary>협력사가 2단계 인증을 이메일 인증번호로도 할 수 있게 한다.</summary>
    public const string AuthPartnerEmailOtp = "AUTH.PARTNER_EMAIL_OTP";

    /// <summary>관리자 역할이 2단계 인증을 이메일 인증번호로도 할 수 있게 한다.</summary>
    public const string AuthAdminEmailOtp = "AUTH.ADMIN_EMAIL_OTP";

    /// <summary>인증 앱을 처음 등록할 때 이메일 인증번호로 본인을 먼저 확인할지 (이메일이 있고 <see cref="MailEnabled"/>가 Y일 때만).</summary>
    public const string AuthMfaEnrollEmail = "AUTH.MFA_ENROLL_EMAIL";

    /// <summary>IP당 분당 로그인 시도 한도.</summary>
    public const string AuthLoginRatePerMin = "AUTH.LOGIN_RATE_PER_MIN";

    /// <summary>3종류 조합 최소 길이.</summary>
    public const string PwdMinLen3types = "PWD.MIN_LEN_3TYPES";

    /// <summary>2종류 조합 최소 길이.</summary>
    public const string PwdMinLen2types = "PWD.MIN_LEN_2TYPES";

    /// <summary>재사용 금지 이력 수.</summary>
    public const string PwdHistoryCount = "PWD.HISTORY_COUNT";

    /// <summary>비밀번호 변경 주기(일).</summary>
    public const string PwdExpireDays = "PWD.EXPIRE_DAYS";

    /// <summary>비밀번호 만료 사전 안내 (만료 며칠 전, 0 = 안내 안 함).</summary>
    public const string PwdExpireNoticeDays = "PWD.EXPIRE_NOTICE_DAYS";

    /// <summary>실패 잠금 횟수.</summary>
    public const string PwdLockCount = "PWD.LOCK_COUNT";

    /// <summary>잠금 자동 해제 시간(분, 0 = 관리자 해제만).</summary>
    public const string PwdLockMinutes = "PWD.LOCK_MINUTES";

    /// <summary>세션 비활동 만료(분).</summary>
    public const string SessionIdleMinutes = "SESSION.IDLE_MINUTES";

    /// <summary>중복 로그인 정책: KICK_OLD / DENY_NEW / ALLOW.</summary>
    public const string SessionConcurrentPolicy = "SESSION.CONCURRENT_POLICY";

    /// <summary>끝난 세션 행 보관 기간(일). 세션 정리 작업(SP)이 읽는다.</summary>
    public const string SessionKeepDays = "SESSION.KEEP_DAYS";

    /// <summary>세션 확인 때 로그인 브라우저(User-Agent)와 비교(Y/N). 세션 확인 SP가 읽는다.</summary>
    public const string SessionBindUa = "SESSION.BIND_UA";

    /// <summary>세션 확인 때 로그인 IP와 비교(Y/N). 세션 확인 SP가 읽는다.</summary>
    public const string SessionBindIp = "SESSION.BIND_IP";

    /// <summary>세션 토큰 교체 주기(분, 0이면 교체 안 함). 세션 확인 SP가 읽는다.</summary>
    public const string SessionRotateMinutes = "SESSION.ROTATE_MINUTES";

    /// <summary>로그인 후 최대 사용 시간(시간, 0이면 제한 없음). 세션 확인 SP가 읽는다.</summary>
    public const string SessionMaxHours = "SESSION.MAX_HOURS";

    /// <summary>미접속 휴면 전환(일).</summary>
    public const string UserDormantDays = "USER.DORMANT_DAYS";

    /// <summary>휴면 전환 사전 안내 (전환 며칠 전).</summary>
    public const string UserDormantNoticeDays = "USER.DORMANT_NOTICE_DAYS";

    /// <summary>파일 1개 최대 크기(MB).</summary>
    public const string FileMaxSizeMb = "FILE.MAX_SIZE_MB";

    /// <summary>첨부 묶음 하나의 최대 파일 수.</summary>
    public const string FileMaxCount = "FILE.MAX_COUNT";

    /// <summary>사용자 한 명이 하루 동안 둘 수 있는 저장 전·삭제한 첨부 수 (0 = 제한 없음, <c>USP_FILE_SAVE</c>가 확인).</summary>
    public const string FileTempMaxCount = "FILE.TEMP_MAX_COUNT";

    /// <summary>사용자 한 명이 하루 동안 둘 수 있는 저장 전·삭제한 첨부 크기 합(MB, 0 = 제한 없음).</summary>
    public const string FileTempMaxMb = "FILE.TEMP_MAX_MB";

    /// <summary>내려줄 때마다 저장된 SHA-256과 비교할지(Y/N). 다르면 내려주지 않는다.</summary>
    public const string FileVerifyHash = "FILE.VERIFY_HASH";

    /// <summary>기록 단위 권한 정책이 없는 프로그램의 업무 기록 첨부를 거부할지(Y/N). N이면 프로그램 권한과 회사 격리까지만 본다.</summary>
    public const string FileRecordViewStrict = "FILE.RECORD_VIEW_STRICT";

    /// <summary>일반 ZIP 안의 항목 이름(차단 확장자·경로 조작)을 볼지(Y/N).</summary>
    public const string FileZipInspect = "FILE.ZIP_INSPECT";

    /// <summary>ZIP 계열(zip, docx, xlsx, pptx, hwpx) 항목 수 한도.</summary>
    public const string FileZipMaxEntries = "FILE.ZIP_MAX_ENTRIES";

    /// <summary>ZIP 계열을 풀었을 때 크기 합 한도(MB, 항목 머리말에 적힌 값). 압축 폭탄 방지.</summary>
    public const string FileZipMaxUncompressedMb = "FILE.ZIP_MAX_UNCOMPRESSED_MB";

    /// <summary>삭제한 첨부 파일을 저장소에서 지우기까지 기간(일). 첨부 정리 작업(SP)이 읽는다.</summary>
    public const string FileDeletedKeepDays = "FILE.DELETED_KEEP_DAYS";

    /// <summary>멀티 탭 사용.</summary>
    public const string UiTabMode = "UI.TAB_MODE";

    /// <summary>최대 탭 수.</summary>
    public const string UiMaxTabs = "UI.MAX_TABS";

    /// <summary>그리드 기본 행 수.</summary>
    public const string UiPageSize = "UI.PAGE_SIZE";

    /// <summary>기본 언어.</summary>
    public const string UiDefaultLang = "UI.DEFAULT_LANG";

    /// <summary>사이트명.</summary>
    public const string SiteName = "SITE.NAME";

    /// <summary>로고가 없을 때 상단·로그인 화면에 보이는 사이트 표시 글자(3자까지). 비우면 사이트명 첫 글자.</summary>
    public const string SiteMarkText = "SITE.MARK_TEXT";

    /// <summary>상단 사용자 이름 표시 방식: FIRST1 / FIRST2 / LAST2.</summary>
    public const string UiAvatarText = "UI.AVATAR_TEXT";

    /// <summary>브랜드 색상.</summary>
    public const string SiteThemeColor = "SITE.THEME_COLOR";

    /// <summary>포털 주소 (메일 본문의 링크, 예: https://portal.example.com).</summary>
    public const string SiteBaseUrl = "SITE.BASE_URL";

    /// <summary>메일 실제 발송 여부.</summary>
    public const string MailEnabled = "MAIL.ENABLED";

    /// <summary>SMTP 서버.</summary>
    public const string MailSmtpHost = "MAIL.SMTP_HOST";

    /// <summary>SMTP 포트.</summary>
    public const string MailSmtpPort = "MAIL.SMTP_PORT";

    /// <summary>SMTP 계정. 비어 있으면 인증 없이 보낸다(사내 릴레이).</summary>
    public const string MailSmtpUser = "MAIL.SMTP_USER";

    /// <summary>SMTP 암호화(STARTTLS) 사용.</summary>
    public const string MailSmtpSsl = "MAIL.SMTP_SSL";

    /// <summary>SMTP 계정 비밀번호(SECRET).</summary>
    public const string MailSmtpPassword = "MAIL.SMTP_PASSWORD";

    /// <summary>보내는 주소.</summary>
    public const string MailFrom = "MAIL.FROM";

    /// <summary>보내는 사람 표시 이름 (템플릿에 따로 정하지 않았을 때).</summary>
    public const string MailFromName = "MAIL.FROM_NAME";

    /// <summary>메시지의 보내는 사용자 주소를 메일의 보내는 주소로 쓸지 (N이면 MAIL.FROM으로 보내고 그 주소는 회신 주소에 넣는다).</summary>
    public const string MailAllowUserFrom = "MAIL.ALLOW_USER_FROM";

    /// <summary>발송을 마친 메일 대기열 보관 기간(일). 데이터 정리 작업(SP)이 읽는다.</summary>
    public const string MsgKeepDays = "MSG.KEEP_DAYS";

    /// <summary>처리한 가입 신청의 이메일 보관 기간(일). 데이터 정리 작업(SP)이 읽는다.</summary>
    public const string PartnerJoinKeepDays = "PARTNER.JOIN_KEEP_DAYS";

    /// <summary>회사 하나의 처리 대기 가입 신청 최대 건수 (넘으면 신청 거절). SP가 읽는다.</summary>
    public const string PartnerJoinMaxPending = "PARTNER.JOIN_MAX_PENDING";

    /// <summary>협력사 계정 만료 사전 안내 (기한 며칠 전, 0 = 안내 안 함).</summary>
    public const string PartnerExpireNoticeDays = "PARTNER.EXPIRE_NOTICE_DAYS";

    /// <summary>배치 작업 실행 이력 보관 기간(일). 데이터 정리 작업(SP)이 읽는다.</summary>
    public const string JobHistKeepDays = "JOB.HIST_KEEP_DAYS";

    /// <summary>접속기록·감사 로그 보관 기간(년).</summary>
    public const string LogRetentionYears = "LOG.RETENTION_YEARS";

    /// <summary>오류 로그 보관 기간(일).</summary>
    public const string LogErrorRetentionDays = "LOG.ERROR_RETENTION_DAYS";

    /// <summary>느린 SP 기준(ms).</summary>
    public const string LogSlowSpMs = "LOG.SLOW_SP_MS";

    /// <summary>SP 명령 타임아웃(초, 재시작 필요).</summary>
    public const string SpCommandTimeoutSec = "SP.COMMAND_TIMEOUT_SEC";

    /// <summary>동시 PDF 변환 수(재시작 필요).</summary>
    public const string PdfMaxConcurrency = "PDF.MAX_CONCURRENCY";

    /// <summary>Edge 실행 파일 경로.</summary>
    public const string PdfEdgePath = "PDF.EDGE_PATH";

    /// <summary>외부 API 토큰 유효 시간(분).</summary>
    public const string ApiTokenMinutes = "API.TOKEN_MINUTES";

    /// <summary>API 클라이언트 기본 호출 한도.</summary>
    public const string ApiDefaultRatePerMin = "API.DEFAULT_RATE_PER_MIN";

    /// <summary>AD 마스터 뷰 이름(조직·사용자 동기화 원본).</summary>
    public const string AdSyncView = "AD.SYNC_VIEW";

    /// <summary>LDAP 조회 모듈 사용 여부.</summary>
    public const string LdapEnabled = "LDAP.ENABLED";

    /// <summary>LDAP 서버 주소.</summary>
    public const string LdapHost = "LDAP.HOST";

    /// <summary>LDAP 포트 (LDAPS 636, 일반 389).</summary>
    public const string LdapPort = "LDAP.PORT";

    /// <summary>LDAPS(SSL) 사용 여부.</summary>
    public const string LdapUseSsl = "LDAP.USE_SSL";

    /// <summary>검색 시작 위치(Base DN).</summary>
    public const string LdapBaseDn = "LDAP.BASE_DN";

    /// <summary>조회용 계정(Bind DN 또는 UPN). 비우면 익명 조회.</summary>
    public const string LdapBindDn = "LDAP.BIND_DN";

    /// <summary>조회용 계정 비밀번호(비밀값).</summary>
    public const string LdapBindPassword = "LDAP.BIND_PASSWORD";

    /// <summary>계정 한 명을 찾는 필터({0} 자리에 계정).</summary>
    public const string LdapUserFilter = "LDAP.USER_FILTER";

    /// <summary>사용자 검색 필터({0} 자리에 검색어).</summary>
    public const string LdapUserSearchFilter = "LDAP.USER_SEARCH_FILTER";

    /// <summary>LDAP 응답 제한 시간(초).</summary>
    public const string LdapTimeoutSec = "LDAP.TIMEOUT_SEC";

    /// <summary>전자결재 연동 구현 이름(재시작 필요).</summary>
    public const string ApprovalGateway = "APPROVAL.GATEWAY";

    /// <summary>전자결재 화면 주소({DOC_ID} 자리에 결재 문서 번호).</summary>
    public const string ApprovalViewUrl = "APPROVAL.VIEW_URL";

    /// <summary>알림 확인 주기(초).</summary>
    public const string NotifyPollSeconds = "NOTIFY.POLL_SECONDS";

    /// <summary>포털 알림 보관 기간(일). 지나면 정리 작업이 지운다.</summary>
    public const string NotifyKeepDays = "NOTIFY.KEEP_DAYS";

    /// <summary>업무 개인정보 기본 보관 기간(일, 0 = 파기 안 함). 업무 파기 작업이 <c>FW.UFN_PII_PURGE_BEFORE</c>로 읽는다.</summary>
    public const string PiiRetentionDays = "PII.RETENTION_DAYS";

    /// <summary>점검 모드: Y면 관리자만 접속.</summary>
    public const string SysMaintenanceMode = "SYS.MAINTENANCE_MODE";
}
