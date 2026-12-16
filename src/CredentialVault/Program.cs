using CredentialVault;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

using var logger = builder.AddVaultLogging();

if (logger == null)
{
    return 1;
}

var stage = "protection key and certificate configuration";

try
{
    var protectionSection = builder.Configuration.GetSection("Protection");
    var protection = new ProtectionSettings(
        directory: protectionSection["Directory"],
        backup: protectionSection["Backup"],
        certificate: protectionSection["Certificate"],
        password: protectionSection["Password"],
        masterKey: protectionSection["MasterKey"]);

    using var envelope = Protection.OpenMasterKey(protection, out var certificate);
    builder.Services.AddSingleton(certificate);
    builder.Services.AddVaultProtection(protection.KeyDirectory, protection.BackupDirectory, envelope);

    stage = "SQL connection configuration";
    var connection = VaultConnection.Configure(
        builder.Configuration.GetConnectionString("Vault"),
        builder.Environment.IsDevelopment());
    builder.Services.AddDbContext<VaultDb>(options => options.UseSqlServer(connection));

    stage = "identity configuration";
    builder.Services.AddSingleton(TimeProvider.System);
    builder.Services.AddHttpContextAccessor();

    builder.Services.AddIdentity<AppUser, IdentityRole<Guid>>(options =>
    {
        options.SignIn.RequireConfirmedEmail = true;
        options.User.RequireUniqueEmail = true;
        options.Password.RequiredLength = 12;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    }).AddEntityFrameworkStores<VaultDb>().AddDefaultTokenProviders();
    builder.Services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.Zero);

    builder.Services.ConfigureApplicationCookie(options =>
    {
        options.LoginPath = "/Auth/Login";
        options.Cookie.Name = "__Host-CredentialVault";
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.ExpireTimeSpan = TimeSpan.FromMinutes(15);

        options.Events.OnValidatePrincipal = async context =>
        {
            var signIn = context.HttpContext.RequestServices.GetRequiredService<SignInManager<AppUser>>();
            var user = await signIn.ValidateSecurityStampAsync(context.Principal);

            if (user == null || user.IsDisabled || user.DeletedDate.HasValue || !user.EmailConfirmed)
            {
                context.RejectPrincipal();

                return;
            }

            context.HttpContext.Items[typeof(AppUser)] = user;
            context.ShouldRenew = true;
        };

        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;

            return Task.CompletedTask;
        };

        options.Events.OnRedirectToLogin = context =>
        {
            if (context.Request.Method == "GET")
            {
                context.Response.Redirect(context.Request.Cookies.ContainsKey(options.Cookie.Name)
                    ? "/Auth/Login?idle=true"
                    : "/Auth/Login");
            }
            else
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            }

            return Task.CompletedTask;
        };
    });

    builder.Services.Configure<CookieAuthenticationOptions>(
        IdentityConstants.TwoFactorRememberMeScheme,
        options => options.Cookie.SecurePolicy = CookieSecurePolicy.Always);

    builder.Services.AddAuthorizationBuilder().AddPolicy(
        "Admin",
        policy => policy.RequireAuthenticatedUser().RequireAssertion(async authorizationContext =>
            authorizationContext.Resource is HttpContext context
            && authorizationContext.User.Identity?.IsAuthenticated == true
            && await context.RequestServices.GetRequiredService<VaultAccess>().IsAdminAsync()));

    builder.Services.AddRazorPages(options => options.Conventions.AuthorizeFolder("/"));

    stage = "account and mail configuration";
    builder.AddVaultAccounts();

    builder.Services.AddScoped<VaultAccess>();
    builder.Services.AddScoped<CredentialService>();
    builder.Services.AddScoped<CredentialQueries>();
    builder.Services.AddScoped<CredentialOwnerQueries>();
    builder.Services.AddScoped<AdministrationQueries>();
    builder.Services.AddScoped<MemberQueries>();
    builder.Services.AddScoped<AuditQueries>();
    builder.Services.AddScoped<AdministrationService>();
    builder.Services.AddScoped<TeamService>();
    builder.Services.AddScoped<AuditLog>();
    builder.Services.AddScoped<Bootstrap>();
    builder.Services.AddScoped<Maintenance>();
    builder.Services.AddHostedService<DailyCleanup>();
    builder.Services.AddSingleton(services => new ReminderHistory(
        protection.KeyDirectory,
        services.GetRequiredService<TimeProvider>()));
    builder.Services.AddHostedService<CertificateMonitor>();
    builder.Services.AddAntiforgery(options => options.Cookie.SecurePolicy = CookieSecurePolicy.Always);

    stage = "web application setup";
    var app = builder.Build();

    stage = "key ring validation";
    KeyRing.Validate(
        app.Services.GetRequiredService<IKeyManager>(),
        protection.KeyDirectory,
        protection.BackupDirectory);

    app.UseHttpsRedirection();
    app.UseStaticFiles();
    app.UseMiddleware<SafeResponse>();
    app.UseRouting();
    app.UseAuthentication();
    app.UseAuthorization();
    app.MapRazorPages();

    stage = "database startup check";
    await using (var scope = app.Services.CreateAsyncScope())
    {
        await scope.ServiceProvider.GetRequiredService<CredentialQueries>().EnvironmentsAsync();

        stage = "initial administrator invitations";
        await scope.ServiceProvider.GetRequiredService<Bootstrap>().InitializeAsync();
    }

    stage = "web host";
    app.Lifetime.ApplicationStarted.Register(() => logger.Information("Credential Vault is ready."));
    app.Lifetime.ApplicationStopping.Register(() => logger.Information("Credential Vault is stopping."));

    await app.RunAsync();
}
catch (Exception exception)
{
    logger.Fatal("Credential Vault failed during {Stage} ({Reason}).", stage, VaultLogging.FailureReason(exception));

    return 1;
}

return 0;
