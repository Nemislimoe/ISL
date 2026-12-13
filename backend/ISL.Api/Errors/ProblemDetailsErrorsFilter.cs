using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace ISL.Api.Errors;

public class ProblemDetailsErrorsFilter(ProblemDetailsFactory factory) : IAlwaysRunResultFilter
{
    public void OnResultExecuting(ResultExecutingContext context)
    {
        var (status, value) = context.Result switch
        {
            ObjectResult o => (o.StatusCode, o.Value),
            StatusCodeResult s => (s.StatusCode, (object?)null),
            _ => (null, null)
        };

        // помилки валідації моделі обробимо наступним кроком
        if (status is null or < 400 || value is ValidationProblemDetails)
            return;

        var errors = value?.GetType().GetProperty("errors");

        // інші тіла (наприклад, health) не чіпаємо
        if (value is not null and not ProblemDetails && errors is null)
            return;

        var problem = value as ProblemDetails
                      ?? factory.CreateProblemDetails(context.HttpContext, status);

        if (errors?.GetValue(value) is { } list)
            problem.Extensions["errors"] = list;

        problem.Extensions.TryAdd("errors", Array.Empty<string>());

        context.Result = new ObjectResult(problem) { StatusCode = status };
    }

    public void OnResultExecuted(ResultExecutedContext context) { }
}