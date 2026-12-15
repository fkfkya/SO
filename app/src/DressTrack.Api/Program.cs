using System.Text.Json.Serialization;
using DressTrack.Api;
using DressTrack.Api.Auth;
using DressTrack.Api.Data;
using DressTrack.Api.Domain;
using DressTrack.Api.Endpoints;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

if (args.Contains(ContainerHealthCheck.Argument))
{
    return await ContainerHealthCheck.RunAsync();
}

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);
var isDevelopment = builder.Environment.IsDevelopment();

var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException("ConnectionStrings:Default must be configured");
var signingKey = new SymmetricSecurityKey(
    SecretKeyFactory.Create(builder.Configuration["Jwt:Key"], "Jwt:Key", isDevelopment));
var pickupCodes = new PickupCodes(
    SecretKeyFactory.Create(builder.Configuration["PickupCode:Key"], "PickupCode:Key", isDevelopment));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(signingKey);
builder.Services.AddSingleton(pickupCodes);
builder.Services.AddSingleton<TokenIssuer>();
builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddScoped<ParcelTransitions>();
builder.Services.AddScoped<StorageExpiry>();
if (builder.Configuration.GetValue("StorageExpiry:Enabled", true))
{
    builder.Services.AddHostedService<StorageExpiryWorker>();
}
builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>();
builder.Services.AddProblemDetails();
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
});

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<TimeProvider>((options, clock) =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = TokenIssuer.Issuer,
            ValidAudience = TokenIssuer.Audience,
            IssuerSigningKey = signingKey,
            LifetimeValidator = (notBefore, expires, _, _) =>
                TokenLifetime.IsValid(notBefore, expires, clock.GetUtcNow().UtcDateTime)
        };
    });
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

var app = builder.Build();

app.UseSecurityHeaders();
app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health").AllowAnonymous();
app.MapAuthEndpoints();
app.MapParcelEndpoints();

await InitializeDatabaseAsync(app);
await app.RunAsync();
return 0;

static async Task InitializeDatabaseAsync(WebApplication app)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await DatabaseInitializer.InitializeAsync(db);
    if (app.Configuration.GetValue("Seed:Enabled", false))
    {
        var clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();
        await DevelopmentSeeder.SeedAsync(db, app.Configuration["Seed:Password"] ?? "", clock);
    }
}

public partial class Program;
