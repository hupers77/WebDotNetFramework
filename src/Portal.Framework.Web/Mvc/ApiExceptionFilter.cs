using System.Collections.Concurrent;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Logging;
using Portal.Core.Errors;
using Portal.Core.Keys;
using Portal.Core.Results;
using Portal.Framework.Web.Authorization;

namespace Portal.Framework.Web.Mvc;

/// <summary>
/// 오류 처리 흐름 (개발 표준 가이드 7장): 업무 오류는 200 + <c>success:false</c>, Action 안의 권한 확인 실패는 403, 예상 못한 오류는 기록 후 500 + 추적 ID.
/// 화면(HTML) 요청의 예상 못한 오류는 공통 오류 화면(<c>UseExceptionHandler</c>)으로 넘긴다.
/// </summary>
public sealed partial class ApiExceptionFilter(ILogger<ApiExceptionFilter> logger) : IExceptionFilter
{
    /// <inheritdoc />
    public void OnException(ExceptionContext context)
    {
        var http = context.HttpContext;
        if (context.Exception is BizException biz)
        {
            context.Result = new ObjectResult(ApiResults.Fail(http, biz.MessageKey, [.. biz.Args])) { StatusCode = StatusCodes.Status200OK };
            context.ExceptionHandled = true;
            return;
        }

        if (context.Exception is PermissionDeniedException)
        {
            context.Result = RequestKind.WantsJson(http.Request)
                ? new ObjectResult(ApiResults.Fail(http, MessageKeys.Forbidden)) { StatusCode = StatusCodes.Status403Forbidden }
                : new ForbidResult();
            context.ExceptionHandled = true;
            return;
        }

        if (!RequestKind.WantsJson(http.Request) || context.Exception is OperationCanceledException)
        {
            return;
        }

        LogUnhandled(logger, ApiResults.TraceId(http), context.Exception);
        context.Result = new ObjectResult(ApiResults.Fail(http, MessageKeys.SystemError)) { StatusCode = StatusCodes.Status500InternalServerError };
        context.ExceptionHandled = true;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "처리하지 못한 오류 (추적 ID {TraceId})")]
    private static partial void LogUnhandled(ILogger logger, string traceId, Exception ex);
}

/// <summary>
/// Action이 돌려준 <see cref="ApiResult"/>에 추적 ID를 채우고, 모델 검증 실패를 400 + 첫 번째 검증 메시지로 바꾼다.
/// 검증 특성의 <c>ErrorMessage</c>에는 <c>VAL.</c> 키를 쓴다.
/// 검증은 요청 헤더와 관계없이 API Action(<see cref="IsApiAction"/>)이면 항상 적용한다. 헤더(<c>Accept</c>, <c>X-Requested-With</c>)만 빼고 보내
/// 길이·개수 상한을 건너뛰는 일을 막는다(2026-12 보안 점검 #1). 화면 폼 Action은 JSON 요청일 때만 400으로 바꾸고, 아니면 서비스 검증에 맡긴다.
/// </summary>
public sealed class ApiResultFilter : IAsyncActionFilter, IResultFilter
{
    private static readonly ConcurrentDictionary<string, bool> ApiActions = new(StringComparer.Ordinal);

    /// <summary>
    /// API Action인지: <see cref="ApiResult"/>(또는 그 Task)를 돌려주거나 요청 본문(<c>[FromBody]</c>)을 받는다.
    /// 이런 Action은 화면을 다시 그리지 않으므로 잘못된 입력을 항상 400으로 돌려도 된다.
    /// </summary>
    internal static bool IsApiAction(ActionDescriptor action) => ApiActions.GetOrAdd(action.Id, _ =>
    {
        if (action.Parameters.Any(p => p.BindingInfo?.BindingSource == BindingSource.Body))
        {
            return true;
        }

        if (action is not ControllerActionDescriptor controller)
        {
            return false;
        }

        var type = controller.MethodInfo.ReturnType;
        if (type.IsGenericType && (type.GetGenericTypeDefinition() == typeof(Task<>) || type.GetGenericTypeDefinition() == typeof(ValueTask<>)))
        {
            type = type.GetGenericArguments()[0];
        }

        return typeof(ApiResult).IsAssignableFrom(type);
    });

    /// <summary>메시지 키 형식인지 (대문자 구역.이름, 예: <c>MSG.INVALID_INPUT</c>).</summary>
    internal static bool IsMessageKey(string message) =>
        message.Length is > 2 and <= 100
        && message.Contains('.', StringComparison.Ordinal)
        && message[0] != '.' && message[^1] != '.'
        && message.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c is '_' or '.');

    /// <inheritdoc />
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!context.ModelState.IsValid && (IsApiAction(context.ActionDescriptor) || RequestKind.WantsJson(context.HttpContext.Request)))
        {
            // 검증 특성의 메시지 키(MSG.INVALID_INPUT 등)만 돌려준다. JSON 변환 오류 같은 프레임워크 문구는
            // 내부 형식 이름·경로를 담고 있어(정보 노출) 일반 입력 오류로 바꾼다.
            var key = context.ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault(IsMessageKey)
                ?? MessageKeys.InvalidInput;
            context.Result = new ObjectResult(ApiResults.Fail(context.HttpContext, key)) { StatusCode = StatusCodes.Status400BadRequest };
            return;
        }

        await next();
    }

    /// <inheritdoc />
    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.Result is ObjectResult { Value: ApiResult result } && result.TraceId is null)
        {
            result.TraceId = ApiResults.TraceId(context.HttpContext);
        }
    }

    /// <inheritdoc />
    public void OnResultExecuted(ResultExecutedContext context)
    {
    }
}
