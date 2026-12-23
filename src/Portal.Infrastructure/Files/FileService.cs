using System.IO.Compression;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using Portal.Core.Config;
using Portal.Core.Errors;
using Portal.Core.Keys;
using Portal.Data;

namespace Portal.Infrastructure.Files;

/// <summary>
/// 첨부 업로드·다운로드·삭제 (설계서 9장, 개발 표준 가이드 체크리스트 "FileService만 썼다").
/// 확장자 차단, 내용 확인(매직 넘버), 크기 제한, GUID 저장 이름, SHA-256 기록을 여기서 하고,
/// 허용 확장자·개수·회사 격리는 SP가 다시 확인한다. 프로그램 권한은 호출하는 Controller가 확인한다.
/// 업무 기록 첨부의 기록 단위 권한은 업무 저장소가 등록한 <see cref="IFileGroupAccessPolicy"/>에 묻는다.
/// </summary>
public sealed partial class FileService(
    ISpExecutor sp,
    IFileStorage storage,
    IPortalConfig config,
    TimeProvider time,
    ILogger<FileService> logger,
    IEnumerable<IFileGroupAccessPolicy>? accessPolicies = null)
{
    private const long Megabyte = 1024 * 1024;

    /// <summary>파일 1개 최대 크기(MB, <c>FILE.MAX_SIZE_MB</c>).</summary>
    public int MaxSizeMb => config.GetInt(ConfigKeys.FileMaxSizeMb);

    /// <summary>파일 1개 최대 크기(바이트).</summary>
    public long MaxSizeBytes => MaxSizeMb * Megabyte;

    /// <summary>
    /// 파일 하나를 올린다. 묶음 ID가 없으면 새 임시 묶음을 만든다(업무 저장 SP가 <c>USP_FILE_GROUP_CONFIRM_EXEC</c>로 확정).
    /// </summary>
    /// <param name="programId">권한 기준 프로그램.</param>
    /// <param name="fileGroupId">추가할 묶음. 새 묶음이면 null.</param>
    /// <param name="fileName">사용자가 올린 파일 이름 (경로가 붙어 있으면 이름만 쓴다).</param>
    /// <param name="content">내용. 읽기만 한다.</param>
    /// <param name="cancellationToken">취소 토큰.</param>
    public async Task<FileUploadResult> UploadAsync(string programId, long? fileGroupId, string fileName, Stream content, CancellationToken cancellationToken = default)
    {
        var name = CleanName(fileName);
        var ext = ExtensionOf(name);
        if (ext.Length == 0 || FileSignatures.IsBlocked(ext))
        {
            throw new BizException(FileMessageKeys.ExtDenied);
        }

        var maxBytes = MaxSizeBytes;
        var now = time.GetUtcNow();
        var storedPath = $"{now:yyyy}/{now:MM}/{Guid.NewGuid():N}";
        var (size, hash) = await WriteCheckedAsync(storedPath, ext, content, maxBytes, cancellationToken);

        try
        {
            // 내용으로 실제 형식을 판정한다. 확장자에 맞는 형식인지는 USP_FILE_SAVE가 FILE_EXT.ATTR1로 확인한다(DB 단 확인).
            var detected = DetectStored(storedPath);
            if (detected.Rejected || detected.TypeCd is FileTypeDetector.Types.Executable or FileTypeDetector.Types.Markup)
            {
                LogRejected(logger, programId, ext, detected.TypeCd);
                throw new BizException(FileMessageKeys.ContentMismatch);
            }

            return await sp.QuerySingleAsync<FileUploadResult>("FW.USP_FILE_SAVE", new
            {
                P_FILE_GROUP_ID = fileGroupId,
                P_PROGRAM_ID = programId,
                P_ORG_FILE_NM = name,
                P_FILE_EXT = ext,
                P_FILE_SIZE = size,
                P_STORED_PATH = storedPath,
                P_CONTENT_HASH = hash,
                P_DETECTED_TYPE_CD = detected.TypeCd,
            }, cancellationToken) ?? throw new InvalidOperationException("USP_FILE_SAVE가 결과를 돌려주지 않았습니다.");
        }
        catch (BizException ex) when (ex.MessageKey == FileMessageKeys.ContentMismatch)
        {
            LogRejected(logger, programId, ext, "SP");
            DeleteQuietly(storedPath);
            throw;
        }
        catch
        {
            DeleteQuietly(storedPath);
            throw;
        }
    }

    /// <summary>묶음의 파일 목록. 없거나 볼 수 없는 묶음(다른 회사)이면 null.</summary>
    public Task<FileListResult?> GetListAsync(long fileGroupId, CancellationToken cancellationToken = default) =>
        sp.QueryMultipleAsync("FW.USP_FILE_GET_LIST", new { P_FILE_GROUP_ID = fileGroupId }, async r =>
        {
            var group = await r.ReadSingleAsync<FileGroupDto>(cancellationToken);
            var files = await r.ReadAsync<FileItemDto>(cancellationToken);
            return group is null ? null : new FileListResult(group, files);
        }, cancellationToken);

    /// <summary>파일 한 건. 없거나 받을 수 없는 파일(다른 회사)이면 null.</summary>
    public Task<StoredFileDto?> GetAsync(long fileId, CancellationToken cancellationToken = default) =>
        sp.QuerySingleAsync<StoredFileDto>("FW.USP_FILE_GET", new { P_FILE_ID = fileId }, cancellationToken);

    /// <summary>
    /// 묶음의 기록 단위 권한(볼 수 있는지, 만든 사람인지). 없는 묶음이면 null.
    /// 프로그램 권한을 확인한 뒤 부르고, <paramref name="manager"/>에는 묶음 프로그램의 UPDATE 권한 여부를 넘긴다.
    /// 업무 기록 묶음은 등록된 <see cref="IFileGroupAccessPolicy"/>가 판단하고, 정책이 없는 프로그램은 설정 <c>FILE.RECORD_VIEW_STRICT</c>를 따른다
    /// (N: 프로그램 권한과 회사 격리까지만, Y: 거부).
    /// </summary>
    public async Task<FileGroupAccessDto?> GetAccessAsync(long fileGroupId, bool manager, CancellationToken cancellationToken = default)
    {
        var access = await sp.QuerySingleAsync<FileGroupAccessDto>(
            "FW.USP_FILE_GROUP_ACCESS_GET", new { P_FILE_GROUP_ID = fileGroupId, P_MANAGER_YN = manager ? "Y" : "N" }, cancellationToken);
        if (access is { ViewYn: "Y" } && !await CheckRecordAsync(access, manager, (p, r, ct) => p.CanViewAsync(r, ct), cancellationToken))
        {
            access.ViewYn = "N";
        }

        return access;
    }

    /// <summary>
    /// <see cref="GetAccessAsync"/>에 더해 기록이 첨부 추가·삭제를 허용하는 상태인지(<see cref="FileGroupAccessDto.EditYn"/>)까지 묻는다.
    /// 업로드·삭제 전에 부른다.
    /// </summary>
    public async Task<FileGroupAccessDto?> GetEditAccessAsync(long fileGroupId, bool manager, CancellationToken cancellationToken = default)
    {
        var access = await GetAccessAsync(fileGroupId, manager, cancellationToken);
        if (access is { ViewYn: "Y" })
        {
            access.EditYn = await CheckRecordAsync(access, manager, (p, r, ct) => p.CanEditAsync(r, ct), cancellationToken) ? "Y" : "N";
        }

        return access;
    }

    /// <summary>묶음 종류별 기록 규칙. 게시글·임시 묶음은 SP가 이미 판단했고, 종류를 모르면(이전 SP 등) 거부한다.</summary>
    private async Task<bool> CheckRecordAsync(
        FileGroupAccessDto access, bool manager, Func<IFileGroupAccessPolicy, FileGroupAccessRequest, CancellationToken, Task<bool>> check, CancellationToken cancellationToken)
    {
        if (access.RuleCd is FileGroupRules.Temp or FileGroupRules.Post)
        {
            return true;
        }

        if (access.RuleCd != FileGroupRules.Record)
        {
            LogUnknownRule(logger, access.FileGroupId, access.RuleCd);
            return false;
        }

        var policies = accessPolicies?.Where(p => p.CanHandle(access.ProgramId)).ToList() ?? [];
        if (policies.Count == 0)
        {
            return !config.GetBool(ConfigKeys.FileRecordViewStrict);
        }

        var request = new FileGroupAccessRequest(access.FileGroupId, access.ProgramId, manager);
        try
        {
            foreach (var policy in policies)
            {
                if (!await check(policy, request, cancellationToken))
                {
                    return false;
                }
            }

            return true;
        }
#pragma warning disable CA1031 // 업무 정책이 어떤 이유로 실패해도 첨부를 열어 주지 않는다(fail-closed)
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            LogPolicyFailed(logger, ex, access.ProgramId, access.FileGroupId);
            return false;
        }
    }

    /// <summary>
    /// 다운로드 횟수를 올리고 내용을 연다. 호출자가 READ 권한을 확인한 뒤 부른다.
    /// <c>FILE.VERIFY_HASH</c>가 Y면 저장된 SHA-256과 비교해 다르면 <see cref="FileMessageKeys.IntegrityFailed"/>(내려주지 않는다).
    /// </summary>
    public async Task<Stream> OpenDownloadAsync(StoredFileDto file, CancellationToken cancellationToken = default)
    {
        var stream = await OpenVerifiedAsync(file, cancellationToken);
        await sp.ExecuteAsync("FW.USP_FILE_DOWNLOAD_EXEC", new { P_FILE_ID = file.FileId }, cancellationToken);
        return stream;
    }

    /// <summary>
    /// 화면에 바로 보여 줄 내용을 연다(다운로드 횟수를 올리지 않는다). 호출자가 READ 권한과 형식을 확인한 뒤 부른다.
    /// 해시 확인은 <see cref="OpenDownloadAsync"/>와 같다.
    /// </summary>
    public Task<Stream> OpenInlineAsync(StoredFileDto file, CancellationToken cancellationToken = default) => OpenVerifiedAsync(file, cancellationToken);

    /// <summary>화면에 바로 보여 줄 내용을 연다(해시를 확인하지 않는다).</summary>
    [Obsolete("fw-v1.16.0: OpenInlineAsync를 쓴다 (FILE.VERIFY_HASH 해시 확인).")]
    public Stream OpenInline(StoredFileDto file) => storage.OpenRead(file.StoredPath);

    /// <summary>저장소의 내용을 열고, 설정이 켜져 있으면 끝까지 읽어 SHA-256을 확인한 뒤 처음으로 되돌려 준다.</summary>
    private async Task<Stream> OpenVerifiedAsync(StoredFileDto file, CancellationToken cancellationToken)
    {
        var stream = storage.OpenRead(file.StoredPath);
        if (!config.GetBool(ConfigKeys.FileVerifyHash))
        {
            return stream;
        }

        try
        {
            if (!stream.CanSeek)
            {
                var copy = new MemoryStream();
                await stream.CopyToAsync(copy, cancellationToken);
                await stream.DisposeAsync();
                stream = copy;
            }

            stream.Position = 0;
            var actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
            if (!string.Equals(actual, file.ContentHash, StringComparison.OrdinalIgnoreCase))
            {
                LogIntegrityFailed(logger, file.FileId, file.StoredPath);
                throw new BizException(FileMessageKeys.IntegrityFailed);
            }

            stream.Position = 0;
            return stream;
        }
        catch
        {
            await stream.DisposeAsync();
            throw;
        }
    }

    private FileTypeDetector.Result DetectStored(string storedPath)
    {
        var limits = new FileTypeDetector.ZipLimits(
            config.GetInt(ConfigKeys.FileZipMaxEntries),
            config.GetInt(ConfigKeys.FileZipMaxUncompressedMb) * Megabyte,
            config.GetBool(ConfigKeys.FileZipInspect));
        using var stored = storage.OpenRead(storedPath);
        if (stored.CanSeek)
        {
            return FileTypeDetector.Detect(stored, limits);
        }

        using var copy = new MemoryStream();
        stored.CopyTo(copy);
        return FileTypeDetector.Detect(copy, limits);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "첨부 업로드 거부: 내용이 확장자와 맞지 않습니다 (프로그램 {ProgramId}, 확장자 {Ext}, 판정 {DetectedType})")]
    private static partial void LogRejected(ILogger logger, string programId, string ext, string detectedType);

    [LoggerMessage(Level = LogLevel.Error, Message = "첨부 무결성 오류: 저장된 파일의 SHA-256이 기록과 다릅니다 (파일 {FileId}, 경로 {StoredPath})")]
    private static partial void LogIntegrityFailed(ILogger logger, long fileId, string storedPath);

    [LoggerMessage(Level = LogLevel.Error, Message = "첨부 기록 권한 확인 실패로 거부: 업무 정책 오류 (프로그램 {ProgramId}, 묶음 {FileGroupId})")]
    private static partial void LogPolicyFailed(ILogger logger, Exception exception, string programId, long fileGroupId);

    [LoggerMessage(Level = LogLevel.Error, Message = "첨부 기록 권한 확인 실패로 거부: 묶음 종류를 알 수 없습니다. DB를 fw-v1.17.0 이상으로 배포했는지 확인하세요 (묶음 {FileGroupId}, 종류 '{RuleCd}')")]
    private static partial void LogUnknownRule(ILogger logger, long fileGroupId, string ruleCd);

    /// <summary>본문 사진으로 보여 줄 수 있는 확장자의 Content-Type. 사진이 아니면 null (SVG는 스크립트를 담을 수 있어 넣지 않는다).</summary>
    public static string? ImageContentType(string ext) => ext.ToLowerInvariant() switch
    {
        "jpg" or "jpeg" => "image/jpeg",
        "png" => "image/png",
        "gif" => "image/gif",
        _ => null,
    };

    /// <summary>
    /// 묶음의 파일을 ZIP 하나로 묶는다(파일마다 다운로드 횟수를 올린다). 호출자가 READ 권한을 확인한 뒤 부른다.
    /// 임시 파일에 만들고 스트림을 닫으면 지워진다. 같은 이름은 "이름 (2).확장자"로 바꾼다.
    /// </summary>
    public async Task<Stream> OpenZipAsync(FileListResult list, CancellationToken cancellationToken = default)
    {
        var zipPath = Path.Combine(Path.GetTempPath(), "portal-zip-" + Guid.NewGuid().ToString("N"));
        var zip = new FileStream(zipPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, System.IO.FileOptions.DeleteOnClose | System.IO.FileOptions.Asynchronous);
        try
        {
            using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
            {
                var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in list.Files)
                {
                    var file = await GetAsync(item.FileId, cancellationToken) ?? throw new BizException(MessageKeys.NotFound);
                    var entry = archive.CreateEntry(UniqueName(file.OrgFileNm, used), CompressionLevel.Fastest);
                    await using (var source = await OpenVerifiedAsync(file, cancellationToken))
                    await using (var target = entry.Open())
                    {
                        await source.CopyToAsync(target, cancellationToken);
                    }

                    await sp.ExecuteAsync("FW.USP_FILE_DOWNLOAD_EXEC", new { P_FILE_ID = file.FileId }, cancellationToken);
                }
            }

            zip.Position = 0;
            return zip;
        }
        catch
        {
            await zip.DisposeAsync();
            throw;
        }
    }

    /// <summary>삭제 표시. 저장소의 내용은 정리 작업이 지운다(업무 저장 전 취소해도 되돌릴 수 있게).</summary>
    public Task DeleteAsync(long fileId, CancellationToken cancellationToken = default) =>
        sp.ExecuteAsync("FW.USP_FILE_DEL", new { P_FILE_ID = fileId }, cancellationToken);

    /// <summary>내용을 확인하며 저장소에 쓴다. 크기 초과·내용 불일치면 쓴 것을 지우고 업무 오류를 던진다.</summary>
    private async Task<(long Size, string Hash)> WriteCheckedAsync(string storedPath, string ext, Stream content, long maxBytes, CancellationToken cancellationToken)
    {
        var head = new byte[FileSignatures.HeadLength];
        var headLength = await content.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false, cancellationToken);
        if (headLength == 0)
        {
            throw new BizException(FileMessageKeys.Empty);
        }

        if (!FileSignatures.Matches(ext, head.AsSpan(0, headLength)))
        {
            throw new BizException(FileMessageKeys.ContentMismatch);
        }

        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var checking = new CheckingStream(content, head.AsMemory(0, headLength), hasher, maxBytes);
        try
        {
            await storage.WriteAsync(storedPath, checking, cancellationToken);
        }
        catch
        {
            DeleteQuietly(storedPath);
            if (checking.Exceeded)
            {
                throw new BizException(FileMessageKeys.TooLarge, maxBytes / Megabyte);
            }

            throw;
        }

        return (checking.Length, Convert.ToHexStringLower(hasher.GetHashAndReset()));
    }

    private void DeleteQuietly(string storedPath)
    {
        try
        {
            storage.Delete(storedPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 남은 파일은 DB에 없으므로 정리 작업이 지운다
            logger.LogWarning(ex, "업로드 실패 후 저장 파일을 지우지 못했습니다: {StoredPath}", storedPath);
        }
    }

    /// <summary>경로를 떼고 제어 문자를 없앤 파일 이름 (200자까지).</summary>
    internal static string CleanName(string fileName)
    {
        var name = fileName.Replace('\\', '/');
        name = name[(name.LastIndexOf('/') + 1)..];
        name = new string([.. name.Where(c => !char.IsControl(c))]).Trim().TrimEnd('.');
        if (name.Length == 0)
        {
            throw new BizException(MessageKeys.InvalidInput);
        }

        if (name.Length > 200)
        {
            var ext = ExtensionOf(name);
            name = ext.Length is > 0 and < 20 ? name[..(199 - ext.Length)] + "." + ext : name[..200];
        }

        return name;
    }

    /// <summary>ZIP 안에서 겹치지 않는 이름.</summary>
    internal static string UniqueName(string name, HashSet<string> used)
    {
        var candidate = name;
        var ext = ExtensionOf(name);
        var stem = ext.Length == 0 ? name : name[..^(ext.Length + 1)];
        for (var n = 2; !used.Add(candidate); n++)
        {
            candidate = ext.Length == 0 ? $"{stem} ({n})" : $"{stem} ({n}).{ext}";
        }

        return candidate;
    }

    /// <summary>소문자 확장자 (점 없이). 없으면 빈 문자열.</summary>
    internal static string ExtensionOf(string name)
    {
        var dot = name.LastIndexOf('.');
        return dot <= 0 || dot == name.Length - 1 ? "" : name[(dot + 1)..].ToLowerInvariant();
    }

    /// <summary>이미 읽은 앞부분을 먼저 내보내고, 읽는 동안 해시와 크기를 잰다. 한도를 넘으면 읽기를 멈춘다.</summary>
    private sealed class CheckingStream(Stream inner, ReadOnlyMemory<byte> head, IncrementalHash hasher, long maxBytes) : Stream
    {
        private ReadOnlyMemory<byte> pending = head;

        public bool Exceeded { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => Position;

        public override long Position { get; set; }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            int read;
            if (!pending.IsEmpty)
            {
                read = Math.Min(buffer.Length, pending.Length);
                pending[..read].CopyTo(buffer);
                pending = pending[read..];
            }
            else
            {
                read = await inner.ReadAsync(buffer, cancellationToken);
            }

            Position += read;
            if (Position > maxBytes)
            {
                Exceeded = true;
                throw new InvalidDataException("파일 크기 한도를 넘었습니다.");
            }

            hasher.AppendData(buffer.Span[..read]);
            return read;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
