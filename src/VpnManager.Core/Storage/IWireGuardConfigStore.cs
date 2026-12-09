using Core.Results;

namespace VpnManager.Core.Storage;

public interface IWireGuardConfigStore
{
    string ConfigDirectory { get; }

    string GetConfigPath(string tunnelName);

    Result<IReadOnlyList<string>> ListTunnelNames();

    Result<bool> Exists(string tunnelName);

    Result<string> Read(string tunnelName);

    Result<string> Write(string tunnelName, string configText);

    Result<string> Delete(string tunnelName);

    Result<string> ReadFile(string path);

    Result<bool> FileExists(string path);

    Result<string> WriteFile(string path, string configText);

    Result<string> RemoveFile(string path);
}
