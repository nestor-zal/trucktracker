using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using TruckTracker.API.Email;
using TruckTracker.API.Endpoints;
using TruckTracker.API.Locations;
using TruckTracker.API.Security;
using TruckTracker.Core.Email;
using TruckTracker.Core.Security;
using TruckTracker.Data;
using TruckTracker.Data.Security;

var builder = WebApplication.CreateBuilder(args);

// request bodies are small JSON documents: reject anything over 1 MB (Kestrel's default is about 30 MB)
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 1_000_000);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

// enums are read and written as strings ("Available"); numbers like 99 are rejected with 400
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));

// [Required], [MaxLength] ... on the DTOs are checked before the endpoint runs; invalid requests get 400
builder.Services.AddValidation();

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddSingleton<IPasswordHasher, BcryptPasswordHasher>();
builder.Services.AddSingleton<ITokenService, JwtTokenService>();
builder.Services.AddScoped<RefreshTokenService>();
builder.Services.AddSingleton<RefreshCookie>();

builder.Services.AddScoped<EmailVerificationService>();
builder.Services.AddHostedService<LocationRetentionService>();

// Email: "Ses" sends through Amazon SES; anything else prints to the log (development and tests only)
if (string.Equals(builder.Configuration["Email:Provider"], "Ses", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddSingleton<IEmailSender, SesEmailSender>();
}
else if (builder.Environment.IsProduction())
{
    throw new InvalidOperationException("Email:Provider must be \"Ses\" in Production.");
}
else
{
    builder.Services.AddSingleton<IEmailSender, ConsoleEmailSender>();
}

// development shortcut: new accounts skip the confirmation email. It must never be on in production.
if (builder.Environment.IsProduction() && builder.Configuration.GetValue<bool>("Auth:AutoVerifyEmails"))
    throw new InvalidOperationException("Auth:AutoVerifyEmails must not be enabled in Production.");

var jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException("Jwt:Key is not configured.");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidateAudience = true,
            ValidAudience = builder.Configuration["Jwt:Audience"],
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1),
            NameClaimType = "name",
            RoleClaimType = "role"
        };
    });

// secure by default: every endpoint requires a signed-in user unless it is marked .AllowAnonymous()
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

// rate limiting for the anonymous auth endpoints: per IP address, plus per email on login (LoginRateLimiter)
builder.Services.AddSingleton<LoginRateLimiter>();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    var requestsPerMinute = builder.Configuration.GetValue("RateLimiting:AuthRequestsPerMinute", 10);
    options.AddPolicy(RateLimitPolicies.Auth, httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = requestsPerMinute,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    // refresh and logout: apps call them every 15 minutes, and a depot can share one IP address
    var refreshPerMinute = builder.Configuration.GetValue("RateLimiting:RefreshRequestsPerMinute", 60);
    options.AddPolicy(RateLimitPolicies.Refresh, httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = refreshPerMinute,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
}

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapAuthEndpoints();
app.MapTruckEndpoints();
app.MapUserEndpoints();
app.MapAssignmentEndpoints();
app.MapDeliveryEndpoints();
app.MapLocationEndpoints();

app.Run();

public partial class Program;
