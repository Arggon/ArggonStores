using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArggonStores.Api.Middleware;
using ArggonStores.Api.Services;
using ArggonStores.Application.Services;
using ArggonStores.Domain.Configuration;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Extensions;
using MercadoPago.Client.Payment;
using MercadoPago.Client.Preference;
using MercadoPago.Config;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options => options.ListenAnyIP(5000));

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.JsonSerializerOptions.DictionaryKeyPolicy = JsonNamingPolicy.CamelCase;
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

builder.Services.AddCors(options =>
{
    options.AddPolicy("Dev", policy =>
    {
        if (builder.Environment.IsDevelopment())
        {
            policy.AllowAnyOrigin();
        }
        else
        {
            policy.WithOrigins("http://localhost:8080");
        }
        policy.AllowAnyHeader().AllowAnyMethod();
    });
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "JWT Authorization header using the Bearer scheme."
    });
    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("bearer", document)] = []
    });
});

builder.Services.Configure<PosSettings>(builder.Configuration.GetSection("PosSettings"));
builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<PosSettings>>().Value);
builder.Services.AddSingleton(_ => new PaymentClient());
builder.Services.AddScoped(_ => new PreferenceClient());

builder.Services.AddInfrastructure(
    builder.Configuration,
    registerDbContext: !builder.Environment.IsEnvironment("Testing"));

// JWT Authentication - skip in Testing environment
var jwtSecret = builder.Configuration["Jwt:Secret"];
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "ArggonStores";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "ArggonStores";

if (builder.Environment.IsEnvironment("Testing"))
{
    builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = false,
                ValidateAudience = false,
                ValidateLifetime = false,
                ValidateIssuerSigningKey = false,
                SignatureValidator = (token, parameters) => new Microsoft.IdentityModel.JsonWebTokens.JsonWebToken(token)
            };
        });
}
else
{
    if (string.IsNullOrWhiteSpace(jwtSecret))
    {
        throw new InvalidOperationException("Jwt:Secret is not configured.");
    }

    builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                ValidIssuer = jwtIssuer,
                ValidAudience = jwtAudience,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret))
            };
        });
}

builder.Services.AddAuthorization();

// Register AuthService
builder.Services.AddScoped<AuthService>();

// Register ProductService
builder.Services.AddScoped<ProductService>();

// Register StorefrontProductService
builder.Services.AddScoped<StorefrontProductService>();

// Register CartService
builder.Services.AddScoped<CartService>();

// Register OrderService
builder.Services.AddScoped<OrderService>();

// Register PaymentService
builder.Services.AddScoped<PaymentService>();

// Register SaleService
builder.Services.AddScoped<SaleService>();

// Register CategoryService
builder.Services.AddScoped<CategoryService>();

builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<StoreService>();
builder.Services.AddScoped<StoreProductService>();
builder.Services.AddScoped<StoreInventoryService>();
builder.Services.AddScoped<MarketplaceSearchService>();
builder.Services.AddScoped<IStoreProductPriceResolver, StoreProductPriceResolver>();
builder.Services.AddScoped<StoreProductPriceService>();

var mercadoPagoSettings = builder.Configuration.GetSection("PosSettings:MercadoPago");
var envToken = Environment.GetEnvironmentVariable("MERCADOPAGO_ACCESS_TOKEN")
    ?? Environment.GetEnvironmentVariable("PosSettings__MercadoPago__AccessToken");
var configToken = mercadoPagoSettings["AccessToken"];
var mercadoPagoAccessToken = !string.IsNullOrWhiteSpace(envToken) ? envToken : configToken;

if (!string.IsNullOrWhiteSpace(mercadoPagoAccessToken))
{
    MercadoPagoConfig.AccessToken = mercadoPagoAccessToken;
}
else if (!builder.Environment.IsDevelopment() && !builder.Environment.IsEnvironment("Testing"))
{
    throw new InvalidOperationException(
        "MercadoPago AccessToken is not configured. Set MERCADOPAGO_ACCESS_TOKEN environment variable.");
}

var app = builder.Build();

app.UseStaticFiles();
app.UseRouting();
app.UseCors("Dev");
app.UseMiddleware<SubdomainMiddleware>();

app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapControllers();
app.MapFallbackToFile("index.html");

// Seed database on startup (skip in Testing environment)
if (!app.Environment.IsEnvironment("Testing"))
{
    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<PosDbContext>();
    await dbContext.Database.MigrateAsync();
    await DataSeeder.SeedAsync(scope.ServiceProvider);
}

app.Run();

public partial class Program { }
