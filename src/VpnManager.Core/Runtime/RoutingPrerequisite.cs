namespace VpnManager.Core.Runtime;

public sealed record RoutingPrerequisite(int SrcValidMark, int RpFilter)
{
    public bool IsSatisfied => RpFilter == 0 || SrcValidMark == 1;

    public string Remediation => IsSatisfied
        ? "the machine is ready for a full tunnel"
        : "install the VPN Manager package, or set net.ipv4.conf.all.src_valid_mark=1";
}
