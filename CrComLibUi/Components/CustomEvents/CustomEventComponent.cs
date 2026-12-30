using CrComLibUi.Api;
using Crestron.SimplSharpPro.DeviceSupport;
using GoblinApplication.CustomEvents;
using GoblinApplication.UserInterface;
using goblin_tools.GenericEventArgs;
using goblin_tools.Logging;
using goblin_tools.Logging.LoggingTypes;
using Newtonsoft.Json.Linq;

namespace CrComLibUi.Components.CustomEvents;

internal class CustomEventComponent(
	BasicTriListWithSmartObject ui,
	UserInterfaceDataContainer uiData,
	ICustomEventAppService appService)
	: BaseComponent(ui, uiData)
{
	private const string CommandConfig = "CONFIG";
	private const string CommandState = "STATE";
	private readonly Dictionary<string, CustomEventData> _customEvents = [];

	/// <inheritdoc />
	public override void HandleSerialResponse(string response)
	{
		try
		{
			var message = MessageFactory.DeserializeMessage(response);
			if (message.Method.Equals(string.Empty))
			{
				SendError("Invalid message format.", ApiHooks.Event);
				return;
			}

			switch (message.Method)
			{
				case "GET":
					HandleGetRequests(message);
					break;
				case "POST":
					HandlePostRequests(message);
					break;
				default:
					{
						SendError($"Unsupported method: {message.Method}.", ApiHooks.Event);
						return;
					}
			}
		}
		catch (Exception ex)
		{
			Logger.Error(
				LogServiceTypes.Presentation,
				LogDeviceTypes.UserInterface,
				nameof(CustomEventComponent),
				$"HandleSerialResponse() - {ex.Message}");

			SendServerError(ApiHooks.Event);
		}
	}

	/// <inheritdoc />
	public override void Initialize()
	{
		GetHandlers.Add(CommandConfig, HandleGetConfigRequest);
		PostHandlers.Add(CommandState, HandlePostStateRequest);

		var events = appService.QueryAllCustomEvents();
		foreach (var item in events)
		{
			if (_customEvents.ContainsKey(item.Id))
			{
				Logger.Error(
					LogServiceTypes.Presentation,
					LogDeviceTypes.UserInterface,
					nameof(CustomEventComponent),
					$"AddCustomEvent() - event with ID {item.Id} already exists.");
			}
			else
			{
				_customEvents.Add(item.Id, new CustomEventData()
				{
					Id = item.Id,
					Label = item.Label,
					State = appService.QueryCustomEventState(item.Id)
				});
			}
		}

		appService.CustomEventStateChanged += AppServiceOnCustomEventStateChanged;
		Initialized = true;
	}

	public override void SendConfig()
	{
		var response = MessageFactory.CreateGetResponseObject();
		response.Command = CommandConfig;
		HandleGetConfigRequest(response);
	}

	private void AppServiceOnCustomEventStateChanged(object? sender, GenericSingleEventArgs<string> e)
	{
		Logger.Debug(
			LogServiceTypes.Presentation,
			LogDeviceTypes.UserInterface,
			nameof(CustomEventComponent),
			$"{nameof(AppServiceOnCustomEventStateChanged)}() - Custom event change received with event ID {e.Arg}");


		if (_customEvents.TryGetValue(e.Arg, out var eventData))
		{
			eventData.State = appService.QueryCustomEventState(e.Arg);
			NotifyEventState(eventData);
		}
		else
		{
			Logger.Error(
				LogServiceTypes.Presentation,
				LogDeviceTypes.UserInterface,
				nameof(CustomEventComponent),
				$"UpdateCustomEvent - no event with id {e.Arg}");
		}
	}

	private void HandleGetRequests(ResponseBase responseBase)
	{
		if (GetHandlers.TryGetValue(responseBase.Command, out var handler))
		{
			handler(responseBase);
		}
		else
		{
			SendError($"Unsupported GET command: {responseBase.Command}", ApiHooks.Event);
		}
	}

	private void HandlePostRequests(ResponseBase responseBase)
	{
		if (PostHandlers.TryGetValue(responseBase.Command, out var handler))
		{
			handler(responseBase);
		}
		else
		{
			SendError($"Unsupported POST command: {responseBase.Command}", ApiHooks.Event);
		}
	}

	private void HandleGetConfigRequest(ResponseBase responseBase)
	{
		try
		{
			var message = MessageFactory.CreateGetResponseObject();
			message.Command = CommandConfig;
			message.Data["Events"] = JToken.FromObject(_customEvents.Values.ToList());

			Logger.Debug(
				LogServiceTypes.Presentation,
				LogDeviceTypes.UserInterface,
				nameof(CustomEventComponent),
				$"{nameof(HandleGetConfigRequest)}() - Sending message with {_customEvents.Count} events.");

			Send(message, ApiHooks.Event);
		}
		catch (Exception e)
		{
			Logger.Error(
				LogServiceTypes.Presentation,
				LogDeviceTypes.UserInterface,
				nameof(CustomEventComponent),
				$"HandleGetConfigRequest() - {e.Message}");

			SendServerError(ApiHooks.Event);
		}
	}

	private void HandlePostStateRequest(ResponseBase responseBase)
	{
		try
		{
			var id = responseBase.Data.Value<string>("Id");
			var state = responseBase.Data.Value<bool>("State");
			if (string.IsNullOrEmpty(id) || !responseBase.Data.ContainsKey("State"))
			{
				SendError("Invalid POST event state: - missing Id or State.", ApiHooks.Event);
				return;
			}

			appService.ChangeCustomEventState(id, state);
		}
		catch (Exception e)
		{
			Logger.Error(
				LogServiceTypes.Presentation,
				LogDeviceTypes.UserInterface,
				nameof(CustomEventComponent),
				$"HandleGetConfigRequest() -  {e.Message}");

			SendServerError(ApiHooks.Event);
		}
	}

	private void NotifyEventState(CustomEventData eventData)
	{
		Logger.Debug(
			LogServiceTypes.Presentation,
			LogDeviceTypes.UserInterface,
			nameof(CustomEventComponent),
			$"{nameof(NotifyEventState)}() - Id = {eventData.Id}, state = {eventData.State}");

		try
		{
			var message = MessageFactory.CreateGetResponseObject();
			message.Command = CommandState;
			message.Data["Id"] = eventData.Id;
			message.Data["State"] = eventData.State;
			Send(message, ApiHooks.Event);
		}
		catch (Exception e)
		{
			Logger.Error(
				LogServiceTypes.Presentation,
				LogDeviceTypes.UserInterface,
				nameof(CustomEventComponent),
				$"HandleGetConfigRequest() - {e.Message}.");
			SendServerError(ApiHooks.Event);
		}
	}
}