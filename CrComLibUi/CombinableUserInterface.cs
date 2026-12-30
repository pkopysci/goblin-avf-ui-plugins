using System.Text.RegularExpressions;
using CrComLibUi.Api;
using CrComLibUi.Components.CombinableControl;
using CrComLibUi.Components.RoomInfo;
using CrComLibUi.Components.Security;
using goblin_tools.Logging;
using goblin_tools.Logging.LoggingTypes;

namespace CrComLibUi;

public class CombinableUserInterface : CrComLibUserInterface
{
    private const string RoomIdPattern = @"rid:(?<id>.*)";

    public override void Initialize()
    {
        Logger.Debug(
            LogServiceTypes.UiPlugin,
            LogDeviceTypes.UserInterface,
            nameof(CombinableUserInterface),
            "Initialize()"
        );

        base.Initialize();
    }

    private protected override void CreateComponents()
    {
        if (_ui == null || _uiData == null || _appService == null)
        {
            Logger.Error(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                Id,
                "CreateComponents() - ui, uiData, or appService has not been set.");

            return;
        }

        var combineComponent = new CombinableComponent(_ui, _uiData, _appService);
        _uiComponents.Add(combineComponent);
        _apiHandlerActions.Add((uint)ApiHooks.Combinable, combineComponent.HandleSerialResponse);

        base.CreateComponents();

        // replace the default room info component
        var oldComponent = FindComponent<RoomInfoComponent>();
        if (oldComponent != null)
        {
            _uiComponents.Remove(oldComponent);
            _apiHandlerActions.Remove((uint)ApiHooks.RoomConfig);
            (oldComponent as IDisposable)?.Dispose();
        }

        var newComponent = new CombinableRoomInfoComponent(
            _ui,
            _uiData,
            _appService,
            FindComponent<SecurityComponent>(),
            FindRoomId()
        );

        _uiComponents.Add(newComponent);
        _apiHandlerActions.Add((uint)ApiHooks.RoomConfig, newComponent.HandleSerialResponse);
    }

    private string FindRoomId()
    {
        if (_uiData == null) return string.Empty;

        foreach (var tag in _uiData.Tags)
        {
            var match = Regex.Match(tag, RoomIdPattern);
            if (match.Success)
            {
                return match.Groups["id"].Value;
            }
        }

        Logger.Warn(
            LogServiceTypes.UiPlugin,
            LogDeviceTypes.UserInterface,
            nameof(CombinableUserInterface),
            $"{nameof(FindRoomId)}() - no tag matching pattern '{RoomIdPattern}' was found."
        );

        return string.Empty;
    }
}