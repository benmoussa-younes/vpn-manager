using Core.Results;

namespace VpnManager.Core.State;

public interface IApplicationStateStore
{
    Result<ApplicationState> Load();

    Result<string> Save(ApplicationState state);

}
