using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

using Testcontainers.PostgreSql;

namespace AcceptanceTests.Infrastructure;

/// <summary>
/// Hosts whichever app is referenced (CA or VSA) in-process against a throwaway Postgres.
/// Only relies on the test contract in spec/requirements.md section 6.
/// </summary>
public sealed class AppFactory : WebApplicationFactory<Web.Api.Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _db = new PostgreSqlBuilder("postgres:17")
        .WithDatabase("room-bookings")
        .WithUsername("postgres")
        .WithPassword("postgres")
        .Build();

    public TestClock Clock { get; } = new(ApiTest.Epoch);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Database", _db.GetConnectionString());

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
        });
    }

    public async Task InitializeAsync()
    {
        await _db.StartAsync();

        // Starting the server applies migrations (Development environment).
        _ = Server;
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _db.DisposeAsync();
    }
}

[CollectionDefinition(nameof(AppCollection))]
public sealed class AppCollection : ICollectionFixture<AppFactory>;
