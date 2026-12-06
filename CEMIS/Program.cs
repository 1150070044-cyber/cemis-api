using System.Text;
using CEMIS.Common;
using CEMIS.Models;
using CEMIS.Services.Implementations;
using CEMIS.Services.Interfaces;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using QuestPDF.Infrastructure;

AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
QuestPDF.Settings.License = LicenseType.Community;

var builder = WebApplication.CreateBuilder(args);

// Hỗ trợ cổng động do Render/Docker cấp (biến môi trường PORT) khi chưa đặt ASPNETCORE_URLS.
var renderPort = Environment.GetEnvironmentVariable("PORT");
var aspNetCoreUrls = Environment.GetEnvironmentVariable("ASPNETCORE_URLS");
if (!string.IsNullOrWhiteSpace(renderPort) && string.IsNullOrWhiteSpace(aspNetCoreUrls))
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{renderPort}");
}

// Reverse proxy headers (Render TLS termination -> HTTP nội bộ)
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

// 1. PostgreSQL: hỗ trợ ConnectionStrings__DefaultConnection (key-value) và DATABASE_URL (URI Neon/Render)
var connectionString = DatabaseConnectionHelper.ResolveConnectionString(builder.Configuration);
builder.Services.AddDbContext<CemisDbContext>(options =>
    options.UseNpgsql(connectionString));

builder.Services.AddHttpContextAccessor();

// 2. Đăng ký các Business Services
builder.Services.AddScoped<ICurrentUserAccess, CurrentUserAccess>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IToChucService, ToChucService>();
builder.Services.AddScoped<IHeSoPhatThaiService, HeSoPhatThaiService>();
builder.Services.AddScoped<ICalculationEngineService, CalculationEngineService>();
builder.Services.AddScoped<IDuLieuHoatDongService, DuLieuHoatDongService>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
builder.Services.AddScoped<IBaoCaoService, BaoCaoService>();
builder.Services.AddScoped<IPdfReportService, PdfReportService>();
builder.Services.AddScoped<INguoiDungService, NguoiDungService>();

// 3. Cấu hình JWT Authentication (bắt buộc lấy từ biến môi trường / secret, tối thiểu 32 byte)
var jwtKey = builder.Configuration["Jwt:Key"];
if (string.IsNullOrWhiteSpace(jwtKey) || Encoding.UTF8.GetByteCount(jwtKey) < 32)
    throw new InvalidOperationException("Jwt:Key phải được cấu hình riêng, tối thiểu 32 byte. Không dùng khóa JWT mặc định.");
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "CEMIS_Server";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "CEMIS_Client";

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
    options.SaveToken = false;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
        ValidateIssuer = true,
        ValidIssuer = jwtIssuer,
        ValidateAudience = true,
        ValidAudience = jwtAudience,
        ValidateLifetime = true,
        ClockSkew = TimeSpan.Zero
    };
});

builder.Services.AddAuthorization();

// 4. CORS: cho phép Vercel frontend và localhost phát triển; hỗ trợ mở rộng qua Cors__AllowedOriginsCsv
var configuredOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? Array.Empty<string>();
var csvOrigins = (builder.Configuration["Cors:AllowedOriginsCsv"] ?? string.Empty)
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

var allowedOrigins = configuredOrigins
    .Concat(csvOrigins)
    .Select(o => o.Trim().TrimEnd('/'))
    .Where(o => !string.IsNullOrWhiteSpace(o))
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToArray();

if (allowedOrigins.Length == 0)
{
    allowedOrigins = new[] { "https://cemis-web.vercel.app", "http://localhost:5173" };
}

builder.Services.AddCors(options =>
{
    options.AddPolicy("CemisFrontend", policy =>
    {
        policy.WithOrigins(allowedOrigins)
              .AllowAnyMethod()
              .AllowAnyHeader()
              .WithExposedHeaders("Content-Disposition");
    });
});

builder.Services.AddControllers(options =>
{
    options.Filters.Add<ApiExceptionFilter>();
})
.AddJsonOptions(options =>
{
    options.JsonSerializerOptions.ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;
});

// 5. Cấu hình Swagger với Bearer Token Authorization
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "CEMIS - Carbon Emission Management & Information System API",
        Version = "v1",
        Description = "Hệ thống quản lý, tính toán kiểm kê phát thải Khí nhà kính (GHG) & Báo cáo ESG theo chuẩn ISO 14064-1 & GHG Protocol."
    });

    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "Nhập token theo định dạng: Bearer {your JWT token}",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.ApiKey,
        Scheme = "Bearer"
    });

    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

var app = builder.Build();

app.UseForwardedHeaders();

// Swagger bật mặc định ở Development hoặc khi cấu hình Swagger__Enabled=true
var swaggerEnabled = app.Environment.IsDevelopment()
    || builder.Configuration.GetValue<bool>("Swagger:Enabled");
if (swaggerEnabled)
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "CEMIS API v1");
    });
}

app.UseCors("CemisFrontend");

app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();

// Chỉ tự động chạy patch/seeder ở Development hoặc khi bật tường minh Database__RunStartupSeeder=true
// Tránh tự ý thay đổi schema/dữ liệu trên cơ sở dữ liệu production.
var runStartupSeeder = builder.Configuration.GetValue<bool?>("Database:RunStartupSeeder")
    ?? app.Environment.IsDevelopment();
if (runStartupSeeder)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<CemisDbContext>();
    await CEMIS.Common.DataSeeder.ApplyMigrationsAsync(db);
    await CEMIS.Common.DataSeeder.SeedScope3Async(db);
}

// Health check nhẹ phục vụ Render/Docker (không lộ thông tin nhạy cảm)
app.MapGet("/health", () => Results.Ok(new
{
    status = "ok",
    service = "CEMIS API",
    environment = app.Environment.EnvironmentName,
    utcTime = DateTime.UtcNow
})).AllowAnonymous();

app.MapControllers();

app.Run();
