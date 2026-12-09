using VpnManager.Core.Model;

namespace VpnManager.Core.Runtime;

public sealed class WireGuardCommand
{
    public const string WireGuardExecutable = "wg";

    private WireGuardCommand(string executable, IReadOnlyList<string> arguments, string? standardInput)
    {
        Executable = executable;
        Arguments = arguments;
        StandardInput = standardInput;
    }

    public string Executable { get; }

    public IReadOnlyList<string> Arguments { get; }

    public string? StandardInput { get; }

    public static WireGuardCommand ShowInterfaces() => new(WireGuardExecutable, ["show", "interfaces"], null);

    public static WireGuardCommand ShowAll() => new(WireGuardExecutable, ["show"], null);

    public static WireGuardCommand ShowInterface(string name) => new(WireGuardExecutable, ["show", name], null);

    public static WireGuardCommand GeneratePrivateKey() => new(WireGuardExecutable, ["genkey"], null);

    public static WireGuardCommand GeneratePresharedKey() => new(WireGuardExecutable, ["genpsk"], null);

    public static WireGuardCommand DerivePublicKey(SecretKey privateKey)
    {
        ArgumentNullException.ThrowIfNull(privateKey);
        return new WireGuardCommand(WireGuardExecutable, ["pubkey"], privateKey.Reveal());
    }

    public override string ToString() => Arguments.Count == 0
        ? Executable
        : string.Concat(Executable, " ", string.Join(' ', Arguments));
}
