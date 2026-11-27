using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using ServiceFlow.Application;
using ServiceFlow.Domain;
using ServiceFlow.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;
var key = config["Jwt:Key"] ?? throw new InvalidOperationException("Configure Jwt__Key.");
if (Encoding.UTF8.GetByteCount(key) < 32) throw new InvalidOperationException("JWT key must contain at least 32 bytes.");
var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key));
var connection = config.GetConnectionString("ServiceFlow");
if (string.IsNullOrWhiteSpace(connection))
{
    var sqlHost = config["Sql:Host"] ?? throw new InvalidOperationException("Configure ConnectionStrings__ServiceFlow or Sql__Host.");
    var sqlPassword = config["Sql:Password"] ?? throw new InvalidOperationException("Configure Sql__Password.");
    connection = new SqlConnectionStringBuilder
    {
        DataSource = sqlHost, InitialCatalog = "ServiceFlow", UserID = config["Sql:User"] ?? "sa",
        Password = sqlPassword, Encrypt = true, TrustServerCertificate = config.GetValue("Sql:TrustServerCertificate", false)
    }.ConnectionString;
}

builder.Services.AddSingleton(signingKey);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
builder.Services.AddDbContext<ServiceFlowDb>(o => o.UseSqlServer(connection));
builder.Services.AddScoped<IStore>(sp => sp.GetRequiredService<ServiceFlowDb>());
builder.Services.AddScoped<IPeople, People>();
builder.Services.AddScoped<Operations>();
builder.Services.AddScoped<Accounts>();
builder.Services.AddIdentityCore<User>(o =>
{
    o.User.RequireUniqueEmail = true;
    o.Password.RequiredLength = 12;
    o.Lockout.MaxFailedAccessAttempts = 5;
    o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
}).AddRoles<IdentityRole>().AddEntityFrameworkStores<ServiceFlowDb>().AddSignInManager();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.MapInboundClaims = false;
    o.TokenValidationParameters = new()
    {
        ValidateIssuer = true, ValidIssuer = Accounts.Issuer,
        ValidateAudience = true, ValidAudience = Accounts.Audience,
        ValidateIssuerSigningKey = true, IssuerSigningKey = signingKey,
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        ValidateLifetime = true, ClockSkew = TimeSpan.Zero,
        NameClaimType = "sub", RoleClaimType = "role"
    };
    o.Events = new JwtBearerEvents
    {
        OnTokenValidated = async context =>
        {
            var accounts = context.HttpContext.RequestServices.GetRequiredService<Accounts>();
            if (!await accounts.ValidSession(context.Principal!)) context.Fail("Session expired or revoked.");
        }
    };
});
builder.Services.AddAuthorization();
builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
    p.WithOrigins(config.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:4200"])
        .WithMethods("GET", "POST", "PUT", "PATCH").WithHeaders("Content-Type", "Authorization")));
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 15, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
builder.Services.AddControllers().AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));
builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o =>
{
    o.SwaggerDoc("v1", new() { Title = "ServiceFlow API", Version = "v1" });
    o.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.OpenApiSecurityScheme
    {
        Type = Microsoft.OpenApi.SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT"
    });
    o.AddSecurityRequirement(document => new Microsoft.OpenApi.OpenApiSecurityRequirement
    {
        [new Microsoft.OpenApi.OpenApiSecuritySchemeReference("Bearer", document)] = []
    });
});
if (config.GetValue("Sla:Enabled", true)) builder.Services.AddHostedService<SlaWorker>();

var app = builder.Build();
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api"))
    {
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.XContentTypeOptions = "nosniff";
    }
    try { await next(context); }
    catch (Exception exception) when (!context.Response.HasStarted && !context.RequestAborted.IsCancellationRequested)
    {
        var (status, title, detail) = exception switch
        {
            RuleViolation rule => (400, "Workflow or validation error", rule.Message),
            MissingResource => (404, "Resource not found", (string?)null),
            UnauthorizedAccessException => (403, "Forbidden", null),
            WriteConflict => (409, "Concurrent update", "Reload the record and retry."),
            SqlException { Number: 1205 } => (409, "Concurrent update", "Reload the record and retry."),
            _ => (500, "Unexpected server error", null)
        };
        if (status == 500) app.Logger.LogError("Request {TraceId} failed ({ErrorType})", context.TraceIdentifier, exception.GetType().Name);
        await Results.Problem(statusCode: status, title: title, detail: detail).ExecuteAsync(context);
    }
});
app.UseStatusCodePages();
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.MapGet("/health", () => Results.Ok(new { status = "healthy" })).AllowAnonymous();
app.MapGet("/health/ready", async (ServiceFlowDb db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct) ? Results.Ok(new { status = "ready" }) :
        Results.Problem(statusCode: 503, title: "Database unavailable")).AllowAnonymous();
app.MapControllers();

if (config.GetValue("Database:Initialize", false))
{
    await using var scope = app.Services.CreateAsyncScope();
    var sp = scope.ServiceProvider;
    await sp.GetRequiredService<ServiceFlowDb>().Database.MigrateAsync();
    await sp.GetRequiredService<Accounts>().Initialize(app.Environment.IsDevelopment());
}
await app.RunAsync();

public partial class Program;
