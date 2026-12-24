using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SimpleMarketplace.Data;
using SimpleMarketplace.Models;

namespace SimpleMarketplace.Tests;

internal sealed class TestDatabase : IAsyncDisposable
{
    private readonly SqliteConnection _connection;

    private TestDatabase(SqliteConnection connection)
    {
        _connection = connection;
        Options = new DbContextOptionsBuilder<MarketplaceDbContext>()
            .UseSqlite(connection)
            .Options;
        Factory = new TestDbContextFactory(Options);
    }

    public DbContextOptions<MarketplaceDbContext> Options { get; }
    public IDbContextFactory<MarketplaceDbContext> Factory { get; }
    public SqliteConnection Connection => _connection;

    public static async Task<TestDatabase> CreateAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var database = new TestDatabase(connection);
        await using var dbContext = await database.Factory.CreateDbContextAsync();
        await dbContext.Database.EnsureCreatedAsync();
        return database;
    }

    public MarketplaceDbContext CreateContext() => new(Options);

    public async Task AddUserAsync(string id, string email)
    {
        await using var dbContext = CreateContext();
        dbContext.Users.Add(new ApplicationUser
        {
            Id = id,
            UserName = email,
            NormalizedUserName = email.ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            FullName = email
        });
        await dbContext.SaveChangesAsync();
    }

    public async Task<int> AddStoreAsync(string ownerId, string? name = null)
    {
        await using var dbContext = CreateContext();
        var store = new Store
        {
            OwnerId = ownerId,
            Name = name ?? $"Store {ownerId}",
            Description = "Test store"
        };
        dbContext.Stores.Add(store);
        await dbContext.SaveChangesAsync();
        return store.Id;
    }

    public async ValueTask DisposeAsync() => await _connection.DisposeAsync();
}

internal sealed class TestDbContextFactory(
    DbContextOptions<MarketplaceDbContext> options)
    : IDbContextFactory<MarketplaceDbContext>
{
    public MarketplaceDbContext CreateDbContext() => new(options);

    public Task<MarketplaceDbContext> CreateDbContextAsync(
        CancellationToken cancellationToken = default) =>
        Task.FromResult(CreateDbContext());
}

internal sealed class TestAuthenticationStateProvider : AuthenticationStateProvider
{
    private readonly string? _userId;
    private readonly string[] _roles;

    public TestAuthenticationStateProvider(string? userId, params string[] roles)
    {
        _userId = userId;
        _roles = roles;
    }

    public override Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        var identity = string.IsNullOrWhiteSpace(_userId)
            ? new ClaimsIdentity()
            : new ClaimsIdentity(
                new[] { new Claim(ClaimTypes.NameIdentifier, _userId) }
                    .Concat(_roles.Select(role => new Claim(ClaimTypes.Role, role))),
                authenticationType: "Test");

        return Task.FromResult(new AuthenticationState(new ClaimsPrincipal(identity)));
    }
}
