using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;
using Momentum.Components;
using Momentum.Models;
using Momentum.Services;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

// Bind to cloud platform PORT when hosted inside containers (Render, Railway, Fly.io)
var cloudPort = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(cloudPort) &&
    string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")))
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{cloudPort}");
}

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents(options =>
    {
        options.DetailedErrors = builder.Environment.IsDevelopment();
    });

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "Momentum.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.LoginPath = "/login";
        options.LogoutPath = "/api/auth/logout";
        options.ExpireTimeSpan = TimeSpan.FromDays(14);
        options.SlidingExpiration = true;
        options.Events = new CookieAuthenticationEvents
        {
            OnValidatePrincipal = async context =>
            {
                var rawId = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                var auth = context.HttpContext.RequestServices.GetRequiredService<IAuthService>();
                if (!Guid.TryParse(rawId, out var userId) || await auth.GetUserByIdAsync(userId) is null)
                {
                    context.RejectPrincipal();
                    await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                }
            }
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();

// Momentum application services (uses Supabase Postgres when configured, otherwise in-memory fallback)
var supabaseConnection = builder.Configuration.GetConnectionString("Supabase")
    ?? builder.Configuration["SUPABASE_DB_URL"];
var usePostgres = !string.IsNullOrWhiteSpace(supabaseConnection);

if (usePostgres)
{
    builder.Services.AddSingleton<WorkspaceStateNotifier>();
    builder.Services.AddSingleton<PostgresDatabase>();
    builder.Services.AddSingleton<IAuthService, PostgresAuthService>();
    builder.Services.AddScoped<ITaskRepository, PostgresTaskRepository>();
}
else
{
    builder.Services.AddSingleton<InMemoryDataStore>();
    builder.Services.AddSingleton<IAuthService, InMemoryAuthService>();
    builder.Services.AddScoped<ITaskRepository, InMemoryTaskRepository>();
}

builder.Services.AddSingleton<SupabaseOptions>();
builder.Services.AddSingleton<TaskRecommendationService>();
builder.Services.AddSingleton<SmartTaskHelper>();
builder.Services.AddScoped<CurrentUserService>();
builder.Services.AddScoped<FocusTimerService>();
builder.Services.AddScoped<FocusAudioService>();
builder.Services.AddScoped<AppUiStateService>();

var app = builder.Build();

app.Services.GetRequiredService<SupabaseOptions>().ValidatePublicAnonKey(app.Logger);

if (usePostgres)
{
    await app.Services.GetRequiredService<PostgresDatabase>().InitializeAsync();
}

app.UseForwardedHeaders();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
if (string.IsNullOrWhiteSpace(cloudPort))
{
    app.UseHttpsRedirection();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

// Cookie-backed Auth API endpoints (called via fetch from browser so cookies commit cleanly outside SignalR)
app.MapPost("/api/auth/login", async (HttpContext ctx, LoginRequest req, IAuthService auth) =>
{
    if (ctx.Request.Headers["X-Momentum-Auth"] != "1")
        return Results.BadRequest(new AuthApiResponse(false, "Invalid request origin."));

    var (succeeded, error, user) = await auth.AuthenticateAsync(req.Email, req.Password);
    if (!succeeded || user is null)
        return Results.BadRequest(new AuthApiResponse(false, error ?? "Sign in failed."));

    await SignInUserAsync(ctx, user, req.RememberMe);
    return Results.Ok(new AuthApiResponse(true, null));
});

app.MapPost("/api/auth/register", HandleRegistrationAsync);
app.MapPost("/api/auth/signup", HandleRegistrationAsync);

app.MapPost("/api/auth/profile", async (HttpContext ctx, UpdateProfileRequest req, IAuthService auth) =>
{
    if (ctx.Request.Headers["X-Momentum-Auth"] != "1")
        return Results.BadRequest(new AuthApiResponse(false, "Invalid request origin."));

    var rawId = ctx.User.FindFirstValue(ClaimTypes.NameIdentifier);
    if (!Guid.TryParse(rawId, out var userId))
        return Results.Unauthorized();

    var updated = await auth.UpdateProfileAsync(userId, req.FullName);
    if (updated is null)
        return Results.BadRequest(new AuthApiResponse(false, "Please enter a valid display name."));

    await SignInUserAsync(ctx, updated);
    return Results.Ok(new AuthApiResponse(true, null));
}).RequireAuthorization();

app.MapPost("/api/auth/logout", async (HttpContext ctx) =>
{
    if (ctx.Request.Headers["X-Momentum-Auth"] != "1")
        return Results.BadRequest(new AuthApiResponse(false, "Invalid request origin."));

    await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Ok(new AuthApiResponse(true, null));
});

app.MapGet("/healthz", async (IServiceProvider sp) =>
{
    if (!usePostgres)
    {
        return Results.Ok(new { status = "healthy", database = "memory" });
    }

    try
    {
        var db = sp.GetRequiredService<PostgresDatabase>();
        await using var conn = await db.DataSource.OpenConnectionAsync();
        await using var cmd = new NpgsqlCommand("select 1;", conn);
        await cmd.ExecuteScalarAsync();
        return Results.Ok(new { status = "healthy", database = "postgres" });
    }
    catch
    {
        return Results.Json(new { status = "unhealthy", database = "postgres" }, statusCode: 503);
    }
});

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

static async Task<IResult> HandleRegistrationAsync(
    HttpContext ctx,
    SignupRequest req,
    IAuthService auth)
{
    if (ctx.Request.Headers["X-Momentum-Auth"] != "1")
        return Results.BadRequest(new AuthApiResponse(false, "Invalid request origin."));

    var (succeeded, error, user) = await auth.RegisterAsync(req.FullName, req.Email, req.Password, req.DailyGoalMinutes);
    if (!succeeded || user is null)
        return Results.BadRequest(new AuthApiResponse(false, error ?? "Registration failed."));

    await SignInUserAsync(ctx, user, isPersistent: true);
    return Results.Ok(new AuthApiResponse(true, null));
}

static async Task SignInUserAsync(HttpContext ctx, AppUser user, bool isPersistent = true)
{
    var claims = new List<Claim>
    {
        new(ClaimTypes.NameIdentifier, user.Id.ToString()),
        new(ClaimTypes.Email, user.Email),
        new(ClaimTypes.Name, user.FullName)
    };

    var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
    var principal = new ClaimsPrincipal(identity);
    var authProperties = isPersistent
        ? new AuthenticationProperties
        {
            IsPersistent = true,
            ExpiresUtc = DateTimeOffset.UtcNow.AddDays(14)
        }
        : new AuthenticationProperties
        {
            IsPersistent = false
        };

    await ctx.SignInAsync(
        CookieAuthenticationDefaults.AuthenticationScheme,
        principal,
        authProperties);
}

internal sealed record LoginRequest(string Email, string Password, bool RememberMe = true);
internal sealed record SignupRequest(string FullName, string Email, string Password, int DailyGoalMinutes = 120);
internal sealed record UpdateProfileRequest(string FullName);
internal sealed record AuthApiResponse(bool Ok, string? Error);
