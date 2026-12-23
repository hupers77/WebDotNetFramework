namespace Portal.Infrastructure.Files;

/// <summary>첨부 묶음 (<c>FW.USP_FILE_GET_LIST</c> 결과셋 1).</summary>
public sealed class FileGroupDto
{
    /// <summary>묶음 ID. 업무 데이터에 이 값을 저장한다.</summary>
    public long FileGroupId { get; set; }

    /// <summary>권한 기준 프로그램.</summary>
    public string ProgramId { get; set; } = "";

    /// <summary>올린 사용자의 회사.</summary>
    public string CompanyCd { get; set; } = "";

    /// <summary>Y면 다른 회사 사용자도 받을 수 있다.</summary>
    public string ShareYn { get; set; } = "N";

    /// <summary>업무 저장으로 확정됐는지 (N이면 임시).</summary>
    public string ConfirmYn { get; set; } = "N";
}

/// <summary>첨부 파일 한 건 (<c>FW.USP_FILE_GET_LIST</c> 결과셋 2). 저장 경로와 올린 사람 ID(익명 게시판)는 내보내지 않는다.</summary>
public sealed class FileItemDto
{
    /// <summary>파일 ID (다운로드·삭제에 쓴다).</summary>
    public long FileId { get; set; }

    /// <summary>원래 파일 이름.</summary>
    public string OrgFileNm { get; set; } = "";

    /// <summary>확장자 (소문자, 점 없이).</summary>
    public string FileExt { get; set; } = "";

    /// <summary>크기(바이트).</summary>
    public long FileSize { get; set; }

    /// <summary>정렬 순서.</summary>
    public int SortNo { get; set; }

    /// <summary>다운로드 횟수.</summary>
    public int DownCnt { get; set; }

    /// <summary>올린 일시 (UTC).</summary>
    public DateTime RegDt
    {
        get;
        set => field = DateTime.SpecifyKind(value, DateTimeKind.Utc);
    }
}

/// <summary>첨부 목록.</summary>
/// <param name="Group">묶음 정보.</param>
/// <param name="Files">삭제되지 않은 파일.</param>
public sealed record FileListResult(FileGroupDto Group, IReadOnlyList<FileItemDto> Files);

/// <summary>첨부 파일 한 건의 저장 정보 (<c>FW.USP_FILE_GET</c>). 저장 경로가 있으므로 화면 응답으로 내보내지 않는다.</summary>
public sealed class StoredFileDto
{
    /// <summary>파일 ID.</summary>
    public long FileId { get; set; }

    /// <summary>묶음 ID.</summary>
    public long FileGroupId { get; set; }

    /// <summary>권한 기준 프로그램.</summary>
    public string ProgramId { get; set; } = "";

    /// <summary>묶음 회사.</summary>
    public string CompanyCd { get; set; } = "";

    /// <summary>공유 여부.</summary>
    public string ShareYn { get; set; } = "N";

    /// <summary>원래 파일 이름.</summary>
    public string OrgFileNm { get; set; } = "";

    /// <summary>확장자.</summary>
    public string FileExt { get; set; } = "";

    /// <summary>크기(바이트).</summary>
    public long FileSize { get; set; }

    /// <summary>저장소 상대 경로.</summary>
    public string StoredPath { get; set; } = "";

    /// <summary>SHA-256.</summary>
    public string ContentHash { get; set; } = "";

    /// <summary>올린 사용자.</summary>
    public string RegId { get; set; } = "";
}

/// <summary>
/// 첨부 묶음의 기록 단위 권한 (<c>FW.USP_FILE_GROUP_ACCESS_GET</c>). 프로그램 권한을 확인한 뒤에 본다:
/// 게시글 묶음은 글을 볼 수 있어야 하고, 임시 묶음은 올린 사람만 보며, 남의 묶음을 바꾸려면 UPDATE 권한이 있어야 한다.
/// 업무 기록 묶음(<see cref="FileGroupRules.Record"/>)은 <see cref="IFileGroupAccessPolicy"/>가 이어서 판단한다.
/// </summary>
public sealed class FileGroupAccessDto
{
    /// <summary>묶음 ID.</summary>
    public long FileGroupId { get; set; }

    /// <summary>묶음 프로그램.</summary>
    public string ProgramId { get; set; } = "";

    /// <summary>묶음 종류 (<see cref="FileGroupRules"/>).</summary>
    public string RuleCd { get; set; } = "";

    /// <summary>Y면 묶음을 만든 사람.</summary>
    public string OwnerYn { get; set; } = "N";

    /// <summary>Y면 볼 수 있다.</summary>
    public string ViewYn { get; set; } = "N";

    /// <summary>Y면 기록의 상태가 첨부 추가·삭제를 허용한다. <see cref="FileService.GetEditAccessAsync"/>만 채운다(프로그램 권한과 소유자 확인은 따로 한다).</summary>
    public string EditYn { get; set; } = "N";
}

/// <summary>첨부 묶음에 적용하는 기록 규칙 (<c>FW.USP_FILE_GROUP_ACCESS_GET</c>의 <c>RULE_CD</c>).</summary>
public static class FileGroupRules
{
    /// <summary>확정 전 임시 묶음: 올린 사람만.</summary>
    public const string Temp = "TEMP";

    /// <summary>게시글의 첨부·본문 사진: 글 보기 규칙.</summary>
    public const string Post = "POST";

    /// <summary>업무 기록 첨부: 업무 저장소가 등록한 정책.</summary>
    public const string Record = "RECORD";
}

/// <summary>업로드 결과 (<c>FW.USP_FILE_SAVE</c>).</summary>
public sealed class FileUploadResult
{
    /// <summary>묶음 ID. 새 묶음이면 새로 만든 값이다.</summary>
    public long FileGroupId { get; set; }

    /// <summary>등록된 파일 ID.</summary>
    public long FileId { get; set; }
}

/// <summary>첨부 오류 메시지 키.</summary>
public static class FileMessageKeys
{
    /// <summary>허용되지 않는 파일 형식입니다.</summary>
    public const string ExtDenied = "MSG.FILE_EXT_DENIED";

    /// <summary>파일 크기는 {0}MB 이하여야 합니다.</summary>
    public const string TooLarge = "MSG.FILE_TOO_LARGE";

    /// <summary>첨부할 수 있는 파일 수를 넘었습니다.</summary>
    public const string CountExceeded = "MSG.FILE_COUNT_EXCEEDED";

    /// <summary>파일 내용이 확장자와 맞지 않습니다.</summary>
    public const string ContentMismatch = "MSG.FILE_CONTENT_MISMATCH";

    /// <summary>빈 파일은 올릴 수 없습니다.</summary>
    public const string Empty = "MSG.FILE_EMPTY";

    /// <summary>저장하지 않은 첨부가 사용자별 한도를 넘었습니다.</summary>
    public const string TempExceeded = "MSG.FILE_TEMP_EXCEEDED";

    /// <summary>수정할 수 없는 상태의 기록이라 첨부를 바꿀 수 없습니다.</summary>
    public const string RecordLocked = "MSG.FILE_RECORD_LOCKED";

    /// <summary>저장된 파일이 올릴 때와 달라(SHA-256 불일치) 내려줄 수 없습니다.</summary>
    public const string IntegrityFailed = "MSG.FILE_INTEGRITY";
}
