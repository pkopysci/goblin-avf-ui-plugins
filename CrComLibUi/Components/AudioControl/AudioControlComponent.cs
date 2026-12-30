using System.Collections.ObjectModel;
using CrComLibUi.Api;
using Crestron.SimplSharpPro.DeviceSupport;
using GoblinApplication.AudioControl;
using GoblinApplication.UserInterface;
using goblin_tools.GenericEventArgs;
using goblin_tools.Logging;
using goblin_tools.Logging.LoggingTypes;
using Newtonsoft.Json.Linq;

namespace CrComLibUi.Components.AudioControl;

internal class AudioControlComponent(
    BasicTriListWithSmartObject ui,
    UserInterfaceDataContainer uiData,
    IAudioControlApp appService)
    : BaseComponent(ui, uiData), IDisposable
{
    private const string CommandConfig = "CONFIG";
    private const string CommandRoute = "ROUTE";
    private const string CommandMute = "MUTE";
    private const string CommandLevel = "LEVEL";
    private const string CommandMicZone = "ZONE";
    private const string CommandStatus = "STATUS";
    private const string CommandRedundant = "REDUNDANT";
    private const string CommandPreset = "PRESET";
    private List<AudioChannel> _inputs = [];
    private List<AudioChannel> _outputs = [];
    private ReadOnlyCollection<DspInfoContainer> _audioDevices = new([]);
    private bool _disposed;

    ~AudioControlComponent()
    {
        Dispose(false);
    }

    /// <inheritdoc/>
    public override void HandleSerialResponse(string response)
    {
        if (!CheckInitialized("AudioControlComponent", "HandleSerialResponse")) return;
        var rxObj = MessageFactory.DeserializeMessage(response);
        var method = rxObj.Method.ToUpper();
        switch (method)
        {
            case "GET":
                HandleGetRequest(rxObj);
                break;
            case "POST":
                HandlePostRequest(rxObj);
                break;
            default:
                Send(MessageFactory.CreateErrorResponse(
                        $"HTTP Method {method} not supported."),
                    ApiHooks.AudioControl);
                break;
        }
    }

    /// <inheritdoc/>
    public override void Initialize()
    {
        _inputs = CreateChannelCollection(appService.GetAudioInputChannels());
        _outputs = CreateChannelCollection(appService.GetAudioOutputChannels());
        _audioDevices = appService.GetAllAudioDspDevices();

        GetHandlers.Add(CommandConfig, HandleGetConfigRequest);
        GetHandlers.Add(CommandRoute, HandleGetRouteRequest);
        GetHandlers.Add(CommandLevel, HandleGetLevelRequest);
        GetHandlers.Add(CommandMute, HandleGetMuteRequest);
        GetHandlers.Add(CommandMicZone, HandleGetMicZoneRequest);

        PostHandlers.Add(CommandLevel, HandlePostLevelRequest);
        PostHandlers.Add(CommandMute, HandlePostMuteRequest);
        PostHandlers.Add(CommandMicZone, HandlePostMicZoneRequest);
        PostHandlers.Add(CommandRoute, HandlePostRouteRequest);
        PostHandlers.Add(CommandPreset, HandlePostPresetRequest);

        appService.AudioInputLevelChanged += AppServiceOnAudioInputLevelChanged;
        appService.AudioInputMuteChanged += AppServiceOnAudioInputMuteChanged;
        appService.AudioOutputLevelChanged += AppServiceOnAudioOutputLevelChanged;
        appService.AudioOutputMuteChanged += AppServiceOnAudioOutputMuteChanged;
        appService.AudioOutputRouteChanged += AppServiceOnAudioOutputRouteChanged;
        appService.AudioZoneEnableChanged += AppServiceOnAudioZoneEnableChanged;
        appService.AudioDspConnectionStatusChanged += AppServiceOnAudioDspConnectionStatusChanged;

        if (appService is IAudioRedundancyApp audioRedundancyApp)
        {
            audioRedundancyApp.AudioDeviceRedundancyChanged += OnAudioDeviceRedundancyChanged;
            audioRedundancyApp.AudioDeviceBackupConnectionChanged += OnAudioDeviceBackupConnectionChanged;
        }

        Initialized = true;
    }

    public override void SendConfig()
    {
        HandleGetConfigRequest(new ResponseBase());
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    private void Dispose(bool disposing)
    {
        if (_disposed) return;
        if (disposing)
        {
            appService.AudioInputLevelChanged -= AppServiceOnAudioInputLevelChanged;
            appService.AudioInputMuteChanged -= AppServiceOnAudioInputMuteChanged;
            appService.AudioOutputLevelChanged -= AppServiceOnAudioOutputLevelChanged;
            appService.AudioOutputMuteChanged -= AppServiceOnAudioOutputMuteChanged;
            appService.AudioOutputRouteChanged -= AppServiceOnAudioOutputRouteChanged;
            appService.AudioZoneEnableChanged -= AppServiceOnAudioZoneEnableChanged;
            appService.AudioDspConnectionStatusChanged -= AppServiceOnAudioDspConnectionStatusChanged;
            if (appService is IAudioRedundancyApp audioRedundancyApp)
            {
                audioRedundancyApp.AudioDeviceRedundancyChanged -= OnAudioDeviceRedundancyChanged;
                audioRedundancyApp.AudioDeviceBackupConnectionChanged -= OnAudioDeviceBackupConnectionChanged;
            }
        }

        _disposed = true;
    }

    private void AppServiceOnAudioDspConnectionStatusChanged(object? sender, GenericSingleEventArgs<string> e)
    {
        var deviceId = e.Arg;
        var found = _audioDevices.FirstOrDefault(x => x.Id == deviceId);


        if (found == null)
        {
            Logger.Error(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                nameof(AudioControlComponent),
                $"AppServiceOnAudioDspConnectionStatusChanged() - No device with id {deviceId}");

            return;
        }

        Logger.Debug(
            LogServiceTypes.Presentation,
            LogDeviceTypes.UserInterface,
            nameof(AudioControlComponent),
            $"AppServiceOnAudioDspConnectionStatusChanged: {e.Arg} = {found.IsOnline}");

        found.IsOnline = appService.QueryAudioDspConnectionStatus(deviceId);
        var message = MessageFactory.CreateGetResponseObject();
        message.Command = CommandStatus;
        message.Data["AudioDevice"] = JToken.FromObject(found);
        Send(message, ApiHooks.AudioControl);
    }

    private void AppServiceOnAudioZoneEnableChanged(object? sender, GenericDualEventArgs<string, string> e)
    {
        if (!CheckInitialized("AudioControlComponent", "UpdateAudioZoneState")) return;
        var channelId = e.Arg1;
        var zoneId = e.Arg2;
        var channel = _inputs.FirstOrDefault(x => x.Id.Equals(channelId, StringComparison.OrdinalIgnoreCase));
        if (channel == null)
        {
            Logger.Error(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                nameof(AudioControlComponent),
                $"AppServiceOnAudioZoneEnableChanged() - no input found with id {channelId}");

            return;
        }

        foreach (var zone in channel.Zones)
        {
            if (!zone.Id.Equals(zoneId)) continue;
            zone.Enabled = appService.QueryAudioZoneState(channelId, zoneId);
            break;
        }

        var message = MessageFactory.CreateGetResponseObject();
        message.Command = CommandMicZone;
        message.Data["InId"] = JToken.FromObject(channel.Id);
        message.Data["Zones"] = JToken.FromObject(channel.Zones);
        Send(message, ApiHooks.AudioControl);
    }

    private void AppServiceOnAudioOutputRouteChanged(object? sender, GenericSingleEventArgs<string> e)
    {
        if (!CheckInitialized("AudioControlComponent", "UpdateAudioOutputRoute")) return;
        var destId = e.Arg;
        var sourceId = appService.QueryAudioOutputRoute(destId);

        var found = _outputs.FirstOrDefault(x => x.Id == destId);
        if (found == null)
        {
            Logger.Error(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                nameof(AudioControlComponent),
                $"AppServiceOnAudioOutputRouteChanged() - no output found with id {destId}");

            return;
        }

        found.RoutedInput = sourceId;

        var message = MessageFactory.CreateGetResponseObject();
        message.Command = CommandRoute;
        message.Data["OutId"] = JToken.FromObject(destId);
        message.Data["InId"] = JToken.FromObject(found.RoutedInput);
        Send(message, ApiHooks.AudioControl);
    }

    private void AppServiceOnAudioOutputMuteChanged(object? sender, GenericSingleEventArgs<string> e)
    {
        if (!CheckInitialized("AudioControlComponent", "UpdateAudioOutputMute")) return;
        var id = e.Arg;
        if (string.IsNullOrEmpty(id))
        {
            Logger.Error(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                nameof(AudioControlComponent),
                "UpdateAudioOutputMute() - - argument 'id' cannot be null or empty");

            return;
        }

        var found = _outputs.FirstOrDefault(x => x.Id == id);
        if (found == null)
        {
            Logger.Debug(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                nameof(AudioControlComponent),
                $"AppServiceOnAudioOutputMuteChanged() - no output found with id {id}");

            return;
        }

        found.MuteState = appService.QueryAudioOutputMute(id);

        var message = MessageFactory.CreateGetResponseObject();
        message.Command = CommandMute;
        message.Data["Io"] = JToken.FromObject("OUTPUT");
        message.Data["Id"] = JToken.FromObject(id);
        message.Data["Mute"] = JToken.FromObject(found.MuteState);
        Send(message, ApiHooks.AudioControl);
    }

    private void AppServiceOnAudioOutputLevelChanged(object? sender, GenericSingleEventArgs<string> e)
    {
        if (!CheckInitialized("AudioControlComponent", "UpdateAudioOutputLevel")) return;
        var id = e.Arg;
        if (string.IsNullOrEmpty(id))
        {
            Logger.Error(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                nameof(AudioControlComponent),
                "AppServiceOnAudioOutputLevelChanged() - argument 'id' cannot be null or empty.");

            return;
        }

        var found = _outputs.FirstOrDefault(x => x.Id == id);
        if (found == null)
        {
            Logger.Debug(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                nameof(AudioControlComponent),
                $"AppServiceOnAudioOutputLevelChanged() - no output found with id {id}");

            return;
        }

        found.Level = appService.QueryAudioOutputLevel(id);

        var message = MessageFactory.CreateGetResponseObject();
        message.Command = CommandLevel;
        message.Data["Io"] = JToken.FromObject("OUTPUT");
        message.Data["Id"] = JToken.FromObject(id);
        message.Data["Level"] = JToken.FromObject(found.Level);
        Send(message, ApiHooks.AudioControl);
    }

    private void AppServiceOnAudioInputMuteChanged(object? sender, GenericSingleEventArgs<string> e)
    {
        if (!CheckInitialized("AudioControlComponent", "UpdateAudioInputMute")) return;
        var id = e.Arg;
        if (string.IsNullOrEmpty(id))
        {
            Logger.Error(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                nameof(AudioControlComponent),
                "AppServiceOnAudioInputMuteChanged() - argument 'id' cannot be null or empty.");

            return;
        }

        var found = _inputs.FirstOrDefault(x => x.Id == id);
        if (found == null)
        {
            Logger.Error(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                nameof(AudioControlComponent),
                $"AppServiceOnAudioInputMuteChanged() - No input  found with id {id}");

            return;
        }

        found.MuteState = appService.QueryAudioInputMute(id);

        var message = MessageFactory.CreateGetResponseObject();
        message.Command = CommandMute;
        message.Data["Io"] = JToken.FromObject("INPUT");
        message.Data["Id"] = JToken.FromObject(id);
        message.Data["Mute"] = JToken.FromObject(found.MuteState);
        Send(message, ApiHooks.AudioControl);
    }

    private void AppServiceOnAudioInputLevelChanged(object? sender, GenericSingleEventArgs<string> e)
    {
        if (!CheckInitialized("AudioControlComponent", "UpdateAudioInputLevel")) return;
        var id = e.Arg;
        if (string.IsNullOrEmpty(id))
        {
            Logger.Error(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                nameof(AudioControlComponent),
                $"AppServiceOnAudioInputLevelChanged() - Empty or null ID in input change event.");

            return;
        }

        var found = _inputs.FirstOrDefault(x => x.Id == id);
        if (found == null) return;

        found.Level = appService.QueryAudioInputLevel(id);

        var message = MessageFactory.CreateGetResponseObject();
        message.Command = CommandLevel;
        message.Data["Io"] = JToken.FromObject("INPUT");
        message.Data["Id"] = JToken.FromObject(id);
        message.Data["Level"] = JToken.FromObject(found.Level);
        Send(message, ApiHooks.AudioControl);
    }

    private void OnAudioDeviceBackupConnectionChanged(object? sender, GenericSingleEventArgs<string> e)
    {
        if (sender is not IAudioRedundancyApp redundancyApp) return;
        var device = redundancyApp.GetRedundantAudioDevice(e.Arg);
        if (device == null)
        {
            Logger.Warn(
                LogServiceTypes.Presentation,
                LogDeviceTypes.Dsp,
                nameof(AudioControlComponent),
                $"{nameof(OnAudioDeviceBackupConnectionChanged)} - unable to find device with id {e.Arg}");
            return; 
        }
        
        var message =  MessageFactory.CreateGetResponseObject();
        message.Command = CommandRedundant;
        message.Data["Device"] =  JToken.FromObject(device);
        Send(message, ApiHooks.AudioControl);
    }

    private void OnAudioDeviceRedundancyChanged(object? sender, GenericSingleEventArgs<string> e)
    {
        if (sender is not IAudioRedundancyApp redundancyApp) return;
        var device = redundancyApp.GetRedundantAudioDevice(e.Arg);
        if (device == null)
        {
            Logger.Warn(
                LogServiceTypes.Presentation,
                LogDeviceTypes.Dsp,
                nameof(AudioControlComponent),
                $"{nameof(OnAudioDeviceRedundancyChanged)} - unable to find device with id {e.Arg}");
            return; 
        }
        
        var message =  MessageFactory.CreateGetResponseObject();
        message.Command = CommandRedundant;
        message.Data["Device"] =  JToken.FromObject(device);
        Send(message, ApiHooks.AudioControl);
    }

    private void HandleGetConfigRequest(ResponseBase response)
    {
        var message = MessageFactory.CreateGetResponseObject();
        message.Command = CommandConfig;
        message.Data["Inputs"] = JToken.FromObject(_inputs);
        message.Data["Outputs"] = JToken.FromObject(_outputs);
        message.Data["Dsp"] = JToken.FromObject(_audioDevices);

        if (appService is IAudioRedundancyApp redundancyApp)
        {
            var audioBackups = redundancyApp.GetAllRedundantAudioDevices();
            message.Data["AudioBackups"] = JToken.FromObject(audioBackups);
        }
        else
        {
            message.Data["AudioBackups"] = new JArray();
        }
        
        Send(message, ApiHooks.AudioControl);
    }

    private void HandleGetRouteRequest(ResponseBase response)
    {
        try
        {
            var destinationId = response.Data.Value<string>("OutId");
            if (string.IsNullOrEmpty(destinationId))
            {
                SendError("Invalid GET route request - missing DestId.", ApiHooks.AudioControl);
                return;
            }

            var dest = _outputs.FirstOrDefault(x => x.Id == destinationId);
            if (dest == null)
            {
                SendError($"Invalid Get route request - no destination found with ID {destinationId}",
                    ApiHooks.AudioControl);
                return;
            }

            var message = MessageFactory.CreateGetResponseObject();
            message.Command = CommandRoute;
            message.Data["OutId"] = JToken.FromObject(destinationId);
            message.Data["InId"] = JToken.FromObject(dest.RoutedInput);
            Send(message, ApiHooks.AudioControl);
        }
        catch (Exception ex)
        {
            Logger.Error(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                nameof(AudioControlComponent),
                $"HandleGetRouteRequest() - {ex.Message}");

            SendServerError(ApiHooks.AudioControl);
        }
    }

    private void HandleGetLevelRequest(ResponseBase response)
    {
        try
        {
            var io = response.Data.Value<string>("Io");
            var channelId = response.Data.Value<string>("Id");
            if (string.IsNullOrEmpty(channelId) || string.IsNullOrEmpty(io))
            {
                SendError("Invalid GET level request - missing Id or Io.", ApiHooks.AudioControl);
                return;
            }

            if (!TryFindChannel(io, channelId, out var channel))
            {
                SendError($"Invalid GET level request - no input or output found with id {channelId}",
                    ApiHooks.AudioControl);
                return;
            }

            var message = MessageFactory.CreateGetResponseObject();
            message.Command = CommandLevel;
            message.Data["Id"] = channelId;
            message.Data["Io"] = io;
            message.Data["Level"] = channel?.Level ?? 0;
            Send(message, ApiHooks.AudioControl);
        }
        catch (Exception ex)
        {
            Logger.Error(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                nameof(AudioControlComponent),
                $"HandleGetLevelRequest() - Failed to parse response: {ex.Message}");

            SendServerError(ApiHooks.AudioControl);
        }
    }

    private void HandleGetMuteRequest(ResponseBase response)
    {
        try
        {
            var io = response.Data.Value<string>("Io");
            var channelId = response.Data.Value<string>("Id");
            if (string.IsNullOrEmpty(channelId) || string.IsNullOrEmpty(io))
            {
                SendError("Invalid GET mute request - missing Id or Io.", ApiHooks.AudioControl);
                return;
            }

            if (!TryFindChannel(io, channelId, out var channel))
            {
                SendError($"Invalid GET mute request - no input or output found with id {channelId}",
                    ApiHooks.AudioControl);
                return;
            }

            var message = MessageFactory.CreateGetResponseObject();
            message.Command = CommandMute;
            message.Data["Id"] = channelId;
            message.Data["Io"] = io;
            message.Data["Mute"] = channel?.MuteState ?? false;
            Send(message, ApiHooks.AudioControl);
        }
        catch (Exception e)
        {
            Logger.Error(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                nameof(AudioControlComponent),
                $"HandleGetMuteRequest() - Failed to parse response: {e.Message}");

            SendServerError(ApiHooks.AudioControl);
        }
    }

    private void HandleGetMicZoneRequest(ResponseBase response)
    {
        try
        {
            var id = response.Data.Value<string>("InId");
            if (string.IsNullOrEmpty(id))
            {
                SendError("Invalid GET zone request - missing InId.", ApiHooks.AudioControl);
                return;
            }

            var channel = _inputs.FirstOrDefault(x => x.Id.Equals(id));
            if (channel == null)
            {
                SendError($"Invalid GET zone request - no input channel with id {id}", ApiHooks.AudioControl);
                return;
            }

            var message = MessageFactory.CreateGetResponseObject();
            message.Command = CommandMicZone;
            message.Data["InId"] = id;
            message.Data["Zones"] = JToken.FromObject(channel.Zones);
            Send(message, ApiHooks.AudioControl);
        }
        catch (Exception e)
        {
            Logger.Error(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                nameof(AudioControlComponent),
                $"HandleGetMicZoneRequest() - Failed to parse response: {e.Message}");

            SendServerError(ApiHooks.AudioControl);
        }
    }

    private void HandlePostLevelRequest(ResponseBase response)
    {
        try
        {
            var io = response.Data.Value<string>("Io");
            var channelId = response.Data.Value<string>("Id");
            var level = response.Data.Value<int>("Level");
            if (string.IsNullOrEmpty(io) || string.IsNullOrEmpty(channelId) || !response.Data.ContainsKey("Level"))
            {
                SendError("Invalid POST level request - missing Io, Id, or Level.", ApiHooks.AudioControl);
                return;
            }

            if (!TryFindChannel(io, channelId, out _))
            {
                SendError($"Invalid POST level request - no channel with Id {channelId}", ApiHooks.AudioControl);
                return;
            }

            if (io.Equals("OUTPUT", StringComparison.OrdinalIgnoreCase))
            {
                appService.SetAudioOutputLevel(channelId, level);
            }
            else
            {
                appService.SetAudioInputLevel(channelId, level);
            }
        }
        catch (Exception e)
        {
            Logger.Error(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                nameof(AudioControlComponent),
                $"HandlePostLevelRequest() - Failed to parse response: {e.Message}");

            SendServerError(ApiHooks.AudioControl);
        }
    }

    private void HandlePostMuteRequest(ResponseBase response)
    {
        try
        {
            var io = response.Data.Value<string>("Io");
            var channelId = response.Data.Value<string>("Id");
            if (string.IsNullOrEmpty(io) || string.IsNullOrEmpty(channelId))
            {
                SendError("Invalid POST mute request - missing Io, Id", ApiHooks.AudioControl);
                return;
            }

            if (!TryFindChannel(io, channelId, out _))
            {
                SendError($"Invalid POST mute request - no channel with Id {channelId}", ApiHooks.AudioControl);
                return;
            }

            if (io.Equals("OUTPUT", StringComparison.OrdinalIgnoreCase))
            {
                var current = appService.QueryAudioOutputMute(channelId);
                appService.SetAudioOutputMute(channelId, !current);
            }
            else
            {
                var current = appService.QueryAudioInputMute(channelId);
                appService.SetAudioInputMute(channelId, !current);
            }
        }
        catch (Exception e)
        {
            Logger.Error(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                nameof(AudioControlComponent),
                $"HandlePostMuteRequest() - Failed to parse response: {e.Message}");

            SendServerError(ApiHooks.AudioControl);
        }
    }

    private void HandlePostRouteRequest(ResponseBase response)
    {
        Logger.Debug(
            LogServiceTypes.Presentation,
            LogDeviceTypes.UserInterface,
            nameof(AudioControlComponent),
            "HandlePostRouteRequest()");

        try
        {
            var outId = response.Data.Value<string>("OutId");
            var inId = response.Data.Value<string>("InId");
            if (string.IsNullOrEmpty(outId) || string.IsNullOrEmpty(inId))
            {
                SendError("Invalid POST route request - missing OutId or InId", ApiHooks.AudioControl);
                return;
            }

            if (!_inputs.Any(x => x.Id.Equals(inId)))
            {
                SendError($"Invalid POST route request - no input found with InId {inId}", ApiHooks.AudioControl);
                return;
            }

            if (!_outputs.Any(x => x.Id.Equals(outId)))
            {
                SendError($"Invalid POST route request - no output found with OutId {outId}", ApiHooks.AudioControl);
                return;
            }

            appService.SetAudioOutputRoute(inId, outId);
        }
        catch (Exception e)
        {
            Logger.Error(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                nameof(AudioControlComponent),
                $"HandlePostRouteRequest() - failed to parse response: {e.Message}");

            SendServerError(ApiHooks.AudioControl);
        }
    }

    private void HandlePostMicZoneRequest(ResponseBase response)
    {
        Logger.Error(
            LogServiceTypes.Presentation,
            LogDeviceTypes.UserInterface,
            nameof(AudioControlComponent),
            "HandlePostMicZoneRequest()");

        try
        {
            var inId = response.Data.Value<string>("InId");
            var zoneId = response.Data.Value<string>("ZoneId");
            if (string.IsNullOrEmpty(inId) || string.IsNullOrEmpty(zoneId))
            {
                SendError("Invalid POST mic zone request - missing InId, ZoneId.", ApiHooks.AudioControl);
                return;
            }

            var channel = _inputs.FirstOrDefault(x => x.Id.Equals(inId));
            if (channel == null)
            {
                SendError($"Invalid POST mic zone request - no channel with id {inId}", ApiHooks.AudioControl);
                return;
            }

            var zone = channel.Zones.FirstOrDefault(x => x.Id.Equals(zoneId));
            if (zone == null)
            {
                SendError($"Invalid POST mic zone request - no zone on channel {inId} with zone {zoneId}",
                    ApiHooks.AudioControl);
                return;
            }

            var current = appService.QueryAudioZoneState(inId, zoneId);
            appService.SetAudioZoneState(inId, zoneId, !current);
        }
        catch (Exception e)
        {
            Logger.Error(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                nameof(AudioControlComponent),
                $"HandlePostMicZoneRequest() - failed to parse response: {e.Message}");

            SendServerError(ApiHooks.AudioControl);
        }
    }

    private void HandleGetRequest(ResponseBase response)
    {
        if (GetHandlers.TryGetValue(response.Command, out var handler))
        {
            handler.Invoke(response);
        }
        else
        {
            SendError($"Unsupported GET command: {response.Command}", ApiHooks.AudioControl);
        }
    }

    private void HandlePostRequest(ResponseBase response)
    {
        if (PostHandlers.TryGetValue(response.Command, out var handler))
        {
            handler.Invoke(response);
        }
        else
        {
            SendError($"Unsupported POST command: {response.Command}", ApiHooks.AudioControl);
        }
    }

    private void HandlePostPresetRequest(ResponseBase response)
    {
        var dspId = response.Data.Value<string>("DspId");
        var presetId = response.Data.Value<string>("PresetId");
        
        // todo
        Console.WriteLine($"TODO: AudioControlComponent.HandlePostPresetRequest() - {dspId} : {presetId}");
    }

    private bool TryFindChannel(string io, string channelId, out AudioChannel? channel)
    {
        channel = io switch
        {
            "INPUT" => _inputs.FirstOrDefault(x => x.Id.Equals(channelId, StringComparison.OrdinalIgnoreCase)),
            "OUTPUT" => _outputs.FirstOrDefault(x => x.Id.Equals(channelId, StringComparison.OrdinalIgnoreCase)),
            _ => null
        };

        return channel != null;
    }

    private static List<AudioChannel> CreateChannelCollection(ReadOnlyCollection<AudioChannelInfoContainer> data)
    {
        List<AudioChannel> audioChannels = [];
        foreach (var channel in data)
        {
            List<EnableZone> zones = [];
            foreach (var zone in channel.ZoneEnableControls)
            {
                zones.Add(new EnableZone()
                {
                    Id = zone.Id,
                    Label = zone.Label,
                    Enabled = zone.IsOnline,
                });
            }

            audioChannels.Add(new AudioChannel()
            {
                Icon = channel.Icon,
                Id = channel.Id,
                Label = channel.Label,
                Zones = zones,
                Tags = channel.Tags,
            });
        }

        return audioChannels;
    }
}