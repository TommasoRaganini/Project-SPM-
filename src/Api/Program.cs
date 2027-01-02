
using Api.Serialization;
using Api.Swagger;
using Application.Interfaces;
using Application.Services;
using Infrastructure.Persistence;
using Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// PostgreSQL Database Configuration
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' was not found.");

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(connectionString));

// Register application services and repositories
builder.Services.AddScoped<IItineraryRepository, ItineraryRepository>();
builder.Services.AddScoped<IExperienceProposalRepository, ExperienceProposalRepository>();
builder.Services.AddScoped<IExperiencePackageRepository, ExperiencePackageRepository>();
builder.Services.AddScoped<IExperienceRatingRepository, ExperienceRatingRepository>();

builder.Services.AddScoped<IItineraryService, ItineraryService>();
builder.Services.AddScoped<IExperienceProposalService, ExperienceProposalService>();
builder.Services.AddScoped<IPublicCatalogService, PublicCatalogService>();
builder.Services.AddScoped<IExperiencePackageService, ExperiencePackageService>();
builder.Services.AddScoped<IExperienceRatingService, ExperienceRatingService>();
builder.Services.AddScoped<IExperienceRankingService, ExperienceRankingService>();

// Controllers and Swagger/OpenAPI
builder.Services.AddControllers()
    .AddJsonOptions(options =>
        options.JsonSerializerOptions.Converters.Add(new TimeOnlyJsonConverter()));

builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSwaggerGen(c =>
{
    c.SchemaFilter<CancellationDeadlineFilter>();
    c.SchemaFilter<PlannedVisitFilter>();
    c.SchemaFilter<ExperienceRatingFilter>();
    c.OperationFilter<CancellationDeadlineFilter>();
    c.OperationFilter<ExperienceRatingFilter>();

    c.SwaggerDoc("v1", new()
    {
        Title = "Tourist Itinerary Management System API",
        Version = "v1",
        Description = "REST API for thematic tourist itinerary management."
    });
});

var app = builder.Build();

// Automatic database migration at startup
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    db.Database.Migrate();
}

// Enable Swagger in development
if (app.Environment.IsDevelopment())
{
    // Fix: Swagger UI embedded validator requires OpenAPI 3.0.1 - 3.0.3,
    // but recent Microsoft.OpenApi emits 3.0.4.
    app.Use(async (context, next) =>
    {
        if (context.Request.Path.Value != null &&
            context.Request.Path.Value.EndsWith("swagger.json", StringComparison.OrdinalIgnoreCase))
        {
            var originalBody = context.Response.Body;

            using var memStream = new MemoryStream();
            context.Response.Body = memStream;

            await next();

            memStream.Position = 0;

            using var reader = new StreamReader(memStream);
            var responseBody = await reader.ReadToEndAsync();

            responseBody = responseBody.Replace("\"openapi\": \"3.0.4\"", "\"openapi\": \"3.0.1\"")
                                       .Replace("\"openapi\":\"3.0.4\"", "\"openapi\":\"3.0.1\"");

            context.Response.Body = originalBody;
            context.Response.Headers.ContentLength = Encoding.UTF8.GetByteCount(responseBody);

            await context.Response.WriteAsync(responseBody);
            return;
        }

        await next();
    });

    app.UseSwagger();

    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "Tourist Itinerary API v1");
    });
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (DbUpdateConcurrencyException ex) when (
        ex.Entries.Any(entry => entry.Entity is Domain.Entities.ExperienceProposal))
    {
        context.Response.StatusCode = StatusCodes.Status409Conflict;

        await context.Response.WriteAsJsonAsync(new
        {
            error = "Proposal changed during this request. Reload the proposal and try again."
        });
    }
    catch (DbUpdateConcurrencyException ex) when (
        ex.Entries.Any(entry =>
            entry.Entity is Domain.Entities.ExperiencePackage or Domain.Entities.ExperiencePackageVersion))
    {
        context.Response.StatusCode = StatusCodes.Status409Conflict;

        await context.Response.WriteAsJsonAsync(new
        {
            error = "Package changed during this request. Reload the package and try again."
        });
    }
    catch (DbUpdateConcurrencyException ex) when (
        ex.Entries.Any(entry =>
            entry.Entity is Domain.Entities.Itinerary &&
            entry.Property(nameof(Domain.Entities.Itinerary.ParticipationStatus)).IsModified))
    {
        context.Response.StatusCode = StatusCodes.Status409Conflict;

        await context.Response.WriteAsJsonAsync(new
        {
            error = "Participation changed during this request. Reload the itinerary and try again."
        });
    }
    catch (DbUpdateException ex) when (
        ex.InnerException is Npgsql.PostgresException
        {
            SqlState: "23505",
            ConstraintName: "IX_experience_ratings_ExperienceProposalId_SessionId"
        })
    {
        context.Response.StatusCode = StatusCodes.Status409Conflict;

        await context.Response.WriteAsJsonAsync(new
        {
            error = "A rating for this experience and session was submitted concurrently. Please retry."
        });
    }
});

app.MapControllers();

app.Run();

public partial class Program { }
