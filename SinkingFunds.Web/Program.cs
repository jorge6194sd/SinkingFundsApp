using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SinkingFunds.Application.Abstractions;
using SinkingFunds.Application.Services;
using SinkingFunds.Infrastructure.Adapters;
using SinkingFunds.Infrastructure.Persistence;
using SinkingFunds.Web.Middleware;

var builder = WebApplication.CreateBuilder(args);

string accountConnectionString =
    builder.Configuration.GetConnectionString("IdentityDb")
    ?? throw new InvalidOperationException(
        "Missing connection string 'IdentityDb'.");

builder.Services
    .AddDbContext<IdentityDbContext<IdentityUser>>(options =>
    {
        options.UseSqlite(accountConnectionString, sqlite => sqlite.MigrationsAssembly("SinkingFunds.Web"));
    });

// Previously implemented IdentityDbContext with AccountDbContext but decided to remove unecessary complexity until necessary
builder.Services
    .AddDefaultIdentity<IdentityUser>(options =>
    {
        // Local setup: email confirmation is not configured yet.
        options.SignIn.RequireConfirmedAccount = false;
        options.User.RequireUniqueEmail = true;
    })
    .AddEntityFrameworkStores<IdentityDbContext<IdentityUser>>();

// Budget database.
string connString =
    builder.Configuration.GetConnectionString("SinkingFundsDb")
    ?? throw new InvalidOperationException(
        "Missing connection string 'SinkingFundsDb'.");

builder.Services.AddSingleton<IEnvelopeRepository>(
    _ => new SqliteEnvelopeRepository(connString));
builder.Services.AddScoped<EnvelopeService>();

// Temporarily deny budget access until ownership is implemented.
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("BudgetAccess", policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.RequireAssertion(_ => false);
    });
});

builder.Services.AddControllers();

// Apply the authorization rule (budget access policy) to sinking funds main page - for both viewing and submitting
builder.Services.AddRazorPages(options =>
{
    options.Conventions.AuthorizePage(
        "/EnvelopeUI",
        "BudgetAccess");
}); 

builder.Services.AddOpenApi();

var app = builder.Build();

// Initialize the existing budget tables.
SqliteSchemaInitializer initializer =
    new SqliteSchemaInitializer(connString);

initializer.SchemaVerification();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Translate domain validation exceptions into HTTP responses.
app.UseMiddleware<ApiExceptionMiddleware>();

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

// Apply the authorization (budget access policy) rule to every controller method
app.MapControllers().RequireAuthorization("BudgetAccess");

app.MapRazorPages();

app.Run();