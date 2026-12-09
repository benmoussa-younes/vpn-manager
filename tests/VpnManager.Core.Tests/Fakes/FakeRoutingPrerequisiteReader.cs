using VpnManager.Core.Runtime;

namespace VpnManager.Core.Tests.Fakes;

internal sealed class FakeRoutingPrerequisiteReader : IRoutingPrerequisiteReader
{
    internal RoutingPrerequisite? Value { get; set; }

    public RoutingPrerequisite? Read() => Value;
}
