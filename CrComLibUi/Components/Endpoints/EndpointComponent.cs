using CrComLibUi.Api;
using Crestron.SimplSharpPro.DeviceSupport;
using GoblinApplication;
using GoblinApplication.UserInterface;
using goblin_tools.GenericEventArgs;
using goblin_tools.Logging;
using goblin_tools.Logging.LoggingTypes;
using Newtonsoft.Json.Linq;

namespace CrComLibUi.Components.Endpoints;

internal class EndpointComponent(
    BasicTriListWithSmartObject ui,
    UserInterfaceDataContainer uiData,
    IApplicationService appService)
    : BaseComponent(ui, uiData)
{
    private const string GetConfigCommand = "CONFIG";
    private const string UpdateStateCommand = "STATE";

    public override void HandleSerialResponse(string response)
    {
        if (!CheckInitialized(
                nameof(EndpointComponent),
                nameof(HandleSerialResponse))
           ) return;

        var rxObj = MessageFactory.DeserializeMessage(response);
        if (string.IsNullOrEmpty(rxObj.Method))
        {
            Send(MessageFactory.CreateErrorResponse(
                "Invalid message format."), 
                ApiHooks.Endpoints);
            return;
        }

        var method = rxObj.Method.ToUpper();
        if (method == "GET")
        {
            HandleGetRequest(rxObj);
        }
        else
        {
            Send(MessageFactory.CreateErrorResponse(
                    $"HTTP Method '{method}' not supported."),
                ApiHooks.Endpoints);
        }
    }

    public override void Initialize()
    {
        if (Initialized) return;
        GetHandlers.Add(GetConfigCommand, HandleGetConfig);
        appService.EndpointConnectionChanged += AppServiceOnEndpointConnectionChanged;
        Initialized = true;
    }
    
    public override void SendConfig() =>  HandleGetConfig(MessageFactory.CreateGetResponseObject());

    private void HandleGetRequest(ResponseBase rxObj)
    {
        if (GetHandlers.TryGetValue(rxObj.Command.ToUpper(), out var handler))
        {
            handler.Invoke(rxObj);
        }
        else
        {
            Logger.Error(
                LogServiceTypes.Presentation,
                LogDeviceTypes.Endpoint,
                nameof(EndpointComponent),
                $"HandleGetRequest() - Unknown command received: {rxObj.Command}");
			
            SendError($"Unsupported command: {rxObj.Command}", ApiHooks.Endpoints);
        }
    }

    private void HandleGetConfig(ResponseBase rxObj)
    {
         var endpoints = appService.GetAllEndpoints();
        List<EndpointData> endpointDtos = [];
        foreach (var endpoint in endpoints)
        {
            endpointDtos.Add(new EndpointData()
            {
                Id = endpoint.Id,
                Label = endpoint.Label,
                Manufacturer = endpoint.Manufacturer,
                Model = endpoint.Model,
                IsOnline = endpoint.IsOnline
            });
        }

        var message = MessageFactory.CreateGetResponseObject();
        message.Command = GetConfigCommand;
        message.Data["Endpoints"] = JToken.FromObject(endpointDtos);
        Send(message, ApiHooks.Endpoints);
    }
    
    private void AppServiceOnEndpointConnectionChanged(
        object? sender,
        GenericDualEventArgs<string, bool> e)
    {
        var message = MessageFactory.CreateGetResponseObject();
        message.Command = UpdateStateCommand;
        message.Data["Endpoint"] = JToken.FromObject(appService.GetEndpoint(e.Arg1));
        Send(message, ApiHooks.Endpoints);
    }
}