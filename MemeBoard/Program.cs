using System.Data.Common;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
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
builder.Services.AddOpenApi();

builder.Services.AddEndpointsApiExplorer();

builder.AddNpgsqlDbContext<MemeBoardDbContext>("MemeBoarddb");

builder.Services.AddSingleton<IS3Client>(_ => CreateRustFsClient(builder.Configuration));

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddKeycloakJwtBearer("keycloak", builder.Configuration["Keycloak:Realm"] ?? "memehub", options =>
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
    app.MapScalarApiReference();
}

app.UseHttpsRedirection();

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
