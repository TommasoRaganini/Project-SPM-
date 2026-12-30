using Application.DTOs.Requests;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Api.Swagger;

public sealed class PlannedVisitFilter : ISchemaFilter
{
    public void Apply(OpenApiSchema schema, SchemaFilterContext context)
    {
        if (context.Type == typeof(PlannedVisitRequest))
        {
            schema.Required.Add("experienceId");
            schema.Required.Add("plannedDateTime");
            schema.Properties["plannedDateTime"].Description =
                "Local visit time with an explicit UTC offset or Z. Weekly slots include the start and exclude the end.";
        }
        else if (context.Type == typeof(EvaluatePersonalizationSummaryRequest))
        {
            schema.Properties["plannedVisits"].Description =
                "Current dates for selected experiences, including package items. Omit a visit to clear its date.";
            schema.Properties["deselectedVisits"].Description =
                "Previous dates of experiences just removed. Expired deadlines produce warnings without blocking removal.";
        }
    }
}
