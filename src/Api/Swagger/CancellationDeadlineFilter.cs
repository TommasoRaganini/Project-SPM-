using Api.Controllers;
using Application.DTOs.Requests;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Api.Swagger;

public sealed class CancellationDeadlineFilter : ISchemaFilter, IOperationFilter
{
    public void Apply(OpenApiSchema schema, SchemaFilterContext context)
    {
        const string field = "cancellationDeadlineHours";
        if (!schema.Properties.TryGetValue(field, out var deadline))
            return;

        deadline.Minimum = 0;
        deadline.Description = "Whole hours before the experience starts. Zero means until the start. Null means no deadline.";

        // The PUT body must contain the field, even when clearing the deadline.
        if (context.Type == typeof(UpdateCancellationDeadlineRequest))
            schema.Required.Add(field);
    }

    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var header = operation.Parameters?.SingleOrDefault(
            p => p.In == ParameterLocation.Header && p.Name == "X-Operator-Id");
        if (header != null)
            header.Required = true;
    }
}
