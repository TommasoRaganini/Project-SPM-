using Application.DTOs.Requests;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Api.Swagger;

/// <summary>
/// OpenAPI schema and operation metadata for US13 ratings and US14 segment ranking controls.
/// </summary>
public sealed class ExperienceRatingFilter : ISchemaFilter, IOperationFilter
{
    public void Apply(OpenApiSchema schema, SchemaFilterContext context)
    {
        if (context.Type == typeof(CreateExperienceRatingRequest))
        {
            if (schema.Properties.TryGetValue("score", out var score))
            {
                score.Minimum = 1;
                score.Maximum = 5;
                score.Description = "Required integer score between 1 and 5.";
                schema.Required.Add("score");
            }

            if (schema.Properties.TryGetValue("comment", out var comment))
            {
                comment.MaxLength = 500;
                comment.Description = "Optional comment (maximum 500 characters).";
            }
        }
        else if (context.Type == typeof(HideExperienceRatingCommentRequest))
        {
            if (schema.Properties.TryGetValue("reason", out var reason))
            {
                reason.MaxLength = 500;
                reason.Description = "Required moderation reason explaining why the comment is hidden (maximum 500 characters).";
                schema.Required.Add("reason");
            }
        }
    }

    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var actionName = context.MethodInfo.Name;

        if (actionName is "CreateRating" or "DeleteRating")
        {
            var sessionHeader = operation.Parameters?.SingleOrDefault(
                p => p.In == ParameterLocation.Header && p.Name == "X-Session-Id");
            if (sessionHeader != null)
            {
                sessionHeader.Required = true;
                sessionHeader.Description = "Anonymous session identifier (UUID) used to associate, update, or delete the tourist's rating.";
            }
        }

        if (actionName is "HideRatingComment" or "EnableSegmentRanking" or "DisableSegmentRanking")
        {
            var editorHeader = operation.Parameters?.SingleOrDefault(
                p => p.In == ParameterLocation.Header && p.Name == "X-Editor-Id");
            if (editorHeader != null)
            {
                editorHeader.Required = true;
            }
        }
    }
}

