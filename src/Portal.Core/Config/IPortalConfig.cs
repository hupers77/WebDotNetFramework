namespace Portal.Core.Config;

/// <summary>
/// 시스템 설정(<c>FW.TB_CONFIG</c>) 읽기. 키는 <see cref="Keys.ConfigKeys"/> 상수로만 넘긴다.
/// 값은 메모리에 캐시되고, 설정 관리 화면에서 바꾸면 캐시 버전(<c>CONFIG</c>) 증가로 몇 초 안에 반영된다.
/// </summary>
public interface IPortalConfig
{
    /// <summary>문자열 값. 키가 없거나 값이 비어 있으면 null.</summary>
    string? GetString(string key);

    /// <summary>정수 값. 키가 없거나 형식이 맞지 않으면 예외(설정 누락은 배포 오류이므로 숨기지 않는다).</summary>
    int GetInt(string key);

    /// <summary>Y/N 값.</summary>
    bool GetBool(string key);

    /// <summary>
    /// 암호화해 저장한 비밀값(<c>ENC_YN='Y'</c>, 형식 SECRET)의 보호된 문자열. <c>ISecretProtector.Unprotect</c>로 풀어 쓴다.
    /// 키가 없거나 값이 비어 있으면 null. 암호화하지 않은 키면 예외(평문 값을 비밀값처럼 다루는 실수 방지).
    /// 비밀값은 <see cref="GetString"/>으로 읽을 수 없다(예외).
    /// </summary>
    string? GetProtected(string key);
}
