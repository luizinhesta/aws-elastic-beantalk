using Amazon;
using Amazon.DynamoDBv2;
using Amazon.S3;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.Repositories;
using ProductManagerAws.Web.Extensions;
using ProductManagerAws.Web.Infrastructure.Configuration;
using ProductManagerAws.Web.Middleware;

var builder = WebApplication.CreateBuilder(args);

// -----------------------------------------------------------
// 0. Configure structured JSON logging with sensitive data redaction
// -----------------------------------------------------------
builder.AddStructuredLogging();

// -----------------------------------------------------------
// 1. Validate and load required environment variables
// -----------------------------------------------------------
EnvironmentConfig environmentConfig;
try
{
    environmentConfig = EnvironmentConfig.LoadAndValidate();
}
catch (InvalidOperationException ex)
{
    // Log the error and terminate the application with a descriptive message
    Console.Error.WriteLine($"FATAL: {ex.Message}");
    Environment.Exit(1);
    return; // Unreachable, but satisfies the compiler
}

builder.Services.AddSingleton(environmentConfig);

// -----------------------------------------------------------
// 2. Configure AWS services via DI
// -----------------------------------------------------------
var awsRegion = RegionEndpoint.GetBySystemName(environmentConfig.AwsRegion);

builder.Services.AddSingleton<IAmazonDynamoDB>(_ =>
    new AmazonDynamoDBClient(awsRegion));

builder.Services.AddSingleton<IAmazonS3>(_ =>
    new AmazonS3Client(awsRegion));

// -----------------------------------------------------------
// 2b. Register DynamoDB repositories
// -----------------------------------------------------------
builder.Services.AddDynamoDbRepositories();

// -----------------------------------------------------------
// 2c. Register application-layer services
// -----------------------------------------------------------
builder.Services.AddApplicationServices();

// -----------------------------------------------------------
// 3. Configure Data Protection with S3 shared storage
// -----------------------------------------------------------
builder.Services.AddSingleton<IXmlRepository>(sp =>
{
    var s3Client = sp.GetRequiredService<IAmazonS3>();
    var logger = sp.GetRequiredService<ILogger<S3XmlRepository>>();
    return new S3XmlRepository(
        s3Client,
        environmentConfig.S3ProductsBucket,
        "data-protection-keys/",
        logger);
});

builder.Services.AddDataProtection()
    .SetApplicationName("ProductManagerAws")
    .Services.ConfigureOptions<DataProtectionKeyManagementOptionsSetup>();

// -----------------------------------------------------------
// 4. Configure cookie authentication
// -----------------------------------------------------------
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.Name = "ProductManagerAws.Auth";
        options.SlidingExpiration = true;
        options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
        options.LoginPath = "/account/login";
        options.LogoutPath = "/account/logout";
        options.AccessDeniedPath = "/access-denied";
        options.Events.OnValidatePrincipal = async context =>
        {
            // Enforce absolute session expiration of 8 hours
            var issuedUtc = context.Properties.IssuedUtc;
            if (issuedUtc.HasValue && DateTimeOffset.UtcNow - issuedUtc.Value > TimeSpan.FromHours(8))
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
        };
    });

builder.Services.AddAuthorization(options =>
{
    // Policy requiring Admin role — for full access (CRUD, user management, audit)
    options.AddPolicy(AuthorizationPolicies.AdminOnly, policy =>
        policy.RequireRole(AppRoles.Admin));

    // Policy requiring any authenticated user with Admin or Viewer role
    options.AddPolicy(AuthorizationPolicies.AdminOrViewer, policy =>
        policy.RequireRole(AppRoles.Admin, AppRoles.Viewer));

    // Default policy: require authenticated user
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

// -----------------------------------------------------------
// 5. Configure MVC and API controllers
// -----------------------------------------------------------
builder.Services.AddControllersWithViews(options =>
{
    // Globally apply anti-CSRF validation for POST, PUT, DELETE requests.
    // This ensures all state-changing requests must include a valid anti-forgery token.
    options.Filters.Add(new Microsoft.AspNetCore.Mvc.AutoValidateAntiforgeryTokenAttribute());
});

// -----------------------------------------------------------
// 6. Configure Swagger (Development only)
// -----------------------------------------------------------
if (builder.Environment.IsDevelopment())
{
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(options =>
    {
        options.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
        {
            Title = "Product Manager AWS API",
            Version = "v1",
            Description = "API interna REST para gerenciamento de produtos"
        });
    });
}

// -----------------------------------------------------------
// 7. Register hosted services
// -----------------------------------------------------------
builder.Services.AddHostedService<InitialAdminSeeder>();

// -----------------------------------------------------------
// Build the application
// -----------------------------------------------------------
var app = builder.Build();

// -----------------------------------------------------------
// Middleware pipeline
// -----------------------------------------------------------

// Correlation ID must be early in the pipeline so all subsequent
// middleware and handlers have access to the correlation ID in logs.
app.UseCorrelationId();

// Global error handling captures unhandled exceptions, logs them with
// the correlation ID and returns appropriate responses (JSON for AJAX,
// redirect for pages). Must come after CorrelationId but before other middleware.
app.UseGlobalErrorHandling();

// Map HTTP status codes to friendly error pages using re-execute
// (preserves original status code). The ErrorController handles routing
// 404 → /not-found, 403 → /access-denied, others → /error.
app.UseStatusCodePagesWithReExecute("/status-code/{0}");

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

// Swagger middleware (Development only)
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "Product Manager AWS API v1");
    });
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Dashboard}/{action=Index}/{id?}");

app.Run();

// Make the implicit Program class public so test projects can access it
public partial class Program { }
