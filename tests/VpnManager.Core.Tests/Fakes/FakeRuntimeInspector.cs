using Core.Results;
using VpnManager.Core.Model;
using VpnManager.Core.Runtime;

namespace VpnManager.Core.Tests.Fakes;

internal sealed class FakeWireGuardRuntimeInspector : IWireGuardRuntimeInspector
{
    internal List<string> InterfaceNames { get; } = [];

    internal Dictionary<string, WireGuardInterface> Interfaces { get; } = new(StringComparer.Ordinal);

    internal CoreError? NamesError { get; set; }

    internal CoreError? LiveError { get; set; }

    internal string DerivedPublicKey { get; set; } = TestData.DerivedPublicKey;

    internal CoreError? DeriveError { get; set; }

    internal SecretKey GeneratedPrivateKey { get; set; } = SecretKey.FromValue(TestData.InterfacePrivateKey);

    internal CoreError? GenerateError { get; set; }

    internal List<SecretKey> DerivedFrom { get; } = [];

    public Task<Result<IReadOnlyList<string>>> ListInterfaceNamesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(NamesError is null
            ? Result<IReadOnlyList<string>>.Success(InterfaceNames.ToArray())
            : Result<IReadOnlyList<string>>.Failure(NamesError));

    public Task<Result<IReadOnlyList<WireGuardInterface>>> ListInterfacesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<IReadOnlyList<WireGuardInterface>>.Success(Interfaces.Values.ToArray()));

    public Task<Result<WireGuardInterface>> GetInterfaceAsync(string name, CancellationToken cancellationToken = default)
    {
        if (LiveError is not null)
        {
            return Task.FromResult(Result<WireGuardInterface>.Failure(LiveError));
        }

        return Task.FromResult(Interfaces.TryGetValue(name, out var value)
            ? Result<WireGuardInterface>.Success(value)
            : Result<WireGuardInterface>.Failure(WireGuardErrors.InterfaceNotFound(name)));
    }

    public Task<Result<SecretKey>> GeneratePrivateKeyAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(GenerateError is null
            ? Result<SecretKey>.Success(GeneratedPrivateKey)
            : Result<SecretKey>.Failure(GenerateError));

    public Task<Result<SecretKey>> GeneratePresharedKeyAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(GenerateError is null
            ? Result<SecretKey>.Success(GeneratedPrivateKey)
            : Result<SecretKey>.Failure(GenerateError));

    public Task<Result<string>> DerivePublicKeyAsync(SecretKey privateKey, CancellationToken cancellationToken = default)
    {
        DerivedFrom.Add(privateKey);
        return Task.FromResult(DeriveError is null
            ? Result<string>.Success(DerivedPublicKey)
            : Result<string>.Failure(DeriveError));
    }
}
