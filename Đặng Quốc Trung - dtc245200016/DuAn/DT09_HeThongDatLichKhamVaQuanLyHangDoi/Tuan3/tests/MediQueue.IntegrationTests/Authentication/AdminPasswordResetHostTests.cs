using System.Diagnostics;
using MediQueue.Appointment.Api;
using MediQueue.Infrastructure;
using MediQueue.Infrastructure.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MediQueue.IntegrationTests.Authentication;

public sealed class AdminPasswordResetHostTests
{
    [Fact]
    public void Identity_registration_resolves_password_reset_token_provider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:MediQueue"] = "Server=localhost;Database=MediQueue;Integrated Security=True;"
            }).Build();
        services.AddMediQueueInfrastructure(configuration);

        using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
        using IServiceScope scope = provider.CreateScope();
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IDataProtectionProvider>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<DataProtectorTokenProvider<ApplicationUser>>());
    }

    [Fact]
    public async Task Isolated_identity_reset_token_validates_and_expires_after_stamp_rotation()
    {
        var registrations = new ServiceCollection();
        registrations.AddLogging();
        registrations.AddDataProtection().UseEphemeralDataProtectionProvider();
        using ServiceProvider services = registrations.BuildServiceProvider();
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = "isolated@example.test",
            Email = "isolated@example.test",
            SecurityStamp = Guid.NewGuid().ToString()
        };
        var store = new IsolatedUserStore();
        using var manager = new UserManager<ApplicationUser>(
            store,
            Options.Create(new IdentityOptions()),
            new PasswordHasher<ApplicationUser>(),
            [], [], new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            new ServiceCollection().BuildServiceProvider(),
            NullLogger<UserManager<ApplicationUser>>.Instance);
        var provider = new DataProtectorTokenProvider<ApplicationUser>(
            services.GetRequiredService<IDataProtectionProvider>(),
            Options.Create(new DataProtectionTokenProviderOptions()),
            NullLogger<DataProtectorTokenProvider<ApplicationUser>>.Instance);

        string token = await provider.GenerateAsync("ResetPassword", manager, user);
        Assert.True(await provider.ValidateAsync("ResetPassword", token, manager, user));
        user.SecurityStamp = Guid.NewGuid().ToString();
        Assert.False(await provider.ValidateAsync("ResetPassword", token, manager, user));
    }

    [Fact]
    public async Task Actual_cli_host_builds_and_rejects_redirected_password_before_database_access()
    {
        string apiAssembly = typeof(ApiApplicationMarker).Assembly.Location;
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        start.ArgumentList.Add(apiAssembly);
        start.ArgumentList.Add("--reset-admin-password");
        start.ArgumentList.Add("--email");
        start.ArgumentList.Add("admin@example.test");
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
        start.Environment["ConnectionStrings__MediQueue"] =
            "Server=localhost;Database=MediQueue;Integrated Security=True;";

        using Process process = Process.Start(start)!;
        process.StandardInput.Close();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        string output = await process.StandardOutput.ReadToEndAsync(timeout.Token);
        string error = await process.StandardError.ReadToEndAsync(timeout.Token);
        await process.WaitForExitAsync(timeout.Token);

        Assert.Equal(1, process.ExitCode);
        Assert.Contains("--email", error, StringComparison.Ordinal);
        Assert.DoesNotContain("IDataProtectionProvider", output + error, StringComparison.Ordinal);
    }
}

internal sealed class IsolatedUserStore : IUserSecurityStampStore<ApplicationUser>
{
    public void Dispose() { }
    public Task<string> GetUserIdAsync(ApplicationUser user, CancellationToken ct) => Task.FromResult(user.Id.ToString());
    public Task<string?> GetUserNameAsync(ApplicationUser user, CancellationToken ct) => Task.FromResult(user.UserName);
    public Task SetUserNameAsync(ApplicationUser user, string? name, CancellationToken ct) { user.UserName = name; return Task.CompletedTask; }
    public Task<string?> GetNormalizedUserNameAsync(ApplicationUser user, CancellationToken ct) => Task.FromResult(user.NormalizedUserName);
    public Task SetNormalizedUserNameAsync(ApplicationUser user, string? name, CancellationToken ct) { user.NormalizedUserName = name; return Task.CompletedTask; }
    public Task<IdentityResult> CreateAsync(ApplicationUser user, CancellationToken ct) => Task.FromResult(IdentityResult.Success);
    public Task<IdentityResult> UpdateAsync(ApplicationUser user, CancellationToken ct) => Task.FromResult(IdentityResult.Success);
    public Task<IdentityResult> DeleteAsync(ApplicationUser user, CancellationToken ct) => Task.FromResult(IdentityResult.Success);
    public Task<ApplicationUser?> FindByIdAsync(string id, CancellationToken ct) => Task.FromResult<ApplicationUser?>(null);
    public Task<ApplicationUser?> FindByNameAsync(string normalizedName, CancellationToken ct) => Task.FromResult<ApplicationUser?>(null);
    public Task SetSecurityStampAsync(ApplicationUser user, string stamp, CancellationToken ct) { user.SecurityStamp = stamp; return Task.CompletedTask; }
    public Task<string?> GetSecurityStampAsync(ApplicationUser user, CancellationToken ct) => Task.FromResult(user.SecurityStamp);
}
