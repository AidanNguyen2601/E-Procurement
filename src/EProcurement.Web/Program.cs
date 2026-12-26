using Microsoft.AspNetCore.DataProtection;
using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// ---------- Database (SQL Server) ----------
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<EProcurement.Web.Infrastructure.ConcurrencyInterceptor>();
builder.Services.AddSingleton<EProcurement.Web.Infrastructure.AuditInterceptor>();
builder.Services.AddDbContext<EProcDbContext>((sp, options) =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("EProcConnection"), sql => sql.UseCompatibilityLevel(160))   // SQL Server 2022
        .AddInterceptors(sp.GetRequiredService<EProcurement.Web.Infrastructure.ConcurrencyInterceptor>(), sp.GetRequiredService<EProcurement.Web.Infrastructure.AuditInterceptor>())
        .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.CoreEventId.PossibleIncorrectRequiredNavigationWithQueryFilterInteractionWarning)));

// ---------- Authentication: cookie + role ----------
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.LoginPath = "/Account/Login";
        o.LogoutPath = "/Account/Logout";
        o.AccessDeniedPath = "/Account/AccessDenied";
        o.ExpireTimeSpan = TimeSpan.FromHours(8);
        o.SlidingExpiration = true;
        o.Events.OnValidatePrincipal = EProcurement.Web.Infrastructure.UserLifecycle.ValidateSessionAsync;   // khóa / hạ quyền có hiệu lực ngay
    })
    .AddCookie(EProcurement.Web.Infrastructure.PortalAuth.Scheme, o =>
    {
        o.Cookie.Name = ".EProc.Vendor";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.LoginPath = "/PortalAccount/Login";
        o.LogoutPath = "/PortalAccount/Logout";
        o.AccessDeniedPath = "/PortalAccount/Login";
        o.ExpireTimeSpan = TimeSpan.FromHours(4);
        o.SlidingExpiration = true;
    })
    // Ứng dụng điện thoại: mã Bearer, chỉ áp cho /api/mobile
    .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, EProcurement.Web.Infrastructure.MobileAuthHandler>(EProcurement.Web.Infrastructure.MobileAuthHandler.SchemeName, null);

// ---------- SSO (OpenID Connect) – tùy chọn, bật bằng Sso:Enabled ----------
builder.Services.Configure<EProcurement.Web.Infrastructure.SsoOptions>(builder.Configuration.GetSection("Sso"));
var sso = builder.Configuration.GetSection("Sso").Get<EProcurement.Web.Infrastructure.SsoOptions>() ?? new();
if (sso.Enabled)
{
    builder.Services.AddAuthentication()
        .AddCookie("External", o => { o.Cookie.Name = ".EProc.External"; o.ExpireTimeSpan = TimeSpan.FromMinutes(10); })
        .AddOpenIdConnect("Sso", o =>
        {
            o.SignInScheme = "External";
            o.Authority = sso.Authority; o.ClientId = sso.ClientId; o.ClientSecret = sso.ClientSecret;
            o.ResponseType = "code"; o.UsePkce = true; o.CallbackPath = "/signin-oidc"; o.SignedOutCallbackPath = "/signout-callback-oidc";
            o.Scope.Clear(); o.Scope.Add("openid"); o.Scope.Add("profile"); o.Scope.Add("email");
            o.GetClaimsFromUserInfoEndpoint = true; o.SaveTokens = false; o.MapInboundClaims = false;
        });
}

// Mặc định mọi trang đều yêu cầu đăng nhập (trừ [AllowAnonymous])
// Cổng NCC (controller Portal*) dùng cookie riêng – không áp yêu cầu đăng nhập nội bộ
builder.Services.AddControllersWithViews(o =>
{
    var policy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
    o.Conventions.Add(new EProcurement.Web.Infrastructure.InternalAuthConvention(new AuthorizeFilter(policy)));
    o.Filters.Add<EProcurement.Web.Infrastructure.RolePermissionFilter>(); // Thiết lập → phân quyền theo vai trò
    o.Filters.Add<EProcurement.Web.Infrastructure.ConcurrencyExceptionFilter>();
    o.Filters.Add<EProcurement.Web.Infrastructure.InventoryLockFilter>();       // ghi vào kỳ kho đã khóa sổ → thông báo / 409   // xung đột ghi đồng thời → thông báo thân thiện / 409
    o.ModelMetadataDetailsProviders.Add(new EProcurement.Web.Infrastructure.ViValidationMetadataProvider());   // thông báo kiểm tra dữ liệu mặc định bằng tiếng Việt
    EProcurement.Web.Infrastructure.ViValidationMetadataProvider.ConfigureBinding(o.ModelBindingMessageProvider);
}).AddDataAnnotationsLocalization(o => o.DataAnnotationLocalizerProvider = (_, f) => f.Create(typeof(EProcurement.Web.Infrastructure.I18n)));
builder.Services.AddSingleton<Microsoft.AspNetCore.Mvc.DataAnnotations.IValidationAttributeAdapterProvider, EProcurement.Web.Infrastructure.ViValidationAdapterProvider>();
// Song ngữ Việt – Anh: từ điển trong I18n.En; chỉ đổi ngôn ngữ hiển thị, định dạng số / ngày giữ kiểu Việt Nam
builder.Services.AddSingleton<Microsoft.Extensions.Localization.IStringLocalizerFactory, EProcurement.Web.Infrastructure.DictionaryStringLocalizerFactory>();
builder.Services.AddSingleton<EProcurement.Web.Infrastructure.Localizer>();

// Lưu khóa mã hóa cookie ra thư mục (volume Docker) để restart container không bị đăng xuất
var keysPath = builder.Configuration["DataProtection:KeysPath"];
if (!string.IsNullOrWhiteSpace(keysPath))
{
    builder.Services.AddDataProtection()
        .PersistKeysToFileSystem(new DirectoryInfo(keysPath))
        .SetApplicationName("EProcurement");
}

// ---------- Services ----------
builder.Services.Configure<EProcurement.Web.Infrastructure.ProcurementSettings>(builder.Configuration.GetSection("Procurement"));
builder.Services.AddScoped<IPasswordHasher<AppUser>, PasswordHasher<AppUser>>();
builder.Services.AddScoped<IPasswordHasher<VendorUser>, PasswordHasher<VendorUser>>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.Reporting.StandardReports>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.CatalogService>();
builder.Services.Configure<EProcurement.Web.Infrastructure.NotificationSettings>(builder.Configuration.GetSection("Notifications"));
builder.Services.AddScoped<EProcurement.Web.Infrastructure.NotificationService>();
builder.Services.Configure<EProcurement.Web.Infrastructure.PushSettings>(builder.Configuration.GetSection("Push"));
builder.Services.AddSingleton<EProcurement.Web.Infrastructure.IPushTransport, EProcurement.Web.Infrastructure.FcmTransport>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.PushService>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.IMailTransport, EProcurement.Web.Infrastructure.SmtpMailTransport>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.VendorMailService>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.GlobalSearchService>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.BudgetService>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.AccountingExportService>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.GlossaryService>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.DashboardService>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.ApprovalDecisions>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.WithholdingService>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.SlaService>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.ApprovalMatrix>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.SealingService>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.FinanceService>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.SignatureService>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.PrivacyService>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.CashFlowService>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.KraljicService>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.CaSignatureService>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.IInvoiceDocumentReader, EProcurement.Web.Infrastructure.ClaudeInvoiceReader>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.UiThemeService>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.SettingsStore>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.CurrentEntity>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.ICurrentEntity>(sp => sp.GetRequiredService<EProcurement.Web.Infrastructure.CurrentEntity>());
builder.Services.AddScoped<EProcurement.Web.Infrastructure.TwoFactorService>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.PackageProgressService>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.PackageActualsService>();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.BackupService>();
if (builder.Configuration.GetValue("Database:AutoBackup", false)) builder.Services.AddHostedService<EProcurement.Web.Infrastructure.BackupWorker>();
builder.Services.AddHealthChecks().AddCheck<EProcurement.Web.Infrastructure.ReadinessCheck>("ready", tags: new[] { "ready" });
// Nhật ký dạng JSON (mỗi dòng một sự kiện) cho môi trường chạy thật – gom log tập trung dễ hơn
if (builder.Configuration.GetValue("Logging:Json", false))
{
    builder.Logging.ClearProviders();
    builder.Logging.AddJsonConsole(o => { o.IncludeScopes = true; o.TimestampFormat = "yyyy-MM-dd HH:mm:ss "; });
}
builder.Services.AddScoped<Microsoft.AspNetCore.Authentication.IClaimsTransformation, EProcurement.Web.Infrastructure.DelegationClaimsTransformation>();
builder.Services.AddHttpClient("webhooks", c => c.Timeout = TimeSpan.FromSeconds(15)).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<EProcurement.Web.Infrastructure.WebhookService>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.ChannelService>();
if (builder.Configuration.GetValue("Channels:Enabled", true)) builder.Services.AddHostedService<EProcurement.Web.Infrastructure.ChannelWorker>();
if (builder.Configuration.GetValue("Webhooks:Enabled", true)) builder.Services.AddHostedService<EProcurement.Web.Infrastructure.WebhookWorker>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.PrScheduleService>();
builder.Services.AddScoped<EProcurement.Web.Infrastructure.ApprovalFlowService>();
if (builder.Configuration.GetValue("Notifications:BackgroundEnabled", true))
{
    builder.Services.AddHostedService<EProcurement.Web.Infrastructure.NotificationWorker>();
    builder.Services.AddSingleton<EProcurement.Web.Infrastructure.PushKick>();
    builder.Services.AddHostedService<EProcurement.Web.Infrastructure.PushDispatcher>();
}

// REST API: tối đa 120 request / phút / API key
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("api", ctx => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
        ctx.Request.Headers["X-Api-Key"].ToString(),
        _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1) }));
    // Đăng nhập từ ứng dụng điện thoại: giới hạn theo địa chỉ máy, thêm vào khóa tài khoản sau nhiều lần sai
    o.AddPolicy("mobile-login", ctx => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseMiddleware<EProcurement.Web.Infrastructure.RequestHardeningMiddleware>(); // mã yêu cầu, header an toàn, cảnh báo yêu cầu chậm / 5xx
app.UseStaticFiles();
// Ngôn ngữ hiển thị theo cookie (cờ Việt / Anh); chỉ đổi UI culture, không đổi định dạng số / ngày khi nhập liệu
app.Use(async (ctx, next) =>
{
    System.Globalization.CultureInfo.CurrentUICulture = ctx.Request.Cookies[EProcurement.Web.Infrastructure.I18n.CookieName] == EProcurement.Web.Infrastructure.I18n.EnCode
        ? EProcurement.Web.Infrastructure.I18n.EnCulture : EProcurement.Web.Infrastructure.I18n.ViCulture;
    await next();
});
app.UseMiddleware<EProcurement.Web.Infrastructure.EnglishHtmlMiddleware>(); // dịch HTML khi chọn tiếng Anh
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<EProcurement.Web.Infrastructure.EntityContextMiddleware>(); // pháp nhân đang làm việc (holding)
app.UseMiddleware<EProcurement.Web.Infrastructure.TwoFactorEnforcementMiddleware>(); // vai trò bắt buộc 2FA mà chưa bật → trang bảo mật
app.UseMiddleware<EProcurement.Web.Infrastructure.PasswordChangeEnforcementMiddleware>(); // mật khẩu quá hạn / bị buộc đổi → trang đổi mật khẩu

// Health check không cần đăng nhập: /health/live (tiến trình sống), /health/ready (CSDL, migration, sao lưu)
app.MapHealthChecks("/health/live", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions { Predicate = _ => false, ResponseWriter = EProcurement.Web.Infrastructure.ReadinessCheck.Write });
app.MapHealthChecks("/health/ready", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions { Predicate = r => r.Tags.Contains("ready"), ResponseWriter = EProcurement.Web.Infrastructure.ReadinessCheck.Write,
    ResultStatusCodes = { [Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Degraded] = StatusCodes.Status200OK } });

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

// Tạo database + dữ liệu mẫu ở lần chạy đầu.
// Thử lại nhiều lần vì khi chạy bằng Docker, SQL Server có thể khởi động chậm hơn web app.
if (app.Configuration.GetValue("Database:SeedOnStartup", true))
{
    var retries = app.Configuration.GetValue("Database:StartupRetries", 12);
    for (var attempt = 1; ; attempt++)
    {
        try
        {
            await DbSeeder.SeedAsync(app.Services);
            using (var s0 = app.Services.CreateScope()) await EProcurement.Web.Infrastructure.LegalEntities.EnsureAsync(s0.ServiceProvider.GetRequiredService<EProcDbContext>());
            // Mẫu đánh số chứng từ (Thiết lập → Mã tự sinh)
            using (var scope = app.Services.CreateScope())
                DocNumbers.Rules = await scope.ServiceProvider.GetRequiredService<EProcurement.Web.Infrastructure.SettingsStore>()
                    .GetAsync(EProcurement.Web.Infrastructure.SettingsStore.Numbering, () => new EProcurement.Web.Infrastructure.NumberingSettings());
            break;
        }
        catch (Exception ex) when (attempt < retries)
        {
            app.Logger.LogWarning("Chưa kết nối được database (lần {Attempt}/{Max}): {Message}. Thử lại sau 5 giây...",
                attempt, retries, ex.Message);
            await Task.Delay(TimeSpan.FromSeconds(5));
        }
        catch (Exception ex)
        {
            app.Logger.LogError(ex, "Không khởi tạo được database. Kiểm tra ConnectionStrings:EProcConnection");
            throw;
        }
    }
}

app.Run();
