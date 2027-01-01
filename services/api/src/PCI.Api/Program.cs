using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using PCI.Api.Middleware;
using PCI.Application.Interfaces;
using PCI.Application.Validators;
using PCI.Infrastructure.Persistence;
using PCI.Infrastructure.Security;
using PCI.Infrastructure.Services;
using PCI.Infrastructure.Storage;

var builder = WebApplication.CreateBuilder(args);

var envFile = Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, "..", "..", "..", "..", ".env"));
if (File.Exists(envFile))
{
    foreach (var line in File.ReadAllLines(envFile))
    {
        var trimmed = line.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith('#')) continue;
        var idx = trimmed.IndexOf('=');
        if (idx <= 0) continue;
        var key = trimmed[..idx].Trim();
        var value = trimmed[(idx + 1)..].Trim();
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)))
            Environment.SetEnvironmentVariable(key, value);
    }
    builder.Configuration.AddEnvironmentVariables();
}

builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.SectionName));
var jwtOptions = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();

if (string.IsNullOrWhiteSpace(jwtOptions.SecretKey) || jwtOptions.SecretKey.Length < 32)
{
    if (builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing"))
    {
        jwtOptions.SecretKey = "DEV_FALLBACK_JWT_KEY_DO_NOT_USE_IN_PRODUCTION_32_CHARS";
        builder.Services.PostConfigure<JwtOptions>(o => o.SecretKey = jwtOptions.SecretKey);
    }
    else
    {
        throw new InvalidOperationException("Jwt:SecretKey must be set via environment variable in non-development environments.");
    }
}

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Host=127.0.0.1;Port=55432;Database=pci_db;Username=pci_user;Password=change_me_dev_password";

builder.Services.AddDbContext<PciDbContext>(options =>
    options.UseNpgsql(connectionString));

builder.Services.Configure<StorageOptions>(builder.Configuration.GetSection(StorageOptions.SectionName));
builder.Services.Configure<MalwareScanningOptions>(builder.Configuration.GetSection(MalwareScanningOptions.SectionName));
builder.Services.Configure<SmtpOptions>(builder.Configuration.GetSection(SmtpOptions.SectionName));
builder.Services.Configure<ExtractionWorkerOptions>(builder.Configuration.GetSection(ExtractionWorkerOptions.SectionName));
builder.Services.Configure<DocumentIntelligenceOptions>(builder.Configuration.GetSection(DocumentIntelligenceOptions.SectionName));
builder.Services.Configure<InternalAuthOptions>(builder.Configuration.GetSection(InternalAuthOptions.SectionName));

var storageProvider = builder.Configuration[$"{StorageOptions.SectionName}:Provider"] ?? "Local";
if (string.Equals(storageProvider, "S3", StringComparison.OrdinalIgnoreCase) ||
    string.Equals(storageProvider, "R2", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddSingleton<IObjectStorageService, S3CompatibleObjectStorageService>();
}
else
{
    builder.Services.AddSingleton<IObjectStorageService, LocalObjectStorageService>();
}

var avProvider = builder.Configuration[$"{MalwareScanningOptions.SectionName}:Provider"] ?? "Baseline";
if (string.Equals(avProvider, "ClamAv", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddSingleton<IMalwareScanner, ClamAvMalwareScanner>();
}
else
{
    builder.Services.AddSingleton<IMalwareScanner, BaselineMalwareScanner>();
}

builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
builder.Services.AddSingleton<IExtractionJobQueue, ChannelExtractionJobQueue>();
builder.Services.AddScoped<IExtractionProcessor, ExtractionProcessor>();
builder.Services.AddScoped<IExtractionJobRecoveryService, ExtractionJobRecoveryService>();
builder.Services.AddScoped<IComplianceAnalyticsService, ComplianceAnalyticsService>();
builder.Services.AddScoped<IReportGeneratorService, ReportGeneratorService>();

var docIntelBaseUrl = builder.Configuration[$"{DocumentIntelligenceOptions.SectionName}:BaseUrl"] ?? "http://localhost:8000";
var docIntelTimeout = builder.Configuration.GetValue<int?>($"{DocumentIntelligenceOptions.SectionName}:TimeoutSeconds") ?? 120;
builder.Services.AddHttpClient<IDocumentIntelligenceClient, DocumentIntelligenceClient>(client =>
{
    client.BaseAddress = new Uri(docIntelBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(docIntelTimeout);
});

if (!builder.Environment.IsEnvironment("Testing"))
{
    builder.Services.AddHostedService<ExtractionWorkerService>();
}

builder.Services.AddScoped<ITenantContext, TenantContext>();
builder.Services.AddScoped<IPasswordHasher, Pbkdf2PasswordHasher>();
builder.Services.AddScoped<ITokenService, JwtTokenService>();
builder.Services.AddScoped<IAuditService, AuditService>();
builder.Services.AddScoped<IAccessControlService, AccessControlService>();
builder.Services.AddValidatorsFromAssemblyContaining<RegisterRequestValidator>();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SecretKey))
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddFixedWindowLimiter("auth", opt =>
    {
        opt.Window = TimeSpan.FromMinutes(1);
        opt.PermitLimit = 60;
        opt.QueueLimit = 0;
    });
});

builder.Services.AddCors(options =>
{
    options.AddPolicy("FrontendCors", policy =>
    {
        var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
            ?? new[] { "http://localhost:3000" };
        policy.WithOrigins(origins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

builder.Services.AddControllers()
    .AddJsonOptions(o =>
    {
        o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Project Compliance Intelligence (PCI) API",
        Version = "v1",
        Description = "Nepal-focused infrastructure project compliance and documentation management API."
    });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Enter JWT Bearer token."
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });
});

var app = builder.Build();

app.UseExceptionHandler();
app.UseSwagger();
app.UseSwaggerUI();

app.UseCors("FrontendCors");
app.UseRateLimiter();
app.UseAuthentication();
app.UseMiddleware<TenantResolutionMiddleware>();
app.UseAuthorization();

app.MapControllers();

app.Run();

public partial class Program { }
