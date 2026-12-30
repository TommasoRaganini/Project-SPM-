using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Api.Filters;

/// <summary>
/// Verifies that X-Operator-Id is provided before model binding and ApiController ModelState validation execute,
/// ensuring unauthenticated requests receive 403 Forbidden even when the JSON body is missing or malformed.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class RequireOperatorHeaderAttribute : Attribute, IAuthorizationFilter
{
    public const string HeaderName = "X-Operator-Id";
    public const string MissingOperatorError = "Authenticated operator is required.";

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        if (!context.HttpContext.Request.Headers.TryGetValue(HeaderName, out var values) ||
            string.IsNullOrWhiteSpace(values.ToString()))
        {
            context.Result = new ObjectResult(new { error = MissingOperatorError })
            {
                StatusCode = StatusCodes.Status403Forbidden
            };
        }
    }
}

