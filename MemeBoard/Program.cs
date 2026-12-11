using System.Data.Common;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using MemeBoard.Data;
using MemeBoard.Services;
using S3Storage;
using Scalar.AspNetCore;

if (Environment.GetEnvironmentVariable("MEMEBOARD_RUSTFS_BUCKET_INIT") == "true")
{
    var initializerBuilder = WebApplication.CreateBuilder(args);
    initializerBuilder.Services.AddSingleton<IS3Client>(_ => CreateRustFsClient(initializerBuilder.Configuration));
    initializerBuilder.Services.AddSingleton<RustFsBucketInitializer>();

    await using var initializerApp = initializerBuilder.Build();
    await initializerApp.Services.GetRequiredService<RustFsBucketInitializer>()
        .EnsureBucketAsync(CancellationToken.None);
    return;
}

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// Add services to the container.

builder.Services.AddControllers();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
var keycloakRealm = builder.Configuration["Keycloak:Realm"] ?? "memehub";
var keycloakUrl = builder.Configuration["Keycloak:Url"]
    ?? builder.Configuration["services:keycloak:http:0"]
    ?? "http://localhost:8080";
var keycloakTokenUrl = new Uri(
    $"{keycloakUrl.TrimEnd('/')}/realms/{Uri.EscapeDataString(keycloakRealm)}/protocol/openid-connect/token");

builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        var components = document.Components ??= new OpenApiComponents();
        components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        components.SecuritySchemes.Add("OAuth2", new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.OAuth2,
            Flows = new OpenApiOAuthFlows
            {
                Password = new OpenApiOAuthFlow
                {
                    TokenUrl = keycloakTokenUrl,
                    Scopes = new Dictionary<string, string> { ["openid"] = "OpenID" }
                }
            }
        });
        components.SecuritySchemes.Add("Bearer", new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "Введите access token Keycloak без префикса Bearer."
        });

        return Task.CompletedTask;
    });

    options.AddOperationTransformer((operation, context, _) =>
    {
        var endpointMetadata = context.Description.ActionDescriptor.EndpointMetadata;
        if (endpointMetadata.OfType<IAuthorizeData>().Any()
            && !endpointMetadata.OfType<IAllowAnonymous>().Any())
        {
            operation.Security ??= [];
            operation.Security.Add(new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("OAuth2", context.Document)] = ["openid"]
            });
            operation.Security.Add(new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("Bearer", context.Document)] = []
            });
        }

        return Task.CompletedTask;
    });
});

builder.Services.AddEndpointsApiExplorer();

builder.AddNpgsqlDbContext<MemeBoardDbContext>("MemeBoarddb");

builder.Services.AddSingleton<IS3Client>(_ => CreateRustFsClient(builder.Configuration));

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddKeycloakJwtBearer("keycloak", keycloakRealm, options =>
    {
        options.Audience = builder.Configuration["Keycloak:Audience"] ?? "memeboard-api";
        options.MapInboundClaims = false;
        options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
        options.TokenValidationParameters.ValidateIssuer = true;
        options.TokenValidationParameters.ValidateAudience = true;
        options.TokenValidationParameters.ValidateLifetime = true;
        options.TokenValidationParameters.ValidateIssuerSigningKey = true;
        options.TokenValidationParameters.RequireExpirationTime = true;
    });
builder.Services.AddAuthorization();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddScoped<IUserService, UserService>();

builder.Services.AddCors(options => options.AddPolicy("Frontend", policy =>
    policy.AllowAnyOrigin() //allowedOrigins
        .AllowAnyHeader()
        .AllowAnyMethod()));

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<MemeBoardDbContext>();
    await db.Database.MigrateAsync();
}

app.MapDefaultEndpoints();
app.MapHealthChecks("/api/v1/health");

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference(options => options
        .AddPreferredSecuritySchemes("OAuth2")
        .AddPasswordFlow("OAuth2", flow => flow.ClientId = "memeboard-scalar"));
}

app.UseHttpsRedirection();

app.UseCors("Frontend");
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();

static IS3Client CreateRustFsClient(IConfiguration configuration)
{
    var connectionString = configuration.GetConnectionString("rustfs")
        ?? throw new InvalidOperationException("RustFS connection string is not configured.");
    var connection = new DbConnectionStringBuilder { ConnectionString = connectionString };
    var endpointValue = Convert.ToString(connection["Endpoint"])
        ?? throw new InvalidOperationException("RustFS endpoint is not configured.");
    var endpoint = new Uri(endpointValue);
    var accessKey = Convert.ToString(connection["AccessKey"])
        ?? throw new InvalidOperationException("RustFS access key is not configured.");
    var secretKey = Convert.ToString(connection["SecretKey"])
        ?? throw new InvalidOperationException("RustFS secret key is not configured.");

    return S3ClientFactory.ForRustFS(
        endpoint.Host,
        accessKey,
        secretKey,
        endpoint.Port,
        endpoint.Scheme == Uri.UriSchemeHttps,
        configuration["ObjectStorage:Region"] ?? "us-east-1");
}
