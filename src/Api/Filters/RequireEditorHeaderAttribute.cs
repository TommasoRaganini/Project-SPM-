using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Api.Filters;

/// <summary>
/// Verifies that X-Editor-Id is provided before model binding and ApiController ModelState validation execute,
/// ensuring unauthenticated requests receive 403 Forbidden even when the JSON body is missing or malformed.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class RequireEditorHeaderAttribute : Attribute, IAuthorizationFilter
{
    public const string HeaderName = "X-Editor-Id";
    public const string MissingEditorError = "Authenticated editor is required.";

    private readonly string _errorMessage;

    public RequireEditorHeaderAttribute(string? errorMessage = null)
    {
        _errorMessage = string.IsNullOrWhiteSpace(errorMessage) ? MissingEditorError : errorMessage;
    }

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        if (!context.HttpContext.Request.Headers.TryGetValue(HeaderName, out var values) ||
            string.IsNullOrWhiteSpace(values.ToString()))
        {
            context.Result = new ObjectResult(new { error = _errorMessage })
            {
                StatusCode = StatusCodes.Status403Forbidden
            };
        }
    }
}

