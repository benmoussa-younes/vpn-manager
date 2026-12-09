using Core.Results;
using VpnManager.Core.Model;

namespace VpnManager.Core.Runtime;

public interface IWireGuardRuntimeInspector
{
    Task<Result<IReadOnlyList<string>>> ListInterfaceNamesAsync(CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<WireGuardInterface>>> ListInterfacesAsync(CancellationToken cancellationToken = default);

    Task<Result<WireGuardInterface>> GetInterfaceAsync(string name, CancellationToken cancellationToken = default);

    Task<Result<SecretKey>> GeneratePrivateKeyAsync(CancellationToken cancellationToken = default);

    Task<Result<SecretKey>> GeneratePresharedKeyAsync(CancellationToken cancellationToken = default);

    Task<Result<string>> DerivePublicKeyAsync(SecretKey privateKey, CancellationToken cancellationToken = default);
}

public sealed class WireGuardRuntimeInspector : IWireGuardRuntimeInspector
{
    private readonly IWireGuardCommandRunner _runner;

    public WireGuardRuntimeInspector(IWireGuardCommandRunner runner)
    {
        ArgumentNullException.ThrowIfNull(runner);
        _runner = runner;
    }

    public async Task<Result<IReadOnlyList<string>>> ListInterfaceNamesAsync(CancellationToken cancellationToken = default)
    {
        var result = await _runner.RunAsync(WireGuardCommand.ShowInterfaces(), cancellationToken).ConfigureAwait(false);
        return result.TryGetValue(out var output)
            ? WireGuardShowParser.ParseInterfaceNames(output.StandardOutput)
            : Result<IReadOnlyList<string>>.Failure(result.Error);
    }

    public async Task<Result<IReadOnlyList<WireGuardInterface>>> ListInterfacesAsync(CancellationToken cancellationToken = default)
    {
        var result = await _runner.RunAsync(WireGuardCommand.ShowAll(), cancellationToken).ConfigureAwait(false);
        return result.TryGetValue(out var output)
            ? WireGuardShowParser.ParseInterfaces(output.StandardOutput)
            : Result<IReadOnlyList<WireGuardInterface>>.Failure(result.Error);
    }

    public async Task<Result<WireGuardInterface>> GetInterfaceAsync(string name, CancellationToken cancellationToken = default)
    {
        var result = await _runner.RunAsync(WireGuardCommand.ShowInterface(name), cancellationToken).ConfigureAwait(false);
        if (!result.TryGetValue(out var output))
        {
            return Result<WireGuardInterface>.Failure(result.Error);
        }

        var parsed = WireGuardShowParser.ParseInterfaces(output.StandardOutput);
        if (!parsed.TryGetValue(out var interfaces))
        {
            return Result<WireGuardInterface>.Failure(parsed.Error);
        }

        if (interfaces.Count == 0)
        {
            return Result<WireGuardInterface>.Failure(WireGuardErrors.InterfaceNotFound(name));
        }

        var match = interfaces.FirstOrDefault(item => string.Equals(item.Name, name, StringComparison.Ordinal));
        return Result<WireGuardInterface>.Success(match ?? interfaces[0]);
    }

    public Task<Result<SecretKey>> GeneratePrivateKeyAsync(CancellationToken cancellationToken = default) =>
        GenerateKeyAsync(WireGuardCommand.GeneratePrivateKey(), cancellationToken);

    public Task<Result<SecretKey>> GeneratePresharedKeyAsync(CancellationToken cancellationToken = default) =>
        GenerateKeyAsync(WireGuardCommand.GeneratePresharedKey(), cancellationToken);

    public async Task<Result<string>> DerivePublicKeyAsync(SecretKey privateKey, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(privateKey);

        var result = await _runner.RunAsync(WireGuardCommand.DerivePublicKey(privateKey), cancellationToken).ConfigureAwait(false);
        if (!result.TryGetValue(out var output))
        {
            return Result<string>.Failure(result.Error);
        }

        var publicKey = output.StandardOutput.Trim();
        return Validation.WireGuardKey.IsValid(publicKey)
            ? Result<string>.Success(publicKey)
            : Result<string>.Failure(WireGuardErrors.KeyGenerationFailed("wg pubkey did not produce a 32-byte base64 key."));
    }

    private async Task<Result<SecretKey>> GenerateKeyAsync(WireGuardCommand command, CancellationToken cancellationToken)
    {
        var result = await _runner.RunAsync(command, cancellationToken).ConfigureAwait(false);
        if (!result.TryGetValue(out var output))
        {
            return Result<SecretKey>.Failure(result.Error);
        }

        var key = output.StandardOutput.Trim();

        return Validation.WireGuardKey.IsValid(key)
            ? Result<SecretKey>.Success(SecretKey.FromValue(key))
            : Result<SecretKey>.Failure(WireGuardErrors.KeyGenerationFailed($"{command} did not produce a 32-byte base64 key."));
    }
}
