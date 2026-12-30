using System.Text.RegularExpressions;
using CrComLibUi.Api;
using Crestron.SimplSharpPro.AudioDistribution;
using Crestron.SimplSharpPro.DeviceSupport;
using GoblinApplication;
using GoblinApplication.UserInterface;
using goblin_tools.GenericEventArgs;
using goblin_tools.Logging;
using goblin_tools.Logging.LoggingTypes;
using Newtonsoft.Json.Linq;

namespace CrComLibUi.Components.CombinableControl;

internal class CombinableComponent(
    BasicTriListWithSmartObject ui,
    UserInterfaceDataContainer uiData,
    IApplicationService appService) : BaseComponent(ui, uiData)
{
    private const string ConfigCommand = "CONFIG";
    private const string CombineCommand = "COMBINE";

    private ICombinableApplicationService? _combinableApp;

    public override void HandleSerialResponse(string response)
    {
        Logger.Debug(
             LogServiceTypes.UiPlugin,
             LogDeviceTypes.UserInterface,
             nameof(CombinableComponent),
             $"{nameof(HandleSerialResponse)}() - {response}"
        );

        try
        {
            var message = MessageFactory.DeserializeMessage(response);
            if (string.IsNullOrEmpty(message.Command))
            {
                SendError("Command value is missing from message.", ApiHooks.Combinable);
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
                    SendError($"Unsupported method: {message.Method}", ApiHooks.Combinable);
                    break;
            }
        }
        catch (Exception ex)
        {
            var err = MessageFactory.CreateErrorResponse($"Invalid message format: {ex.Message}");
            Send(err, ApiHooks.Combinable);
        }
    }

    public override void Initialize()
    {
        if (appService is not ICombinableApplicationService combinableApp)
        {
            Logger.Error(
                LogServiceTypes.UiPlugin,
                LogDeviceTypes.UserInterface,
                nameof(CombinableComponent),
                $"{nameof(Initialize)}() - application service does not implement {nameof(ICombinableApplicationService)}."
            );

            return;
        }

        GetHandlers.Add(ConfigCommand, HandleGetConfig);
        GetHandlers.Add(CombineCommand, HandleGetCombineState);

        PostHandlers.Add(CombineCommand, HandlePostCombineState);

        _combinableApp = combinableApp;
        _combinableApp.CombinableStateChanged += OnCombinableStateChanged;
    }

    public override void SendConfig()
    {
        var rxObj = MessageFactory.CreateGetResponseObject();
        rxObj.Command = ConfigCommand;
        rxObj.Data = JObject.FromObject(new CombinableConfigData(_combinableApp?.IsCombined ?? false));

        Send(rxObj, ApiHooks.Combinable);
    }

    private void HandleGetRequest(ResponseBase rxObj)
    {
        if (GetHandlers.TryGetValue(rxObj.Command, out var handler))
        {
            handler.Invoke(rxObj);
        }
        else
        {
            SendError($"Unsupported GET command: {rxObj.Command}", ApiHooks.Combinable);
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
            SendError($"Unsupported POST command: {rxObj.Command}", ApiHooks.Combinable);
        }
    }

    private void OnRoomUseChanged(object? sender, GenericSingleEventArgs<string> args)
    {
        Logger.Debug(
             LogServiceTypes.UiPlugin,
             LogDeviceTypes.UserInterface,
             nameof(CombinableComponent),
             $"{nameof(OnRoomUseChanged)}()"
        );

        SendConfig();
    }

    private void OnCombinableStateChanged(object? sender, EventArgs _)
    {
        Logger.Debug(
             LogServiceTypes.UiPlugin,
             LogDeviceTypes.UserInterface,
             nameof(CombinableComponent),
             $"{nameof(OnCombinableStateChanged)}()"
        );

        SendConfig();
    }

    private void HandleGetConfig(ResponseBase rxObj)
    {
        Logger.Debug(
            LogServiceTypes.UiPlugin,
            LogDeviceTypes.UserInterface,
            nameof(CombinableComponent),
            $"{nameof(HandleGetConfig)}()"
        );

        SendConfig();
    }

    private void HandleGetCombineState(ResponseBase rxObj)
    {
        Logger.Debug(
             LogServiceTypes.UiPlugin,
             LogDeviceTypes.UserInterface,
             nameof(CombinableComponent),
             $"{nameof(HandleGetCombineState)}()"
        );

        SendConfig();
    }

    private void HandlePostCombineState(ResponseBase rxObj)
    {
        try
        {
            var newState = rxObj.Data.Value<bool>("State");
            if(newState)
            {
                _combinableApp?.SetCombined();
            }
            else
            {
                _combinableApp?.SetSeparated();
            }
        }
        catch (Exception ex)
        {
            Logger.Error(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                nameof(CombinableComponent),
                $"{nameof(HandlePostCombineState)}() - {ex.Message}");

            SendServerError(ApiHooks.Combinable);
        }
    }
}