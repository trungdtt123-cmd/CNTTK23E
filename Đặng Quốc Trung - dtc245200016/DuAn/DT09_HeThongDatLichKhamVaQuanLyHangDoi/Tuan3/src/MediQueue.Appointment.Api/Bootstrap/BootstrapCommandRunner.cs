using MediQueue.Infrastructure.Identity;

namespace MediQueue.Appointment.Api.Bootstrap;

public static class BootstrapCommandRunner
{
    private const string RolesCommand = "--bootstrap-roles";
    private const string AdminCommand = "--bootstrap-admin";
    private const string ResetAdminPasswordCommand = "--reset-admin-password";

    public static bool IsBootstrapCommand(string[] args) =>
        args.Contains(RolesCommand, StringComparer.Ordinal) ||
        args.Contains(AdminCommand, StringComparer.Ordinal) ||
        args.Contains(ResetAdminPasswordCommand, StringComparer.Ordinal);

    public static Task<int> RunAsync(IServiceProvider services, string[] args) =>
        RunAsync(services, args, SystemBootstrapTerminal.Instance);

    public static async Task<int> RunAsync(
        IServiceProvider services,
        string[] args,
        IBootstrapTerminal terminal)
    {
        ArgumentNullException.ThrowIfNull(terminal);

        if (args.Contains(ResetAdminPasswordCommand, StringComparer.Ordinal))
        {
            return await ResetAdminPasswordAsync(services, args, terminal);
        }

        using IServiceScope scope = services.CreateScope();
        IIdentityBootstrapper bootstrapper =
            scope.ServiceProvider.GetRequiredService<IIdentityBootstrapper>();

        IdentityBootstrapResult roleResult = await bootstrapper.InitializeRolesAsync();
        terminal.WriteLine(roleResult.Message);
        if (!roleResult.Succeeded || !args.Contains(AdminCommand, StringComparer.Ordinal))
        {
            return roleResult.Succeeded ? 0 : 1;
        }

        string? email = GetOption(args, "--email");
        if (string.IsNullOrWhiteSpace(email) || !terminal.IsInteractive)
        {
            terminal.WriteErrorLine(
                "Bootstrap Admin yêu cầu --email và terminal tương tác để nhập mật khẩu ẩn.");
            return 1;
        }

        string password = ReadPassword(terminal, "Mật khẩu Admin: ");
        string confirmation = ReadPassword(terminal, "Nhập lại mật khẩu: ");

        if (!string.Equals(password, confirmation, StringComparison.Ordinal))
        {
            terminal.WriteErrorLine("Mật khẩu xác nhận không khớp.");
            return 1;
        }

        IdentityBootstrapResult adminResult =
            await bootstrapper.CreateInitialAdminAsync(email.Trim(), password);
        terminal.WriteLine(adminResult.Message);
        return adminResult.Succeeded ? 0 : 1;
    }

    private static async Task<int> ResetAdminPasswordAsync(
        IServiceProvider services,
        string[] args,
        IBootstrapTerminal terminal)
    {
        IHostEnvironment environment = services.GetRequiredService<IHostEnvironment>();
        if (!environment.IsDevelopment())
        {
            terminal.WriteErrorLine(
                "Reset mật khẩu Admin chỉ được phép trong môi trường Development local.");
            return 1;
        }

        string? email = GetOption(args, "--email");
        if (string.IsNullOrWhiteSpace(email) || !terminal.IsInteractive)
        {
            terminal.WriteErrorLine(
                "Reset mật khẩu Admin yêu cầu --email và terminal tương tác để nhập mật khẩu ẩn.");
            return 1;
        }

        string password = ReadPassword(terminal, "Mật khẩu Admin mới: ");
        string confirmation = ReadPassword(terminal, "Nhập lại mật khẩu mới: ");
        if (!string.Equals(password, confirmation, StringComparison.Ordinal))
        {
            terminal.WriteErrorLine("Mật khẩu xác nhận không khớp.");
            return 1;
        }

        using IServiceScope scope = services.CreateScope();
        IIdentityBootstrapper bootstrapper =
            scope.ServiceProvider.GetRequiredService<IIdentityBootstrapper>();

        IdentityBootstrapResult result =
            await bootstrapper.ResetAdminPasswordAsync(email.Trim(), password);
        terminal.WriteLine(result.Message);
        return result.Succeeded ? 0 : 1;
    }

    private static string? GetOption(string[] args, string name)
    {
        int index = Array.FindIndex(args, item => string.Equals(item, name, StringComparison.Ordinal));
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    private static string ReadPassword(IBootstrapTerminal terminal, string prompt)
    {
        terminal.Write(prompt);
        string password = terminal.ReadMaskedPassword();
        terminal.WriteLine(string.Empty);
        return password;
    }
}

public interface IBootstrapTerminal
{
    bool IsInteractive { get; }

    void Write(string value);

    void WriteLine(string value);

    void WriteErrorLine(string value);

    string ReadMaskedPassword();
}

internal sealed class SystemBootstrapTerminal : IBootstrapTerminal
{
    public static SystemBootstrapTerminal Instance { get; } = new();

    public bool IsInteractive => !Console.IsInputRedirected;

    public void Write(string value) => Console.Write(value);

    public void WriteLine(string value) => Console.WriteLine(value);

    public void WriteErrorLine(string value) => Console.Error.WriteLine(value);

    public string ReadMaskedPassword()
    {
        var password = new System.Text.StringBuilder();
        while (true)
        {
            ConsoleKeyInfo key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                return password.ToString();
            }

            if (key.Key == ConsoleKey.Backspace && password.Length > 0)
            {
                password.Length--;
            }
            else if (!char.IsControl(key.KeyChar))
            {
                password.Append(key.KeyChar);
            }
        }
    }
}
