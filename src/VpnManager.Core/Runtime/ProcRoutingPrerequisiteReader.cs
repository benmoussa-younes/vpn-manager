using System.Globalization;
using VpnManager.Core.Storage;

namespace VpnManager.Core.Runtime;

public sealed class ProcRoutingPrerequisiteReader : IRoutingPrerequisiteReader
{
    private const string SrcValidMarkPath = "/proc/sys/net/ipv4/conf/all/src_valid_mark";
    private const string RpFilterPath = "/proc/sys/net/ipv4/conf/all/rp_filter";

    private readonly IConfigFileSystem _fileSystem;

    public ProcRoutingPrerequisiteReader(IConfigFileSystem fileSystem)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        _fileSystem = fileSystem;
    }

    public RoutingPrerequisite? Read() =>
        TryReadInt(SrcValidMarkPath, out var srcValidMark) && TryReadInt(RpFilterPath, out var rpFilter)
            ? new RoutingPrerequisite(srcValidMark, rpFilter)
            : null;

    private bool TryReadInt(string path, out int value)
    {
        value = 0;
        var read = _fileSystem.ReadAllText(path);
        return read.TryGetValue(out var text)
            && int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }
}
