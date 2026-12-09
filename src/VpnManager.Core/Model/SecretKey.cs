namespace VpnManager.Core.Model;

public sealed class SecretKey : IEquatable<SecretKey>
{
    public static readonly SecretKey Empty = new(string.Empty);

    private readonly string _value;

    private SecretKey(string value) => _value = value;

    public static SecretKey FromValue(string? value) => value is null ? Empty : new SecretKey(value);

    public bool IsEmpty => _value.Length == 0;

    public string Reveal() => _value;

    public bool Equals(SecretKey? other) => other is not null && string.Equals(_value, other._value, StringComparison.Ordinal);

    public override bool Equals(object? obj) => Equals(obj as SecretKey);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(_value);

    public override string ToString() => IsEmpty ? "(none)" : "[redacted]";
}
