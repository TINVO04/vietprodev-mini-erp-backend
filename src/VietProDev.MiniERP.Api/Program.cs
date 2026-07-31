using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using VietProDev.MiniERP.Api.Common.Authorization;
using VietProDev.MiniERP.Api.Common.Middleware;
using VietProDev.MiniERP.Api.Common.OpenApi;
using VietProDev.MiniERP.Api.Common.Responses;
using VietProDev.MiniERP.Api.Common.Validation;
using VietProDev.MiniERP.Api.Data;
using VietProDev.MiniERP.Api.Data.Entities;
using VietProDev.MiniERP.Api.Features.Auth;
using VietProDev.MiniERP.Api.Features.Categories;
using VietProDev.MiniERP.Api.Features.Customers;
using VietProDev.MiniERP.Api.Features.Inventory;
using VietProDev.MiniERP.Api.Features.Jobs;
using VietProDev.MiniERP.Api.Features.Payments;
using VietProDev.MiniERP.Api.Features.Products;
using VietProDev.MiniERP.Api.Features.PurchaseOrders;
using VietProDev.MiniERP.Api.Features.Reports;
using VietProDev.MiniERP.Api.Features.Roles;
using VietProDev.MiniERP.Api.Features.SalesOrders;
using VietProDev.MiniERP.Api.Features.Suppliers;
using VietProDev.MiniERP.Api.Features.Units;
using VietProDev.MiniERP.Api.Features.Users;

var builder = WebApplication.CreateBuilder(args);

var databaseConnectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException(
        "Connection string 'DefaultConnection' is not configured. Use .NET User Secrets or an environment variable.");

var jwtSection = builder.Configuration.GetSection(JwtOptions.SectionName);
var jwtOptions = jwtSection.Get<JwtOptions>()
    ?? throw new InvalidOperationException(
        $"Configuration section '{JwtOptions.SectionName}' is not configured.");
ValidateJwtOptions(jwtOptions);

builder.Services.AddOptions<JwtOptions>()
    .Bind(jwtSection)
    .Validate(options => !string.IsNullOrWhiteSpace(options.Issuer), "JWT issuer is required.")
    .Validate(options => !string.IsNullOrWhiteSpace(options.Audience), "JWT audience is required.")
    .Validate(
        options => Encoding.UTF8.GetByteCount(options.SigningKey) >= JwtOptions.MinimumSigningKeyBytes,
        $"JWT signing key must contain at least {JwtOptions.MinimumSigningKeyBytes} UTF-8 bytes.")
    .Validate(
        options => options.ExpirationMinutes is > 0 and <= JwtOptions.MaximumExpirationMinutes,
        $"JWT expiration must be between 1 and {JwtOptions.MaximumExpirationMinutes} minutes.")
    .ValidateOnStart();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddOptions<ReportOptions>()
    .Bind(builder.Configuration.GetSection(ReportOptions.SectionName))
    .Validate(
        options => options.LowStockThreshold >= 0,
        "Low-stock threshold must be greater than or equal to zero.")
    .Validate(
        options => options.LowStockThreshold <= ReportOptions.MaximumLowStockThreshold,
        "Low-stock threshold exceeds the supported numeric(18,3) range.")
    .Validate(
        options => decimal.Round(options.LowStockThreshold, 3) == options.LowStockThreshold,
        "Low-stock threshold cannot contain more than three decimal places.")
    .ValidateOnStart();
builder.Services.AddOptions<DailySummaryJobOptions>()
    .Bind(builder.Configuration.GetSection(DailySummaryJobOptions.SectionName))
    .Validate(
        options => options.RunAtUtc >= TimeSpan.Zero && options.RunAtUtc < TimeSpan.FromDays(1),
        "Daily summary run time must be within a UTC day.")
    .ValidateOnStart();

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(databaseConnectionString));
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddSingleton<ITokenService, JwtTokenService>();
builder.Services.AddScoped<ICategoryService, CategoryService>();
builder.Services.AddScoped<ICustomerService, CustomerService>();
builder.Services.AddScoped<IInventoryService, InventoryService>();
builder.Services.AddScoped<IDailySummaryService, DailySummaryService>();
builder.Services.AddScoped<IDailySummaryJobRunner, DailySummaryJobRunner>();
builder.Services.AddSingleton<IDailySummaryJobSchedule, DailySummaryJobSchedule>();
builder.Services.AddHostedService<DailySummaryBackgroundService>();
builder.Services.AddScoped<IPaymentService, PaymentService>();
builder.Services.AddScoped<IProductService, ProductService>();
builder.Services.AddScoped<IPurchaseOrderService, PurchaseOrderService>();
builder.Services.AddScoped<IReportService, ReportService>();
builder.Services.AddScoped<IRoleService, RoleService>();
builder.Services.AddScoped<ISalesOrderService, SalesOrderService>();
builder.Services.AddScoped<ISupplierService, SupplierService>();
builder.Services.AddScoped<IUnitService, UnitService>();
builder.Services.AddScoped<IUserRoleService, UserRoleService>();

builder.Services.AddScoped<ValidationActionFilter>();
builder.Services
    .AddControllers(options => options.Filters.Add<ValidationActionFilter>())
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            var errors = context.ModelState
                .Where(entry => entry.Value?.Errors.Count > 0)
                .ToDictionary(
                    entry => entry.Key,
                    entry => entry.Value!.Errors
                        .Select(error => string.IsNullOrWhiteSpace(error.ErrorMessage)
                            ? "The submitted value is invalid."
                            : error.ErrorMessage)
                        .Distinct()
                        .ToArray());

            var response = ApiResponse.FailureResult(
                "One or more validation errors occurred.",
                errors);

            return new BadRequestObjectResult(response);
        };
    });
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(jwtOptions.SigningKey)),
            ValidateLifetime = true,
            RequireExpirationTime = true,
            RequireSignedTokens = true,
            ClockSkew = TimeSpan.Zero,
            NameClaimType = JwtRegisteredClaimNames.Sub,
            RoleClaimType = ClaimTypes.Role
        };
        options.Events = new JwtBearerEvents
        {
            OnChallenge = async context =>
            {
                context.HandleResponse();
                context.Response.Headers.WWWAuthenticate = JwtBearerDefaults.AuthenticationScheme;
                await WriteAuthenticationFailureAsync(
                    context.Response,
                    StatusCodes.Status401Unauthorized,
                    "Authentication is required or the access token is invalid.");
            },
            OnForbidden = async context =>
            {
                await WriteAuthenticationFailureAsync(
                    context.Response,
                    StatusCodes.Status403Forbidden,
                    "You do not have permission to access this resource.");
            }
        };
    });
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(
        AuthorizationPolicies.AdminOnly,
        policy => policy.RequireRole(SystemRoles.Admin));
    options.AddPolicy(
        AuthorizationPolicies.OrderRead,
        policy => policy.RequireRole(
            SystemRoles.Admin,
            SystemRoles.Manager,
            SystemRoles.Staff,
            SystemRoles.Accountant));
    options.AddPolicy(
        AuthorizationPolicies.OrderCreate,
        policy => policy.RequireRole(SystemRoles.Admin, SystemRoles.Staff));
    options.AddPolicy(
        AuthorizationPolicies.OrderApprove,
        policy => policy.RequireRole(SystemRoles.Admin, SystemRoles.Manager));
    options.AddPolicy(
        AuthorizationPolicies.InventoryRead,
        policy => policy.RequireRole(SystemRoles.Admin, SystemRoles.Manager, SystemRoles.Staff));
    options.AddPolicy(
        AuthorizationPolicies.InventoryWrite,
        policy => policy.RequireRole(SystemRoles.Admin, SystemRoles.Staff));
    options.AddPolicy(
        AuthorizationPolicies.PaymentRead,
        policy => policy.RequireRole(SystemRoles.Admin, SystemRoles.Manager, SystemRoles.Accountant));
    options.AddPolicy(
        AuthorizationPolicies.PaymentCreate,
        policy => policy.RequireRole(SystemRoles.Admin, SystemRoles.Accountant));
    options.AddPolicy(
        AuthorizationPolicies.MasterDataRead,
        policy => policy.RequireRole(
            SystemRoles.Admin,
            SystemRoles.Manager,
            SystemRoles.Staff,
            SystemRoles.Accountant));
    options.AddPolicy(
        AuthorizationPolicies.MasterDataWrite,
        policy => policy.RequireRole(SystemRoles.Admin, SystemRoles.Manager));
    options.AddPolicy(
        AuthorizationPolicies.ReportRead,
        policy => policy.RequireRole(SystemRoles.Admin, SystemRoles.Manager, SystemRoles.Accountant));
});
builder.Services.AddValidatorsFromAssemblyContaining<Program>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SupportNonNullableReferenceTypes();
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Enter the JWT access token without the 'Bearer' prefix."
    });
    options.OperationFilter<AuthorizeOperationFilter>();
});

var app = builder.Build();

var swaggerEnabled = app.Environment.IsDevelopment()
    || app.Configuration.GetValue<bool>("Swagger:Enabled");
if (swaggerEnabled)
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseMiddleware<GlobalExceptionMiddleware>();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();

static async Task WriteAuthenticationFailureAsync(
    HttpResponse response,
    int statusCode,
    string message)
{
    if (response.HasStarted)
    {
        return;
    }

    response.StatusCode = statusCode;
    response.ContentType = "application/json";
    await response.WriteAsJsonAsync(
        ApiResponse.FailureResult(message),
        cancellationToken: response.HttpContext.RequestAborted);
}

static void ValidateJwtOptions(JwtOptions options)
{
    if (string.IsNullOrWhiteSpace(options.Issuer))
    {
        throw new InvalidOperationException("JWT issuer is not configured.");
    }

    if (string.IsNullOrWhiteSpace(options.Audience))
    {
        throw new InvalidOperationException("JWT audience is not configured.");
    }

    if (string.IsNullOrWhiteSpace(options.SigningKey)
        || Encoding.UTF8.GetByteCount(options.SigningKey) < JwtOptions.MinimumSigningKeyBytes)
    {
        throw new InvalidOperationException(
            $"JWT signing key must be configured with at least {JwtOptions.MinimumSigningKeyBytes} UTF-8 bytes.");
    }

    if (options.ExpirationMinutes is <= 0 or > JwtOptions.MaximumExpirationMinutes)
    {
        throw new InvalidOperationException(
            $"JWT expiration must be configured between 1 and {JwtOptions.MaximumExpirationMinutes} minutes.");
    }
}

public partial class Program;
