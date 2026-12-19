using MediQueue.Appointment.Api.Bootstrap;
using MediQueue.Infrastructure.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace MediQueue.IntegrationTests.Authentication;

public sealed class AdminPasswordResetCommandTests
{
    [Fact]
    public void Reset_command_is_recognized_as_a_bootstrap_command()
    {
        Assert.True(BootstrapCommandRunner.IsBootstrapCommand(
            ["--reset-admin-password", "--email", "admin@example.test"]));
    }

    [Fact]
    public async Task Reset_command_is_rejected_outside_development()
    {
        var bootstrapper = new FakeIdentityBootstrapper();
        using ServiceProvider services = CreateServices(Environments.Production, bootstrapper);
        var terminal = new FakeBootstrapTerminal(isInteractive: true, []);

        int exitCode = await BootstrapCommandRunner.RunAsync(
            services,
            ["--reset-admin-password", "--email", "admin@example.test"],
            terminal);

        Assert.Equal(1, exitCode);
        Assert.Equal(0, bootstrapper.ResetCalls);
        Assert.Contains(terminal.Errors, message => message.Contains("Development", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Reset_command_requires_matching_hidden_password_entries()
    {
        string first = Guid.NewGuid().ToString("N");
        string second = Guid.NewGuid().ToString("N");
        var bootstrapper = new FakeIdentityBootstrapper();
        using ServiceProvider services = CreateServices(Environments.Development, bootstrapper);
        var terminal = new FakeBootstrapTerminal(isInteractive: true, [first, second]);

        int exitCode = await BootstrapCommandRunner.RunAsync(
            services,
            ["--reset-admin-password", "--email", "admin@example.test"],
            terminal);

        Assert.Equal(1, exitCode);
        Assert.Equal(0, bootstrapper.ResetCalls);
        Assert.Contains(terminal.Errors, message => message.Contains("không khớp", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Reset_command_invokes_only_password_reset_for_existing_admin_path()
    {
        const string email = "admin@example.test";
        string password = Guid.NewGuid().ToString("N");
        var bootstrapper = new FakeIdentityBootstrapper();
        using ServiceProvider services = CreateServices(Environments.Development, bootstrapper);
        var terminal = new FakeBootstrapTerminal(isInteractive: true, [password, password]);

        int exitCode = await BootstrapCommandRunner.RunAsync(
            services,
            ["--reset-admin-password", "--email", email],
            terminal);

        Assert.Equal(0, exitCode);
        Assert.Equal(1, bootstrapper.ResetCalls);
        Assert.Equal(0, bootstrapper.InitializeRolesCalls);
        Assert.Equal(0, bootstrapper.CreateAdminCalls);
        Assert.Equal(email, bootstrapper.ResetEmail);
        Assert.Equal(password, bootstrapper.ResetPassword);
    }

    private static ServiceProvider CreateServices(
        string environmentName,
        IIdentityBootstrapper bootstrapper)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IHostEnvironment>(new TestHostEnvironment(environmentName));
        services.AddSingleton(bootstrapper);
        return services.BuildServiceProvider();
    }

    private sealed class FakeIdentityBootstrapper : IIdentityBootstrapper
    {
        public int InitializeRolesCalls { get; private set; }

        public int CreateAdminCalls { get; private set; }

        public int ResetCalls { get; private set; }

        public string? ResetEmail { get; private set; }

        public string? ResetPassword { get; private set; }

        public Task<IdentityBootstrapResult> InitializeRolesAsync(
            CancellationToken cancellationToken = default)
        {
            InitializeRolesCalls++;
            return Task.FromResult(IdentityBootstrapResult.Success(false, "Roles unchanged."));
        }

        public Task<IdentityBootstrapResult> CreateInitialAdminAsync(
            string email,
            string password,
            CancellationToken cancellationToken = default)
        {
            CreateAdminCalls++;
            return Task.FromResult(IdentityBootstrapResult.Success(true, "Admin created."));
        }

        public Task<IdentityBootstrapResult> ResetAdminPasswordAsync(
            string email,
            string newPassword,
            CancellationToken cancellationToken = default)
        {
            ResetCalls++;
            ResetEmail = email;
            ResetPassword = newPassword;
            return Task.FromResult(IdentityBootstrapResult.Success(true, "Password reset."));
        }
    }

    private sealed class FakeBootstrapTerminal(
        bool isInteractive,
        IEnumerable<string> passwords) : IBootstrapTerminal
    {
        private readonly Queue<string> passwordQueue = new(passwords);

        public bool IsInteractive { get; } = isInteractive;

        public List<string> Errors { get; } = [];

        public void Write(string value)
        {
        }

        public void WriteLine(string value)
        {
        }

        public void WriteErrorLine(string value) => Errors.Add(value);

        public string ReadMaskedPassword() => passwordQueue.Dequeue();
    }

    private sealed class TestHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;

        public string ApplicationName { get; set; } = "MediQueue.Tests";

        public string ContentRootPath { get; set; } = Path.GetTempPath();

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
