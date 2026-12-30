using System.Collections.ObjectModel;
using CrComLibUi.Api;
using Crestron.SimplSharpPro.DeviceSupport;
using GoblinApplication.DisplayControl;
using GoblinApplication.UserInterface;
using goblin_tools.GenericEventArgs;
using goblin_tools.Logging;
using goblin_tools.Logging.LoggingTypes;
using Newtonsoft.Json.Linq;

namespace CrComLibUi.Components.VideoControl;



internal class DisplayControlComponent(
	BasicTriListWithSmartObject ui,
	UserInterfaceDataContainer uiData,
	IDisplayControlApp appService)
	: BaseComponent(ui, uiData)
{
	private const string CommandPower = "POWER";
	private const string CommandScreen = "SCREEN";
	private const string CommandInput = "INPUT";
	private const string CommandState = "STATUS";
	private const string CommandConfig = "CONFIG";
	private const string CommandFreeze = "FREEZE";
	private const string CommandBlank = "BLANK";
	private const string CommandChannel = "CHANNEL";

	private readonly List<Display> _displays = [];

	public override void HandleSerialResponse(string response)
	{
		if (!CheckInitialized(
			    "DisplayControlComponent",
			    "HandleSerialResponse")) return;

		var rxObj = MessageFactory.DeserializeMessage(response);
		if (string.IsNullOrEmpty(rxObj.Method))
		{
			Send(MessageFactory.CreateErrorResponse("Invalid message format."), ApiHooks.DisplayChange);
			return;
		}

		var method = rxObj.Method.ToUpper();
		switch (method)
		{
			case "GET":
				HandleGetRequests(rxObj);
				break;
			case "POST":
				HandlePostRequests(rxObj);
				break;
			default:
				Send(MessageFactory.CreateErrorResponse(
						$"HTTP Method '{method}' not supported."),
					ApiHooks.DisplayChange);
				break;
		}
	}

	public override void Initialize()
	{
		Initialized = false;
		SetDisplayData(appService.GetAllDisplayInfo());
		
		GetHandlers.Add(CommandConfig, HandleGetConfigRequest);
		GetHandlers.Add(CommandState, HandleGetStateRequest);
		PostHandlers.Add(CommandInput, HandlePostInputResponse);
		PostHandlers.Add(CommandScreen, HandlePostScreenResponse);
		PostHandlers.Add(CommandPower, HandlePostPowerResponse);
		PostHandlers.Add(CommandBlank, HandlePostBlankResponse);
		PostHandlers.Add(CommandFreeze, HandlePostFreezeResponse);
		PostHandlers.Add(CommandChannel,  HandlePostChannelResponse);
		
		if (_displays.Count == 0)
		{
			Logger.Debug(
				LogServiceTypes.Presentation,
				LogDeviceTypes.UserInterface,
				nameof(DisplayControlComponent),
				"Initialize() - No displays have been added for control.");
			
			return;
		}
		
		appService.DisplayBlankChange += AppServiceOnDisplayBlankChange;
		appService.DisplayFreezeChange += AppServiceOnDisplayFreezeChange;
		appService.DisplayInputChanged += AppServiceOnDisplayInputChanged;
		appService.DisplayPowerChange += AppServiceOnDisplayPowerChange;
		appService.DisplayConnectChange += AppServiceOnDisplayConnectChange;
		Initialized = true;
	}
	
	public override void SendConfig()
	{
		Logger.Debug(
			LogServiceTypes.Presentation,
			LogDeviceTypes.UserInterface,
			nameof(DisplayControlComponent),
			"SendConfig() - - DisplayControlComponent.SendConfig()");

		HandleGetConfigRequest(MessageFactory.CreateGetResponseObject());
	}

	private void SetStationLecternInput(string id)
	{
		if (!CheckInitialized("DisplayControlComponent", "SetStationLecternInput"))
			return;

		var display = FindDisplay("SetStationLecternInput", id);
		if (display == null) return;

		foreach (var input in display.Inputs)
		{
			input.Selected = input.Tags.Contains("lectern");
		}

		SendDisplayStatus(display);
	}

	private void SetStationLocalInput(string id)
	{
		if (!CheckInitialized("DisplayControlComponent", "SetStationLocalInput"))
			return;

		var display = FindDisplay("SetStationLocalInput", id);
		if (display == null) return;

		foreach (var input in display.Inputs)
		{
			input.Selected = input.Tags.Contains("station");
		}

		SendDisplayStatus(display);
	}
	
	private void SetDisplayData(ReadOnlyCollection<DisplayInfoContainer> displayData)
	{
		_displays.Clear();
		foreach (var item in displayData)
		{
			var display = new Display
			{
				Manufacturer = item.Manufacturer,
				Model = item.Model,
				Id = item.Id,
				Label = item.Label,
				Icon = item.Icon,
				Tags = item.Tags,
				IsOnline = item.IsOnline,
				HasScreen = item.HasScreen,
				PowerState = false,
				Blank = false,
				Freeze = false,
				SupportsChannelControls = item.SupportsChannelControls
			};

			foreach (var input in item.Inputs)
			{
				display.Inputs.Add(new DisplayInput
				{
					Id = input.Id,
					Label = input.Label,
					Tags = input.Tags,
					Selected = false,
				});
				
				Logger.Debug(
					LogServiceTypes.Presentation,
					LogDeviceTypes.UserInterface,
					nameof(DisplayControlComponent),
					$"SetDisplayData() - adding display {display.Manufacturer} {display.Model}");
			}

			_displays.Add(display);
		}
	}
	
	private void AppServiceOnDisplayConnectChange(object? sender, GenericDualEventArgs<string, bool> e)
	{
		if (!CheckInitialized("DisplayControlComponent", nameof(AppServiceOnDisplayConnectChange))) return;
		var display = FindDisplay(nameof(AppServiceOnDisplayConnectChange), e.Arg1);
		if (display == null) return;
		display.IsOnline = e.Arg2;
		SendDisplayStatus(display);
	}

	private void AppServiceOnDisplayPowerChange(object? sender, GenericDualEventArgs<string, bool> e)
	{
		if (!CheckInitialized("DisplayControlComponent", "AppServiceOnDisplayPowerChange")) return;
		var display = FindDisplay("UpdateDisplayPower", e.Arg1);
		if (display == null) return;
		display.PowerState = e.Arg2;
		SendDisplayStatus(display);
	}

	private void AppServiceOnDisplayInputChanged(object? sender, GenericSingleEventArgs<string> e)
	{
		var isLectern = appService.DisplayInputLecternQuery(e.Arg);
		if (isLectern)
		{
			SetStationLecternInput(e.Arg);
		}
		else
		{
			SetStationLocalInput(e.Arg);
		}
	}

	private void AppServiceOnDisplayFreezeChange(object? sender, GenericDualEventArgs<string, bool> e)
	{
		if (!CheckInitialized("DisplayControlComponent", "AppServiceOnDisplayFreezeChange"))
			return;

		var display = FindDisplay("UpdateDisplayFreeze", e.Arg1);
		if (display == null) return;

		display.Freeze = e.Arg2;
		SendDisplayStatus(display);
	}

	private void AppServiceOnDisplayBlankChange(object? sender, GenericDualEventArgs<string, bool> e)
	{
		if (!CheckInitialized("DisplayControlComponent", "UpdateDisplayBlank"))
			return;

		var display = FindDisplay("UpdateDisplayBlank", e.Arg1);
		if (display == null) return;

		display.Blank = e.Arg2;
		SendDisplayStatus(display);
	}
	
	private void HandleGetRequests(ResponseBase response)
	{
		if (GetHandlers.TryGetValue(response.Command.ToUpper(), out var handler))
		{
			handler.Invoke(response);
		}
		else
		{
			Logger.Error(
				LogServiceTypes.Presentation,
				LogDeviceTypes.UserInterface,
				nameof(DisplayControlComponent),
				$"HandleGetRequest() - Unknown command received: {response.Command}");
			
			SendError($"Unsupported command: {response.Command}", ApiHooks.DisplayChange);
		}
	}

	private void HandlePostRequests(ResponseBase response)
	{
		if (PostHandlers.TryGetValue(response.Command.ToUpper(), out var handler))
		{
			handler.Invoke(response);
		}
		else
		{
			SendError($"Unsupported command: {response.Command}", ApiHooks.DisplayChange);
		}
	}

	private void HandleGetConfigRequest(ResponseBase response)
	{
		var message = MessageFactory.CreateGetResponseObject();
		message.Command = CommandConfig;
		message.Data["Displays"] = JToken.FromObject(_displays);
		Send(message, ApiHooks.DisplayChange);
	}

	private void HandleGetStateRequest(ResponseBase response)
	{
		Logger.Debug(
			LogServiceTypes.Presentation,
			LogDeviceTypes.UserInterface,
			nameof(DisplayControlComponent),
			"HandleGetStateRequest()");
		
		try
		{
			var id = response.Data.Value<string>("Id");
			if (string.IsNullOrEmpty(id))
			{
				SendError("Invalid state GET request - missing Id.", ApiHooks.DisplayChange);
				return;
			}
			var display = FindDisplay("HandleGetStateRequest", id);
			if (display == null)
			{
				Send(MessageFactory.CreateErrorResponse(
						$"No display found with ID {id}"),
					ApiHooks.DisplayChange);
				return;
			}

			var message = MessageFactory.CreateGetResponseObject();
			message.Command = CommandState;
			message.Data = new JObject(display);
			Send(message, ApiHooks.DisplayChange);
		}
		catch (Exception ex)
		{
			Logger.Error(
				LogServiceTypes.Presentation,
				LogDeviceTypes.UserInterface,
				nameof(DisplayControlComponent),
				$"HandleGetStateRequest() - {ex.Message}");
			
			SendServerError(ApiHooks.DisplayChange);
		}
	}

	private void HandlePostScreenResponse(ResponseBase response)
	{
		try
		{
			var id = response.Data.Value<string>("Id");
			var hasState = response.Data.ContainsKey("State");
			if (string.IsNullOrEmpty(id) || !hasState)
			{
				SendError("Invalid screen POST request - missing Id or State", ApiHooks.DisplayChange);
				return;
			}

			if (response.Data.Value<bool>("State"))
			{
				appService.LowerScreen(id);
			}
			else
			{
				appService.RaiseScreen(id);
			}
		}
		catch (Exception ex)
		{
			Logger.Error(
				LogServiceTypes.Presentation,
				LogDeviceTypes.UserInterface,
				nameof(DisplayControlComponent),
				$"HandlePostScreenResponse() - {ex.Message}");
			
			SendServerError(ApiHooks.DisplayChange);
		}
	}

	private void HandlePostPowerResponse(ResponseBase response)
	{
		try
		{
			var id = response.Data.Value<string>("Id");
			var hasState = response.Data.ContainsKey("State");
			if (string.IsNullOrEmpty(id) || !hasState)
			{
				SendError("Invalid power POST request - missing Id or State", ApiHooks.DisplayChange);
				return;
			}
			
			appService.SetDisplayPower(id, response.Data.Value<bool>("State"));
		}
		catch (Exception ex)
		{
			Logger.Error(
				LogServiceTypes.Presentation,
				LogDeviceTypes.UserInterface,
				nameof(DisplayControlComponent),
				$"HandlePostPowerResponse() - {ex.Message}");
			
			SendServerError(ApiHooks.DisplayChange);
		}
	}

	private void HandlePostInputResponse(ResponseBase response)
	{
		try
		{
			var targetId = response.Data.Value<string>("Id");
			var inputId = response.Data.Value<string>("InputId");
			if (string.IsNullOrEmpty(targetId) || string.IsNullOrEmpty(inputId))
			{
				SendError("Invalid input POST request - missing Id or InputId.", ApiHooks.DisplayChange);
				return;
			}

			var display = _displays.FirstOrDefault(x => x.Id == targetId);
			if (display == null)
			{
				SendError($"No display with ID {targetId}", ApiHooks.DisplayChange);
				return;
			}

			var input = display.Inputs.FirstOrDefault(x => x.Id == inputId);
			if (input == null)
			{
				SendError($"display {targetId} does not contain an input with ID {inputId}", ApiHooks.DisplayChange);
				return;
			}

			Logger.Debug(LogServiceTypes.Presentation, LogDeviceTypes.Display, nameof(DisplayControlComponent), $"{nameof(HandlePostInputResponse)}() - {targetId}, {inputId}");

			if (input.Tags.Contains("lectern"))
			{
				Logger.Debug(LogServiceTypes.Presentation, LogDeviceTypes.Display, nameof(DisplayControlComponent), $"calling appService.SetInputLectern()");
				appService.SetInputLectern(targetId);
			}
			else
			{
				Logger.Debug(LogServiceTypes.Presentation, LogDeviceTypes.Display, nameof(DisplayControlComponent), $"calling appService.SetInputStation()");
				appService.SetInputStation(targetId);
			}
		}
		catch (Exception ex)
		{
			Logger.Error(
				LogServiceTypes.Presentation,
				LogDeviceTypes.UserInterface,
				nameof(DisplayControlComponent),
				$"HandlePostInputResponse() - {ex.Message}");
			
			SendServerError(ApiHooks.DisplayChange);
		}
	}

	private void HandlePostFreezeResponse(ResponseBase response)
	{
		try
		{
			var id = response.Data.Value<string>("Id");
			if (string.IsNullOrEmpty(id))
			{
				SendError("Invalid freeze POST request - missing Id.", ApiHooks.DisplayChange);
				return;
			}

			var currentState = appService.DisplayFreezeQuery(id);
			appService.SetDisplayFreeze(id, !currentState);
		}
		catch (Exception ex)
		{
			Logger.Error(
				LogServiceTypes.Presentation,
				LogDeviceTypes.UserInterface,
				nameof(DisplayControlComponent),
				$"HandlePostFreezeResponse() - {ex.Message}");
			
			SendServerError(ApiHooks.DisplayChange);
		}
	}

	private void HandlePostBlankResponse(ResponseBase response)
	{
		Logger.Debug(
			LogServiceTypes.Presentation,
			LogDeviceTypes.UserInterface,
			nameof(DisplayControlComponent),
			$"HandlePostBlankResponse()");

		try
		{
			var id = response.Data.Value<string>("Id");
			if (string.IsNullOrEmpty(id))
			{
				SendError("Invalid blank POST request - missing Id.", ApiHooks.DisplayChange);
				return;
			}
			
			var currentState = appService.DisplayBlankQuery(id);
			appService.SetDisplayBlank(id, !currentState);
		}
		catch (Exception ex)
		{
			Logger.Error(
				LogServiceTypes.Presentation,
				LogDeviceTypes.UserInterface,
				nameof(DisplayControlComponent),
				$"HandlePostBlankResponse() - {ex.Message}");
			
			SendServerError(ApiHooks.DisplayChange);
		}
	}

	private void HandlePostChannelResponse(ResponseBase response)
	{
		try
		{
			var id = response.Data.Value<string>("Id");
			var direction = response.Data.Value<string>("Direction");
			if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(direction))
			{
				SendError("Invalid channel POST request - missing Id or Direction.", ApiHooks.DisplayChange);
				return;
			}

			if (_displays.All(x => x.Id != id))
			{
				SendError($"No display with ID {id}", ApiHooks.DisplayChange);
				return;
			}
			
			var isChannelUp = direction.ToUpper().Equals("UP", StringComparison.InvariantCultureIgnoreCase);
			if (isChannelUp)
			{
				appService.SetDisplayChannelUp(id);	
			}
			else
			{
				appService.SetDisplayChannelDown(id);
			}
		}
		catch (Exception ex)
		{
			Logger.Error(LogServiceTypes.Application,
				LogDeviceTypes.UserInterface,
				nameof(DisplayControlComponent),
				$"HandlePostChannelResponse() - {ex.Message}");
			SendServerError(ApiHooks.DisplayChange);
		}
	}

	private Display? FindDisplay(string callingMethod, string id)
	{
		var display = _displays.FirstOrDefault(x => x.Id.Equals(id));
		if (display == null)
		{
			Logger.Error(
				LogServiceTypes.Presentation,
				LogDeviceTypes.UserInterface,
				nameof(DisplayControlComponent),
				$"{callingMethod}() - no display with id {id}");
			
			return null;
		}

		return display;
	}

	private void SendDisplayStatus(Display display)
	{
		var message = MessageFactory.CreateGetResponseObject();
		message.Command = CommandState;
		message.Data = JObject.FromObject(display);
		Send(message, ApiHooks.DisplayChange);
	}
}