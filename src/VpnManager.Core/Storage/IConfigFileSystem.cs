using Core.Results;

namespace VpnManager.Core.Storage;

public interface IConfigFileSystem
{
    bool FileExists(string path);

    bool DirectoryExists(string path);

    bool CreateDirectory(string path);

    Result<IReadOnlyList<string>> ListFileNames(string directory);

    Result<string> ReadAllText(string path);

    Result<string> WriteAllText(string path, string contents);

    Result<string> DeleteFile(string path);
}
