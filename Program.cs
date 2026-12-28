using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SimpleMarketplace.Components;
using SimpleMarketplace.Data;
using SimpleMarketplace.Models;
using SimpleMarketplace.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Add Product service
builder.Services.AddScoped<ProductService>();
builder.Services.AddScoped<AdminService>();
builder.Services.AddScoped<ProductImageService>();
builder.Services.AddScoped<ProductReviewService>();
builder.Services.AddScoped<SellerService>();
builder.Services.AddScoped<StoreService>();
builder.Services.AddScoped<InventoryService>();
builder.Services.AddScoped<CancellationRequestService>();
builder.Services.AddScoped<ConfirmationEmailSender>();
builder.Services.AddScoped<NotificationService>();

// Add Cart Service
builder.Services.AddScoped<CartService>();

// Add Order Service
builder.Services.AddScoped<OrderService>();

// Add DbContext
builder.Services.AddDbContextFactory<MarketplaceDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services
    .AddIdentityCore<ApplicationUser>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.SignIn.RequireConfirmedEmail = true;
        options.Password.RequiredLength = 8;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = true;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<MarketplaceDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();

builder.Services.AddAuthentication(
    IdentityConstants.ApplicationScheme)
    .AddIdentityCookies();

builder.Services.AddCascadingAuthenticationState();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/login";
    options.LogoutPath = "/logout";
    options.AccessDeniedPath = "/access-denied";
    options.ExpireTimeSpan = TimeSpan.FromHours(2);
    options.SlidingExpiration = true;
});

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var dbContextFactory = scope.ServiceProvider
        .GetRequiredService<IDbContextFactory<MarketplaceDbContext>>();
    await using var dbContext = await dbContextFactory.CreateDbContextAsync();
    await dbContext.Database.MigrateAsync();
}

var adminEmail = app.Configuration["AdminSeed:Email"];
var adminPassword = app.Configuration["AdminSeed:Password"];
if (!string.IsNullOrWhiteSpace(adminEmail) && !string.IsNullOrWhiteSpace(adminPassword))
{
    await using var scope = app.Services.CreateAsyncScope();
    var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
    var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
    const string adminRole = "Admin";

    if (!await roleManager.RoleExistsAsync(adminRole))
    {
        var roleResult = await roleManager.CreateAsync(new IdentityRole(adminRole));
        if (!roleResult.Succeeded)
        {
            throw new InvalidOperationException("Unable to create the administrator role.");
        }
    }

    var adminUser = await userManager.FindByEmailAsync(adminEmail);
    if (adminUser == null)
    {
        adminUser = new ApplicationUser
        {
            UserName = adminEmail,
            Email = adminEmail,
            FullName = "Marketplace Administrator",
            EmailConfirmed = true
        };
        var userResult = await userManager.CreateAsync(adminUser, adminPassword);
        if (!userResult.Succeeded)
        {
            throw new InvalidOperationException(
                $"Unable to create the configured administrator account: {string.Join(" ", userResult.Errors.Select(error => error.Description))}");
        }
    }

    if (!await userManager.IsInRoleAsync(adminUser, adminRole))
    {
        var roleResult = await userManager.AddToRoleAsync(adminUser, adminRole);
        if (!roleResult.Succeeded)
        {
            throw new InvalidOperationException("Unable to assign the administrator role.");
        }
    }
}

app.MapPost("/account/login", async (
    HttpContext context,
    SignInManager<ApplicationUser> signInManager,
    IAntiforgery antiforgery) =>
{
    await antiforgery.ValidateRequestAsync(context);

    var form = await context.Request.ReadFormAsync();

    var email = form["Email"].ToString();
    var password = form["Password"].ToString();

    var result = await signInManager.PasswordSignInAsync(
        email,
        password,
        isPersistent: false,
        lockoutOnFailure: false);

    if (result.Succeeded)
    {
        var returnUrl = form["ReturnUrl"].ToString();
        return Results.LocalRedirect(IsSafeReturnPath(returnUrl) ? returnUrl : "/dashboard");
    }

    var attemptedReturnUrl = form["ReturnUrl"].ToString();
    var query = IsSafeReturnPath(attemptedReturnUrl)
        ? $"&ReturnUrl={Uri.EscapeDataString(attemptedReturnUrl)}"
        : "";
    return Results.LocalRedirect(result.IsNotAllowed
        ? "/login?Error=unconfirmed"
        : $"/login?Error=invalid{query}");

});
app.MapPost("/account/logout", async (
    HttpContext context,
    SignInManager<ApplicationUser> signInManager,
    IAntiforgery antiforgery) =>
{
    await antiforgery.ValidateRequestAsync(context);

    var form = await context.Request.ReadFormAsync();
    await signInManager.SignOutAsync();

    var returnUrl = form["ReturnUrl"].ToString();
    return Results.LocalRedirect(IsSafeReturnPath(returnUrl) ? returnUrl : "/");
});

app.MapGet("/account/inventory/export/{kind}.{format}", async (
    string kind,
    string format,
    HttpContext context,
    InventoryService inventoryService) =>
{
    var xlsx = string.Equals(format, "xlsx", StringComparison.OrdinalIgnoreCase);
    if (!xlsx && !string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase))
        return Results.NotFound();
    var content = string.Equals(kind, "movements", StringComparison.OrdinalIgnoreCase)
        ? await inventoryService.ExportMovementsAsync(false, xlsx, context.User)
        : string.Equals(kind, "current", StringComparison.OrdinalIgnoreCase)
            ? await inventoryService.ExportInventoryAsync(false, xlsx, context.User)
            : null;
    return content == null ? Results.NotFound() : Results.File(content,
        xlsx ? "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" : "text/csv; charset=utf-8",
        $"inventory-{kind}.{format}");
}).RequireAuthorization();

app.MapGet("/admin/inventory/export/{kind}.{format}", async (
    string kind,
    string format,
    HttpContext context,
    InventoryService inventoryService) =>
{
    var xlsx = string.Equals(
        format, "xlsx", StringComparison.OrdinalIgnoreCase);

    if (!xlsx && !string.Equals(
        format, "csv", StringComparison.OrdinalIgnoreCase))
        return Results.NotFound();

    var content = string.Equals(
        kind, "movements", StringComparison.OrdinalIgnoreCase)
        ? await inventoryService.ExportMovementsAsync(
            true, xlsx, context.User)
        : string.Equals(
            kind, "current", StringComparison.OrdinalIgnoreCase)
            ? await inventoryService.ExportInventoryAsync(
                true, xlsx, context.User)
            : null;

    return content == null
        ? Results.NotFound()
        : Results.File(
            content,
            xlsx
                ? "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
                : "text/csv; charset=utf-8",
            $"inventory-{kind}.{format}");
}).RequireAuthorization(policy => policy.RequireRole("Admin"));
static bool IsSafeReturnPath(string? value) =>
    !string.IsNullOrWhiteSpace(value) &&
    Uri.IsWellFormedUriString(value, UriKind.Relative) &&
    value.StartsWith("/", StringComparison.Ordinal) &&
    !value.StartsWith("//", StringComparison.Ordinal) &&
    !value.StartsWith("/\\", StringComparison.Ordinal);

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute(
    "/not-found",
    createScopeForStatusCodePages: true);

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.UseAuthentication();
app.UseAuthorization();

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
