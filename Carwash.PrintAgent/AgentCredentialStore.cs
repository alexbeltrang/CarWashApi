using System.Security.Cryptography;
using System.Text;

namespace Carwash.PrintAgent;

public interface IAgentCredentialStore
{
    string Load();
    void Save(string token);
}

public sealed class AgentCredentialStore : IAgentCredentialStore
{
    private readonly string path = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CarWash", "PrintAgent", "credential.bin");

    public string Load()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("PRINT_AGENT_WINDOWS_REQUIRED");
        if (!File.Exists(path)) throw new FileNotFoundException("PRINT_AGENT_CREDENTIAL_NOT_CONFIGURED", path);
        var protectedBytes = File.ReadAllBytes(path);
        var tokenBytes = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser);
        return Encoding.UTF8.GetString(tokenBytes);
    }

    public void Save(string token)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("PRINT_AGENT_WINDOWS_REQUIRED");
        if (string.IsNullOrWhiteSpace(token)) throw new ArgumentException("PRINT_AGENT_CREDENTIAL_INVALID", nameof(token));
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        var protectedBytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(token), null, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(path, protectedBytes);
    }
}
