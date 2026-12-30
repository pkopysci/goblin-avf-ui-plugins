using CrComLibUi.Api;
using CrComLibUi.Components.Security;
using Crestron.SimplSharpPro.DeviceSupport;
using GoblinApplication;
using GoblinApplication.UserInterface;
using goblin_tools.Logging;
using goblin_tools.Logging.LoggingTypes;
using Newtonsoft.Json.Linq;

namespace CrComLibUi.Components.RoomInfo;

internal class RoomInfoComponent(
    BasicTriListWithSmartObject ui,
    UserInterfaceDataContainer uiData,
    IApplicationService appService,
    SecurityComponent? securityUi) : BaseComponent(ui, uiData)
{
    protected const string UseStateCommand = "USESTATE";
    protected const string GetConfigCommand = "CONFIG";
    protected const string UiStateCommand = "UISTATE";
    protected const string UiConfigCommand = "UICONFIG";

    protected bool _isSecure;
    protected bool _isTech;
    protected string _systemType = string.Empty;


    /// <inheritdoc/>
    public override void Initialize()
    {
        GetHandlers.Add(UseStateCommand, HandleRequestGetUseState);
        GetHandlers.Add(GetConfigCommand, HandleRequestGetConfig);
        PostHandlers.Add(UseStateCommand, HandleRequestPostUseState);

        _systemType = appService.GetRoomInfo().SystemType;
        _isSecure = UiData.Tags.FindIndex(x => x.Contains("secure")) > -1;
        _isTech = UiData.Tags.FindIndex(x => x.Contains("tech")) > -1;

        appService.SystemStateChanged += AppServiceOnSystemStateChanged;

        Initialized = true;
    }

    /// <inheritdoc/>
    public override void HandleSerialResponse(string response)
    {
        try
        {
            var message = MessageFactory.DeserializeMessage(response);
            if (string.IsNullOrEmpty(message.Command))
            {
                SendError("Invalid message format.", ApiHooks.RoomConfig);
                return;
            }

            switch (message.Method)
            {
                case "GET":
                    HandleGetRequest(message);
                    break;
                case "POST":
                    HandlePostRequest(message);
                    break;
                default:
                    SendError($"Unsupported method: {message.Method}.", ApiHooks.RoomConfig);
                    break;
            }
        }
        catch (Exception ex)
        {
            var errMessage = MessageFactory.CreateErrorResponse($"Invalid message format: {ex.Message}");
            Send(errMessage, ApiHooks.RoomConfig);
        }
    }

    public override void SendConfig()
    {
        var rxObj = MessageFactory.CreateGetResponseObject();
        rxObj.Command = GetConfigCommand;
        HandleRequestGetConfig(rxObj);
    }

    public void UpdateUiStatus(UserInterfaceDataContainer data)
    {
        List<UserInterfaceData> messageData =
        [
            new()
            {
                Id = data.Id,
                IsOnline = data.IsOnline,
                Label = data.Label,
                Model = data.Model,
                Tags = data.Tags
            }
        ];

        var rxObj = MessageFactory.CreateGetResponseObject();
        rxObj.Command = UiStateCommand;
        rxObj.Data["Interfaces"] = JToken.FromObject(messageData);
        Send(rxObj, ApiHooks.RoomConfig);
    }

    private protected virtual void AppServiceOnSystemStateChanged(object? sender, EventArgs e)
    {
        var state = appService.CurrentSystemState;
        JProperty newState = new("UseState", state);
        var command = MessageFactory.CreateGetResponseObject();
        command.Command = UseStateCommand;
        command.Data.Add(newState);
        Send(command, ApiHooks.RoomConfig);

        CheckSecurityLock(state);
    }

    protected void CheckSecurityLock(bool activeState)
    {
        if (_isSecure && !activeState)
        {
            securityUi?.EnableSecurityPasscodeLock();
        }
    }

    private void HandleGetRequest(ResponseBase rxObj)
    {
        if (GetHandlers.TryGetValue(rxObj.Command, out var handler))
        {
            handler.Invoke(rxObj);
        }
        else
        {
            SendError($"Unsupported GET command: {rxObj.Command}", ApiHooks.RoomConfig);
        }
    }

    private void HandlePostRequest(ResponseBase rxObj)
    {
        if (PostHandlers.TryGetValue(rxObj.Command, out var handler))
        {
            handler.Invoke(rxObj);
        }
        else
        {
            SendError($"Unsupported POST command: {rxObj.Command}", ApiHooks.RoomConfig);
        }
    }

    private protected virtual void HandleRequestGetConfig(ResponseBase rxObj)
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
            IsInUse = appService.CurrentSystemState,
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
        Send(configResponse, ApiHooks.RoomConfig);

        // get all UI data from the application service and send it to the front-end.
        var interfaces = appService.GetAllUserInterfaces();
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

    private void HandleRequestGetUseState(ResponseBase rxObj)
    {
        Logger.Debug(
            LogServiceTypes.Presentation,
            LogDeviceTypes.UserInterface,
            nameof(RoomInfoComponent),
            "HandleRequestGetUseState()");


        rxObj.Data.Add(new JProperty("UseState", appService.CurrentSystemState));
        Send(rxObj, ApiHooks.RoomConfig);
    }

    private protected virtual void HandleRequestPostUseState(ResponseBase rxObj)
    {
        Logger.Debug(
            LogServiceTypes.Presentation,
            LogDeviceTypes.UserInterface,
            nameof(RoomInfoComponent),
            "HandleRequestPostUseState()");

        try
        {
            var state = rxObj.Data.Value<bool>("State");

            Logger.Debug(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                nameof(RoomInfoComponent),
                $"HandleRequestPostUseState() - requested change: {state}");

            if (state == appService.CurrentSystemState) return;
            if (state)
            {
                appService.SetActive();
            }
            else
            {
                appService.SetStandby();
            }
        }
        catch (Exception ex)
        {
            Logger.Error(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                nameof(RoomInfoComponent),
                $"HandleRequestPostUseState() - {ex.Message}");

            SendServerError(ApiHooks.RoomConfig);
        }
    }
}