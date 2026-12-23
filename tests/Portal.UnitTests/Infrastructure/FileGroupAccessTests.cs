using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Portal.Data;
using Portal.Infrastructure;
using Portal.Infrastructure.Files;
using Portal.Testing;

namespace Portal.UnitTests.Infrastructure;

/// <summary>업무 기록 첨부의 기록 단위 권한: 프로그램별 정책(<see cref="IFileGroupAccessPolicy"/>)과 정책이 없을 때의 설정.</summary>
public sealed class FileGroupAccessTests
{
    private const string Program = "GAT_CARRY_REQ";
    private const string PolicySp = "GAT.USP_CARRY_REQ_FILE_ACCESS_GET";
    private const long GroupId = 900;

    private readonly FakeSpExecutor _sp = new();
    private readonly FakePortalConfig _config = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private void Group(string ruleCd, string viewYn = "Y", string programId = Program) =>
        _sp.Returns("FW.USP_FILE_GROUP_ACCESS_GET", _ => new FileGroupAccessDto { FileGroupId = GroupId, ProgramId = programId, RuleCd = ruleCd, OwnerYn = "N", ViewYn = viewYn });

    private async Task<string?> ViewAsync(bool manager, params IFileGroupAccessPolicy[] policies)
    {
        var service = new FileService(_sp, new MemoryFileStorage(), _config, TimeProvider.System, NullLogger<FileService>.Instance, policies);
        return (await service.GetAccessAsync(GroupId, manager, Ct))?.ViewYn;
    }

    [Theory]
    [InlineData(true, "Y")]
    [InlineData(false, "N")]
    public async Task 업무기록_정책이_판단한다(bool allowed, string expected)
    {
        Group(FileGroupRules.Record);
        var policy = new StubPolicy(Program, _ => allowed);

        Assert.Equal(expected, await ViewAsync(manager: true, policy));
        Assert.Equal(new FileGroupAccessRequest(GroupId, Program, Manager: true), policy.LastRequest);
    }

    [Fact]
    public async Task 업무기록_정책이_여럿이면_모두_허용해야_한다()
    {
        Group(FileGroupRules.Record);

        Assert.Equal("N", await ViewAsync(false, new StubPolicy(Program, _ => true), new StubPolicy(Program, _ => false)));
    }

    [Fact]
    public async Task 업무기록_정책이_실패하면_거부한다()
    {
        Group(FileGroupRules.Record);

        Assert.Equal("N", await ViewAsync(false, new StubPolicy(Program, _ => throw new InvalidOperationException("DB 오류"))));
    }

    [Theory]
    [InlineData("N", "Y")]
    [InlineData("Y", "N")]
    public async Task 업무기록_정책없는프로그램은_설정을_따른다(string strict, string expected)
    {
        Group(FileGroupRules.Record);
        _config.Set("FILE.RECORD_VIEW_STRICT", strict);

        Assert.Equal(expected, await ViewAsync(false, new StubPolicy("GAT_OTHER", _ => false)));
    }

    [Theory]
    [InlineData(FileGroupRules.Temp)]
    [InlineData(FileGroupRules.Post)]
    public async Task 게시글과_임시묶음은_SP판단을_그대로_쓰고_정책을_부르지_않는다(string ruleCd)
    {
        _config.Set("FILE.RECORD_VIEW_STRICT", "Y");
        var policy = new StubPolicy(Program, _ => false);

        Group(ruleCd);
        Assert.Equal("Y", await ViewAsync(false, policy));
        Group(ruleCd, viewYn: "N");
        Assert.Equal("N", await ViewAsync(false, policy));
        Assert.Null(policy.LastRequest);
    }

    [Fact]
    public async Task 묶음종류를_모르면_거부한다()
    {
        Group("");

        Assert.Equal("N", await ViewAsync(false));
    }

    [Theory]
    [InlineData("Y", "Y")]
    [InlineData("N", "N")]
    [InlineData(null, "N")] // 0행
    public async Task SP정책등록_업무SP에_묶음과_관리자여부를_넘기고_0행이면_거부한다(string? viewYn, string expected)
    {
        Group(FileGroupRules.Record, programId: "gat_carry_req");
        _sp.Returns(PolicySp, viewYn is null ? null : new SpFileGroupAccessPolicy.ViewRow { ViewYn = viewYn });
        var services = new ServiceCollection().AddSingleton<ISpExecutor>(_sp).AddFileGroupAccessSp(Program, PolicySp);
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        Assert.Equal(expected, await ViewAsync(true, [.. scope.ServiceProvider.GetServices<IFileGroupAccessPolicy>()]));
        var call = _sp.LastCall(PolicySp);
        Assert.Equal((GroupId, "Y"), ((long)call.Parameters["P_FILE_GROUP_ID"]!, (string)call.Parameters["P_MANAGER_YN"]!));
    }

    /// <summary>첨부 추가·삭제: SP가 EDIT_YN을 돌려주면 따르고, 열이 없으면(예전 SP) 볼 수 있는 대로 (V-15).</summary>
    [Theory]
    [InlineData("Y", "Y", "Y")]
    [InlineData("Y", "N", "N")]
    [InlineData("Y", null, "Y")]
    [InlineData("N", "Y", "N")]
    public async Task 수정할수없는상태의기록은_첨부를바꿀수없다(string viewYn, string? editYn, string expected)
    {
        Group(FileGroupRules.Record);
        _sp.Returns(PolicySp, new SpFileGroupAccessPolicy.ViewRow { ViewYn = viewYn, EditYn = editYn });
        var service = new FileService(_sp, new MemoryFileStorage(), _config, TimeProvider.System, NullLogger<FileService>.Instance, [new SpFileGroupAccessPolicy(_sp, Program, PolicySp)]);

        var access = await service.GetEditAccessAsync(GroupId, manager: true, Ct);

        Assert.Equal((viewYn, expected), (access!.ViewYn, access.EditYn));
        Assert.Equal("N", (await service.GetAccessAsync(GroupId, manager: true, Ct))!.EditYn); // 조회만 물으면 수정은 답하지 않는다
    }

    private sealed class StubPolicy(string target, Func<FileGroupAccessRequest, bool> decide) : IFileGroupAccessPolicy
    {
        public FileGroupAccessRequest? LastRequest { get; private set; }

        public bool CanHandle(string programId) => programId == target;

        public Task<bool> CanViewAsync(FileGroupAccessRequest request, CancellationToken cancellationToken = default)
        {
            LastRequest = request;
            return Task.FromResult(decide(request));
        }
    }
}
