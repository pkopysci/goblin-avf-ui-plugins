using System.Collections.ObjectModel;
using CrComLibUi.Api;
using Crestron.SimplSharpPro.DeviceSupport;
using GoblinApplication.Base;
using GoblinApplication.TransportControl;
using GoblinApplication.UserInterface;
using goblin_tools.GenericEventArgs;
using goblin_tools.Logging;
using goblin_tools.Logging.LoggingTypes;
using GoblinUi.Utility;
using Newtonsoft.Json.Linq;

namespace CrComLibUi.Components.TransportControl;

internal class TransportComponent(
	BasicTriListWithSmartObject ui,
	UserInterfaceDataContainer uiData,
	ITransportControlApp appService)
	: BaseComponent(ui, uiData)
{
	private const string CommandConfig = "CONFIG";
	private const string UpdateStateCommand = "STATE";
	private const string CommandTransport = "TRANSPORT";
	private const string CommandFavorite = "FAVORITE";
	private const string CommandChannel = "CHANNEL";
	private ReadOnlyCollection<TransportInfoContainer> _cableBoxes = new([]);
	private ReadOnlyCollection<TransportInfoContainer> _blurays = new([]);

	/// <inheritdoc/>
	public override void HandleSerialResponse(string response)
	{
		try
		{
			var message = MessageFactory.DeserializeMessage(response);
			if (string.IsNullOrEmpty(message.Method))
			{
				var errMessage = MessageFactory.CreateErrorResponse("Invalid message format.");
				Send(errMessage, ApiHooks.DeviceControl);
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
				{
					var errMessage = MessageFactory.CreateErrorResponse($"Unsupported method: {message.Method}.");
					Send(errMessage, ApiHooks.DeviceControl);
					return;
				}
			}
		}
		catch (Exception ex)
		{
			Logger.Error(
				LogServiceTypes.Presentation,
				LogDeviceTypes.UserInterface,
				nameof(CommandTransport),
				$"HandleSerialResponse() - {ex.Message}");
			
			var errMessage = MessageFactory.CreateErrorResponse($"Invalid message format: {ex.Message}");
			Send(errMessage, ApiHooks.DeviceControl);
		}
	}

	/// <inheritdoc/>
	public override void Initialize()
	{
		GetHandlers.Add(CommandConfig, HandleGetConfigRequest);
		PostHandlers.Add(CommandFavorite, HandlePostFavoriteRequest);
		PostHandlers.Add(CommandTransport, HandlePostTransportRequest);
		PostHandlers.Add(CommandChannel, HandlePostChannelRequest);

		_cableBoxes = appService.GetAllCableBoxes();
		_blurays = appService.GetAllBlurays();
		
		appService.CableBoxConnectionChanged += AppServiceOnCableBoxConnectionChanged;
		appService.BlurayConnectionChanged += AppServiceOnBlurayConnectionChanged;
		
		Initialized = true;
	}

	public override void SendConfig()
	{
		var response = MessageFactory.CreateGetResponseObject();
		response.Command = CommandConfig;
		HandleGetConfigRequest(response);
	}

	private void HandleGetRequest(ResponseBase message)
	{
		if (GetHandlers.TryGetValue(message.Command, out var handler))
		{
			handler.Invoke(message);
		}
		else
		{
			var errRx = MessageFactory.CreateErrorResponse($"Unsupported GET command: {message.Command}");
			Send(errRx, ApiHooks.DeviceControl);
		}
	}

	private void HandlePostRequest(ResponseBase message)
	{
		if (PostHandlers.TryGetValue(message.Command, out var handler))
		{
			handler.Invoke(message);
		}
		else
		{
			var errRx = MessageFactory.CreateErrorResponse($"Unsupported POST command: {message.Command}");
			Send(errRx, ApiHooks.DeviceControl);
		}
	}

	private void HandleGetConfigRequest(ResponseBase message)
	{
		var rx = MessageFactory.CreateGetResponseObject();
		rx.Command = CommandConfig;
		rx.Data["CableBoxes"] = JToken.FromObject(_cableBoxes);
		rx.Data["Blurays"] = JToken.FromObject(_blurays);
		Send(rx, ApiHooks.DeviceControl);
	}

	private void HandlePostFavoriteRequest(ResponseBase message)
	{
		Logger.Debug(
			LogServiceTypes.Presentation,
			LogDeviceTypes.UserInterface,
			nameof(CommandTransport),
			$"HandlePostFavoriteRequest()");
		
		try
		{
			var deviceId = message.Data.Value<string>("Id");
			var favoriteId = message.Data.Value<string>("FavId");
			if (string.IsNullOrEmpty(deviceId) || string.IsNullOrEmpty(favoriteId))
			{
				SendError("Invalid POST favorite request - missing Id or FavId.", ApiHooks.DeviceControl);
				return;
			}
			
			var device = _cableBoxes.FirstOrDefault(x => x.Id == deviceId)
			             ?? _blurays.FirstOrDefault(x => x.Id == deviceId);
			
			if (device == null)
			{
				SendError($"Invalid POST favorite request - No device with id {deviceId}", ApiHooks.DeviceControl);
				return;
			}

			if (device.Favorites.All(x => x.Id != favoriteId))
			{
				SendError(
					$"Invalid POST favorite reques - device {deviceId} does not have favorite with id {favoriteId}",
					ApiHooks.DeviceControl);
				return;
			}

			appService.TransportDialFavorite(deviceId, favoriteId);
		}
		catch (Exception e)
		{
			Logger.Error(
				LogServiceTypes.Presentation,
				LogDeviceTypes.UserInterface,
				nameof(CommandTransport),
				$"HandlePostFavoriteRequest() - {e.Message}");
			
			SendServerError(ApiHooks.DeviceControl);
		}
	}

	private void HandlePostTransportRequest(ResponseBase message)
	{
		Logger.Debug(
			LogServiceTypes.Presentation,
			LogDeviceTypes.UserInterface,
			nameof(CommandTransport),
			"handlePostTransportRequest()");
		
		try
		{
			var deviceId = message.Data.Value<string>("Id");
			var tag = message.Data.Value<string>("Tag");
			if (string.IsNullOrEmpty(deviceId) || string.IsNullOrEmpty(tag))
			{
				SendError("Invalid POST transport request - missing Id or Tag.", ApiHooks.DeviceControl);
				return;
			}
			
			var device = _cableBoxes.FirstOrDefault(x => x.Id == deviceId)
			             ?? _blurays.FirstOrDefault(x => x.Id == deviceId);
			
			if (device == null)
			{
				SendError($"Invalid POST transport request - no device with id {deviceId}", ApiHooks.DeviceControl);
				return;
			}
			
			var transport = TransportUtilities.FindTransport(tag);
			if (transport == TransportTypes.Unknown)
			{
				SendError($"Invalid POST transport request - no command with tag {tag}", ApiHooks.DeviceControl);
				return;
			}

			TransportUtilities.SendCommand(appService, deviceId, transport);
		}
		catch (Exception e)
		{
			Logger.Error(
				LogServiceTypes.Presentation,
				LogDeviceTypes.UserInterface,
				nameof(CommandTransport),
				$"HandlePostTransportRequest() - {e.Message}");
			
			SendServerError(ApiHooks.DeviceControl);
		}
	}

	private void HandlePostChannelRequest(ResponseBase message)
	{
		Logger.Debug(
			LogServiceTypes.Presentation,
			LogDeviceTypes.UserInterface,
			nameof(CommandTransport),
			"HandlePostChannelRequest()");
		
		try
		{
			var deviceId = message.Data.Value<string>("Id");
			var channel = message.Data.Value<string>("Chan");
			if (string.IsNullOrEmpty(deviceId) || string.IsNullOrEmpty(channel))
			{
				SendError("Invalid POST channel request - missing Id or Channel.", ApiHooks.DeviceControl);
				return;
			}

			var device = _cableBoxes.FirstOrDefault(x => x.Id == deviceId)
			             ?? _blurays.FirstOrDefault(x => x.Id == deviceId);
			
			if (device == null)
			{
				SendError($"Invalid POST channel request - no device with id {deviceId}", ApiHooks.DeviceControl);
				return;
			}
			
			appService.TransportDial(deviceId, channel);
		}
		catch (Exception e)
		{
			Logger.Error(
				LogServiceTypes.Presentation,
				LogDeviceTypes.UserInterface,
				nameof(CommandTransport),
				$"HandlePostChannelRequest() - {e.Message}");
			
			SendServerError(ApiHooks.DeviceControl);
		}
	}
	
	private void AppServiceOnBlurayConnectionChanged(object? sender, GenericDualEventArgs<string, bool> e)
	{
		Logger.Debug(
			LogServiceTypes.Presentation,
			LogDeviceTypes.UserInterface,
			nameof(TransportComponent),
			$"{nameof(AppServiceOnBlurayConnectionChanged)} - {e.Arg1} online = {e.Arg2}");
		
		var message = MessageFactory.CreateGetResponseObject();
		message.Command = UpdateStateCommand;
		message.Data["Device"] = JToken.FromObject(appService.GetBluray(e.Arg1));
		Send(message, ApiHooks.DeviceControl);
	}

	private void AppServiceOnCableBoxConnectionChanged(object? sender, GenericDualEventArgs<string, bool> e)
	{
		Logger.Debug(
			LogServiceTypes.Presentation,
			LogDeviceTypes.UserInterface,
			nameof(TransportComponent),
			$"{nameof(AppServiceOnCableBoxConnectionChanged)} - {e.Arg1} online = {e.Arg2}");
		
		var message = MessageFactory.CreateGetResponseObject();
		message.Command = UpdateStateCommand;
		message.Data["Device"] = JToken.FromObject(appService.GetCableBox(e.Arg1));
		Send(message, ApiHooks.DeviceControl);
	}
}