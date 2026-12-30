using Domain.Common;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers;

public abstract class ApiControllerBase : ControllerBase
{
    protected IActionResult ToActionResult<T>(Result<T> result) =>
        result.IsSuccess ? Ok(result.Value) : ToErrorResult(result);

    protected IActionResult ToErrorResult<T>(Result<T> result)
    {
        var error = result.Errors.FirstOrDefault();
        return result.ErrorType switch
        {
            ErrorType.NotFound => NotFound(new { error }),
            ErrorType.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error }),
            ErrorType.Conflict => StatusCode(StatusCodes.Status409Conflict, new { error }),
            _ => BadRequest(new { errors = result.Errors })
        };
    }
}

