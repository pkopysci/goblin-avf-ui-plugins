using Crestron.SimplSharpPro;

namespace AvfRestApi.Tools;

public interface IControlSystemContext
{
    CrestronControlSystem ControlSystem { get; }
}