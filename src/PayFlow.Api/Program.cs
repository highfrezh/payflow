using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using PayFlow.Api.Errors;
using PayFlow.Application.Auth;
using PayFlow.Application.Transfers;
using PayFlow.Application.Wallets;
using PayFlow.Infrastructure;
using PayFlow.Infrastructure.Authentication;
using PayFlow.Infrastructure.Identity;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("PayFlowDb")
    ?? throw new InvalidOperationException("Connection string 'PayFlowDb' is not configured.");

// The signing key is a secret. It is NOT in appsettings.json. Locally it comes from user-secrets.
var jwt = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
if (Encoding.UTF8.GetByteCount(jwt.SigningKey) < 32)
{
    throw new InvalidOperationException(
        "Jwt:SigningKey is missing or shorter than 32 characters. Set it with: " +
        "dotnet user-secrets set \"Jwt:SigningKey\" \"<a long random value>\" --project src/PayFlow.Api");
}

builder.Services.AddInfrastructure(connectionString, jwt);

// Use cases.
builder.Services.AddScoped<RegisterUserHandler>();
builder.Services.AddScoped<LoginHandler>();
builder.Services.AddScoped<TransferFundsHandler>();
builder.Services.AddScoped<DepositFundsHandler>();
builder.Services.AddScoped<CreateWalletHandler>();
builder.Services.AddScoped<GetWalletBalanceHandler>();
builder.Services.AddScoped<GetWalletHistoryHandler>();

// Anyone calling a protected endpoint must send "Authorization: Bearer <token>". Each token is checked here.
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false; // keep claim names as written ("sub", "role")
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = "sub",
            RoleClaimType = "role"
        };
    });
builder.Services.AddAuthorization();

builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddOpenApi();

var app = builder.Build();

await AdminSeeder.SeedAsync(app.Services, app.Configuration);

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseAuthentication(); // who are you?
app.UseAuthorization();  // are you allowed?

app.MapControllers();

app.Run();