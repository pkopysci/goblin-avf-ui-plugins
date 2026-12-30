using System.Collections.ObjectModel;
using CrComLibUi.Api;
using CrComLibUi.Components.RoomInfo;
using CrComLibUi.Components.Security;
using Crestron.SimplSharpPro.DeviceSupport;
using GoblinApplication;
using GoblinApplication.UserInterface;
using goblin_tools.GenericEventArgs;
using goblin_tools.Logging;
using goblin_tools.Logging.LoggingTypes;
using Newtonsoft.Json.Linq;

namespace CrComLibUi.Components.CombinableControl;

internal class CombinableRoomInfoComponent : RoomInfoComponent
{
    private readonly ICombinableApplicationService? _combineableApp;
    private readonly IApplicationService? _appService;
    private readonly string _roomId;
    private readonly bool _isPrimaryRoom;

    public CombinableRoomInfoComponent(BasicTriListWithSmartObject ui,
    UserInterfaceDataContainer uiData,
    IApplicationService appService,
    SecurityComponent? securityUi,
    string roomId)
    : base(ui, uiData, appService, securityUi)
    {
        _combineableApp = appService as ICombinableApplicationService;
        _appService = appService;
        _roomId = roomId;
        _isPrimaryRoom = uiData.Tags.Contains("ca:primary");

        if (_combineableApp != null)
        {
            _combineableApp.CombinableRoomUseStateChanged += OnCombinedUseStateChanged;
        }
    }

    private protected override void HandleRequestPostUseState(ResponseBase rxObj)
    {
        if (_combineableApp == null)
        {
            base.HandleRequestPostUseState(rxObj);
            return;
        }

        try
        {
            var state = rxObj.Data.Value<bool>("State");

            Logger.Debug(
                LogServiceTypes.UiPlugin,
                LogDeviceTypes.UserInterface,
                nameof(CombinableRoomInfoComponent),
                $"HandleRequestPostUseState() - requested change for {_roomId}: {state}");

            if (state)
            {
                _combineableApp.SetActiveByRoomId(_roomId);
            }
            else
            {
                _combineableApp.SetStandbyByRoomId(_roomId);
            }
        }
        catch (Exception ex)
        {
            Logger.Error(
                LogServiceTypes.UiPlugin,
                LogDeviceTypes.UserInterface,
                nameof(CombinableRoomInfoComponent),
                $"{nameof(HandleRequestPostUseState)}() - {ex}"
            );

            SendServerError(ApiHooks.RoomConfig);
        }
    }

    private protected override void AppServiceOnSystemStateChanged(object? sender, EventArgs e)
    {
        if (_combineableApp == null)
        {
            base.AppServiceOnSystemStateChanged(sender, e);
            return;
        }

        var currentState = _combineableApp?.GetCombinableRoomUseState(_roomId) ?? false;
        JProperty state = new("UseState", currentState);
        JProperty roomId = new("Id", _roomId);
        var command = MessageFactory.CreateGetResponseObject();
        command.Command = UseStateCommand;
        command.Data.Add(roomId);
        command.Data.Add(state);
        Send(command, ApiHooks.RoomConfig);

        CheckSecurityLock(currentState);
    }

    private protected override void HandleRequestGetConfig(ResponseBase rxObj)
    {
        if (_combineableApp == null)
        {
            base.HandleRequestGetConfig(rxObj);
            return;
        }

        try
        {
            List<MainMenuItem> menuItems = [];
            foreach (var item in UiData.MenuItems)
            {
                menuItems.Add(new MainMenuItem()
                {
                    Id = item.Id,
                    Label = item.Label,
                    Icon = item.Icon,
                    Control = item.Control,
                    Source = item.SourceSelect,
                    Tags = item.Tags,
                });
            }

            var config = new RoomConfigData()
            {
                Model = UiData.Model,
                IsInUse =  _combineableApp.GetCombinableRoomUseState(_roomId), // _appService?.CurrentSystemState ?? false,
                RoomName = UiData.Label,
                UId = UiData.Id,
                HelpNumber = UiData.HelpContact,
                IsSecure = _isSecure,
                IsTech = _isTech,
                RoomType = _systemType,
                DefaultActivity = UiData.DefaultActivity,
                MainMenu = menuItems
            };

            var configResponse = MessageFactory.CreateGetResponseObject();
            configResponse.Command = GetConfigCommand;
            configResponse.Data = JObject.FromObject(config);
            configResponse.Data["RoomId"] = _roomId;
            configResponse.Data["IsPrimary"] = _isPrimaryRoom;
            Send(configResponse, ApiHooks.RoomConfig);

            // get all UI data from the application service and send it to the front-end.
            var interfaces = _appService?.GetAllUserInterfaces();
            if (interfaces == null) return;

            List<UserInterfaceData> interfacesData = [];
            foreach (var ui in interfaces)
            {
                interfacesData.Add(new UserInterfaceData
                {
                    Id = ui.Id,
                    IsOnline = ui.IsOnline,
                    Label = ui.Label,
                    Model = ui.Model,
                    Tags = ui.Tags
                });
            }

            configResponse = MessageFactory.CreateGetResponseObject();
            configResponse.Command = UiConfigCommand;
            configResponse.Data["Interfaces"] = JToken.FromObject(interfacesData);
            Send(configResponse, ApiHooks.RoomConfig);
        }
        catch (Exception ex)
        {
            Logger.Error(
                LogServiceTypes.UiPlugin,
                LogDeviceTypes.UserInterface,
                nameof(CombinableRoomInfoComponent),
                $"{nameof(HandleRequestGetConfig)}() - {ex}"
            );

            SendServerError(ApiHooks.RoomConfig);
        }
    }

    private void OnCombinedUseStateChanged(object? _, GenericSingleEventArgs<string> args)
    {
        if (!_roomId.Equals(args.Arg) || _combineableApp == null) return;

        var currentState = _combineableApp?.GetCombinableRoomUseState(_roomId) ?? false;
        JProperty state = new("UseState", currentState);
        JProperty roomId = new("Id", _roomId);
        var command = MessageFactory.CreateGetResponseObject();
        command.Command = UseStateCommand;
        command.Data.Add(roomId);
        command.Data.Add(state);
        Send(command, ApiHooks.RoomConfig);

        CheckSecurityLock(currentState);
    }
}