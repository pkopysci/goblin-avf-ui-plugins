using CrComLibUi.Api;
using Crestron.SimplSharpPro.DeviceSupport;
using GoblinApplication;
using GoblinApplication.UserInterface;
using goblin_tools.GenericEventArgs;
using goblin_tools.Logging;
using goblin_tools.Logging.LoggingTypes;

namespace CrComLibUi.Components.Security;

internal class SecurityComponent(
	BasicTriListWithSmartObject ui,
	UserInterfaceDataContainer uiData,
	ITechAuthGroupAppService appService)
	: BaseComponent(ui, uiData)
{
	private const string CheckPassword = "CODE";
	private const string TechLock = "TECHLOCK";
	private const string SetSecure = "SETSECURE";
	private const string ConfigRequest = "CONFIG";

	private string _passcode = string.Empty;
	private bool _uiIsLocked = false;

	public void EnableSecurityPasscodeLock()
	{
		if (string.IsNullOrEmpty(_passcode)) return;
		var cmd = MessageFactory.CreateGetResponseObject();
		cmd.Command = SetSecure;
		cmd.Data["State"] = true;
		Send(cmd, ApiHooks.Security);
	}

	/// <inheritdoc />
	public override void HandleSerialResponse(string response)
	{
		Logger.Debug(
			LogServiceTypes.UiPlugin,
			LogDeviceTypes.UserInterface,
			UiData.Id,
			$"{nameof(SecurityComponent)}.HandleSerialResponse(${response})");

		try
		{
			var message = MessageFactory.DeserializeMessage(response);
			if (string.IsNullOrEmpty(message.Method))
			{
				var errorMessage = MessageFactory.CreateErrorResponse("Invalid message format.");
				Send(errorMessage, ApiHooks.Security);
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
						Send(errMessage, ApiHooks.RoomConfig);
						break;
					}
			}
		}
		catch (Exception ex)
		{
			Logger.Error(
				LogServiceTypes.Presentation,
				LogDeviceTypes.UserInterface,
				nameof(SecurityComponent),
				$"HandleSerialResponse() - {ex.Message}");

			var errMessage = MessageFactory.CreateErrorResponse("500 - Internal Server Error.");
			Send(errMessage, ApiHooks.Security);
		}
	}

	/// <inheritdoc />
	public override void Initialize()
	{
		PostHandlers.Add(CheckPassword, HandleUnlockRequest);
		ParsePasscode();

		GetHandlers.Add(ConfigRequest, HandleGetConfigRequest);

		appService.NonTechLockoutStateChangeRequest += AppServiceOnNonTechLockoutStateChangeRequest;
		Initialized = true;
	}


	private void SendUiLockUpdate()
	{
		var cmd = MessageFactory.CreateGetResponseObject();
		cmd.Command = TechLock;
		cmd.Data["Code"] = string.Empty;
		cmd.Data["Result"] = _uiIsLocked;
		Send(cmd, ApiHooks.Security);	
	}

	private void AppServiceOnNonTechLockoutStateChangeRequest(object? sender, GenericSingleEventArgs<bool> e)
	{
		Logger.Debug(
			LogServiceTypes.Application,
			LogDeviceTypes.UserInterface,
			UiData.Id,
			$"{nameof(SecurityComponent)}.{nameof(AppServiceOnNonTechLockoutStateChangeRequest)}({e.Arg})");

		if (UiData.Tags.Contains("tech")) return;
		_uiIsLocked = e.Arg;
		SendUiLockUpdate();
	}

	public override void SendConfig()
	{
		// todo
	}

	private void HandleUnlockRequest(ResponseBase response)
	{
		Logger.Debug(
			LogServiceTypes.UiPlugin,
			LogDeviceTypes.UserInterface,
			UiData.Id,
			$"{nameof(SecurityComponent)}.HandleUnlockRequest(${response.Data.Value<string>("Code")})");

		Console.WriteLine($"{nameof(SecurityComponent)}.HandleUnlockRequest(${response.Data.Value<string>("Code")})");

		try
		{
			var userCode = response.Data.Value<string>("Code");
			if (string.IsNullOrEmpty(userCode))
			{
				SendError("Invalid POST unlock request - missing 'Code'.", ApiHooks.Security);
				return;
			}

			var message = MessageFactory.CreateGetResponseObject();
			message.Command = CheckPassword;
			message.Data["Code"] = userCode;
			message.Data["Result"] = _passcode.Equals(userCode);

			Logger.Debug(
				LogServiceTypes.Presentation,
				LogDeviceTypes.UserInterface,
				nameof(SecurityComponent),
				$"HandleUnlockRequest() - responding with {message.Data["Result"]}");

			Send(message, ApiHooks.Security);
		}
		catch (Exception e)
		{
			Logger.Error(
				LogServiceTypes.Presentation,
				LogDeviceTypes.UserInterface,
				nameof(SecurityComponent),
				$"HandleUnlockRequest() - {e.Message}");

			SendServerError(ApiHooks.Security);
		}
	}

	private void HandlePostRequest(ResponseBase response)
	{
		Logger.Debug(
			LogServiceTypes.Presentation,
			LogDeviceTypes.UserInterface,
			nameof(SecurityComponent),
			$"HandlePostRequest() - {response.Command}");
		
		if (PostHandlers.TryGetValue(response.Command, out var handler))
		{
			handler(response);
		}
		else
		{
			var errRx = MessageFactory.CreateErrorResponse($"Unsupported POST command: {response.Command}");
			Send(errRx, ApiHooks.Security);
			Send(string.Empty, ApiHooks.Security);
		}
	}

	private void HandleGetRequest(ResponseBase response)
	{
		if (GetHandlers.TryGetValue(response.Command, out var handler))
		{
			handler.Invoke(response);
		}
	}

	private void HandleGetConfigRequest(ResponseBase response)
	{
		Logger.Debug(
			LogServiceTypes.Application,
			LogDeviceTypes.UserInterface,
			UiData.Id,
			$"{nameof(SecurityComponent)}.{nameof(HandleGetConfigRequest)}()");

		SendUiLockUpdate();
	}

	private void ParsePasscode()
	{
		if (UiData.Tags.Count == 0) return;

		try
		{
			var passcodeTag = UiData.Tags.FirstOrDefault(x => x.Contains("secure"));
			if (passcodeTag is { Length: > 0 })
			{
				_passcode = passcodeTag.Split('-')[1];
			}
		}
		catch (Exception ex)
		{
			Logger.Error(
				LogServiceTypes.Presentation,
				LogDeviceTypes.UserInterface,
				nameof(SecurityComponent),
				$"parsePasscode() - {ex.Message}");
		}
	}
}