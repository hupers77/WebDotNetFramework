using Portal.Data;

namespace Portal.Infrastructure.Files;

/// <summary>
/// 업무 기록에 붙은 확정 첨부 묶음의 "그 기록을 볼 수 있는 사람만" 규칙 (fw-v1.17.0).
/// 공통 첨부 API는 업무 Controller를 거치지 않으므로, 업무 저장소가 묶음 프로그램마다 이 정책을 등록해 기록 단위 권한을 이어 준다.
/// 대부분은 SP 하나로 충분하다: <c>AddFileGroupAccessSp(프로그램 ID, SP 이름)</c>.
/// </summary>
/// <remarks>
/// 프로그램 권한과 회사 격리를 통과한 뒤에만 불리고, 게시글 묶음과 확정 전 임시 묶음에는 불리지 않는다(프레임워크가 판단).
/// 한 프로그램에 정책이 여럿이면 모두 허용해야 볼 수 있다. 예외가 나면 볼 수 없는 것으로 처리한다.
/// </remarks>
public interface IFileGroupAccessPolicy
{
    /// <summary>이 정책이 맡는 묶음 프로그램인지.</summary>
    bool CanHandle(string programId);

    /// <summary>현재 사용자가 묶음이 붙은 업무 기록을 볼 수 있는지. 기록을 찾지 못하면 false를 돌려준다.</summary>
    Task<bool> CanViewAsync(FileGroupAccessRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// 지금 이 기록의 첨부를 더하거나 지울 수 있는지 (fw-v1.19.0). 결재가 끝난 문서처럼 바꾸면 안 되는 상태면 false.
    /// 볼 수 있을 때만 불린다. 구현하지 않으면 볼 수 있는 사람은 예전처럼 프로그램 권한과 소유자 규칙만 따른다.
    /// </summary>
    Task<bool> CanEditAsync(FileGroupAccessRequest request, CancellationToken cancellationToken = default) => Task.FromResult(true);
}

/// <summary>기록 단위 권한을 물을 첨부 묶음. 사용자는 SP 공통 파라미터(<c>@P_USER_ID</c>)로 전달된다.</summary>
/// <param name="FileGroupId">묶음 ID (업무 행의 <c>FILE_GROUP_ID</c>).</param>
/// <param name="ProgramId">묶음 프로그램.</param>
/// <param name="Manager">묶음 프로그램의 UPDATE 권한이 있는지.</param>
public sealed record FileGroupAccessRequest(long FileGroupId, string ProgramId, bool Manager);

/// <summary>
/// 업무 SP로 판단하는 정책. SP는 <c>@P_FILE_GROUP_ID BIGINT</c>, <c>@P_MANAGER_YN CHAR(1)</c>과 공통 파라미터를 받아
/// <c>VIEW_YN</c> 한 행을 돌려준다. <c>Y</c>일 때만 볼 수 있고, 0행이면 볼 수 없다.
/// <c>EDIT_YN</c>도 돌려주면 <c>Y</c>일 때만 첨부를 더하거나 지울 수 있다. 이 열이 없는 SP(fw-v1.18.0까지의 형식)는 볼 수 있으면 허용한다.
/// </summary>
internal sealed class SpFileGroupAccessPolicy(ISpExecutor sp, string targetProgramId, string spName) : IFileGroupAccessPolicy
{
    public bool CanHandle(string programId) => string.Equals(targetProgramId, programId, StringComparison.OrdinalIgnoreCase);

    public async Task<bool> CanViewAsync(FileGroupAccessRequest request, CancellationToken cancellationToken = default) =>
        await GetAsync(request, cancellationToken) is { ViewYn: "Y" };

    public async Task<bool> CanEditAsync(FileGroupAccessRequest request, CancellationToken cancellationToken = default) =>
        await GetAsync(request, cancellationToken) is { ViewYn: "Y", EditYn: null or "Y" };

    private Task<ViewRow?> GetAsync(FileGroupAccessRequest request, CancellationToken cancellationToken) =>
        sp.QuerySingleAsync<ViewRow>(spName, new { P_FILE_GROUP_ID = request.FileGroupId, P_MANAGER_YN = request.Manager ? "Y" : "N" }, cancellationToken);

    /// <summary>업무 SP 결과 한 행.</summary>
    internal sealed class ViewRow
    {
        public string ViewYn { get; set; } = "N";

        public string? EditYn { get; set; }
    }
}
