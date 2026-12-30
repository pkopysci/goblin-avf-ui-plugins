// ReSharper disable SuspiciousTypeConversion.Global

using CrComLibUi.Api;
using CrComLibUi.Components.AudioControl;
using CrComLibUi.Components.CameraControl;
using CrComLibUi.Components.CustomEvents;
using CrComLibUi.Components.Endpoints;
using CrComLibUi.Components.ErrorReporting;
using CrComLibUi.Components.Lighting;
using CrComLibUi.Components.RoomInfo;
using CrComLibUi.Components.Security;
using CrComLibUi.Components.TransportControl;
using CrComLibUi.Components.VideoControl;
using CrComLibUi.Components.VideoWallControl;
using Crestron.SimplSharpPro;
using Crestron.SimplSharpPro.DeviceSupport;
using Crestron.SimplSharpPro.UI;
using GoblinApplication;
using GoblinApplication.AvRouting;
using GoblinApplication.CameraControl;
using GoblinApplication.CustomEvents;
using GoblinApplication.DisplayControl;
using GoblinApplication.LightingControl;
using GoblinApplication.TransportControl;
using GoblinApplication.UserInterface;
using GoblinApplication.VideoWallControl;
using goblin_tools.GenericEventArgs;
using goblin_tools.Logging;
using goblin_tools.Logging.LoggingTypes;
using GoblinUi.Interfaces;

namespace CrComLibUi;

/// <summary>
/// Class for connecting to a Crestron TSW interface running a display project using a Json-based protocol via Crestron CrComLib protocol.
/// Once created, the following methods must be called to build the underlying configuration and listen for a connection:
/// SetUiData(), SetCrestronControl(), SetSystemType(), Initialize(), Connect()
/// </summary>
public class CrComLibUserInterface :
    IUserInterface,
    IUsesApplicationService,
    ICrestronUserInterface,
    IErrorInterface,
    IUiStatusMonitor,
    IDisposable
{
    private protected readonly List<IVueUiComponent> _uiComponents = [];
    private protected readonly Dictionary<uint, Action<string>> _apiHandlerActions = [];
    private protected  BasicTriListWithSmartObject? _ui;
    private protected CrestronControlSystem? _parent;
    private protected UserInterfaceDataContainer? _uiData;
    private protected IApplicationService? _appService;
    private protected uint _ipId;
    private protected bool _disposed;

    ~CrComLibUserInterface()
    {
        Dispose(false);
    }

    public event EventHandler<GenericSingleEventArgs<string>>? OnlineStatusChanged;

    /// <inheritdoc/>
    public bool IsInitialized { get; private set; }

    /// <inheritdoc/>
    public bool IsOnline { get; private set; }

    /// <inheritdoc/>
    public bool IsXpanel { get; private set; }

    /// <inheritdoc/>
    public string Id { get; private set; } = string.Empty;

    /// <inheritdoc/>
    public virtual void Connect()
    {
    }

    /// <inheritdoc/>
    public virtual void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <inheritdoc/>
    public void SetUiData(UserInterfaceDataContainer uiData)
    {
        _uiData = uiData;
        Id = uiData.Id;
        IsXpanel = uiData.Tags.Contains("xpanel");
    }

    /// <inheritdoc/>
    public void SetCrestronControl(CrestronControlSystem parent)
    {
        if (_uiData == null)
        {
            Logger.Error(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                Id,
                "SetCrestronControl() - Call SetUiData() first.");
            
            return;
        }

        _parent = parent;
        _ipId = (uint)_uiData.IpId;
        RebuildInterface();
        _uiComponents.Clear();
        CreateComponents();
    }

    /// <inheritdoc/>
    public virtual void Initialize()
    {
        Logger.Debug(
            LogServiceTypes.Presentation,
            LogDeviceTypes.UserInterface,
            Id,
            "Initialize()");

        IsInitialized = false;
        if (_uiData == null)
        {
            Logger.Error(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                Id,
                "Initialize() - SetUiData() was not called.");
            
            return;
        }

        if (_ui?.Register() != eDeviceRegistrationUnRegistrationResponse.Success)
        {
            Logger.Error(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                Id,
                $"Initialize() - failed to register UI: {_ui?.RegistrationFailureReason}");
            
            return;
        }

        foreach (var component in _uiComponents)
        {
            component.Initialize();
        }

        IsInitialized = true;
    }

    /// <inheritdoc/>
    public void AddDeviceError(string id, string label)
    {
        FindComponent<IErrorInterface>()?.AddDeviceError(id, label);
    }

    /// <inheritdoc/>
    public void ClearDeviceError(string id)
    {
        FindComponent<IErrorInterface>()?.ClearDeviceError(id);
    }

    /// <inheritdoc/>
    public void SetApplicationService(IApplicationService applicationService)
    {
        _appService = applicationService;
    }

    /// <inheritdoc/>
    public void UpdateUserInterfaceStatus(UserInterfaceDataContainer userInterfaceData)
    {
        var component = FindComponent<RoomInfoComponent>();
        component?.UpdateUiStatus(userInterfaceData);
    }
    
    private protected virtual void Dispose(bool disposing)
    {
        if (_disposed) return;
        if (disposing)
        {
            foreach (var component in _uiComponents)
            {
                (component as IDisposable)?.Dispose();
            }

            _uiComponents.Clear();
            DisposeUi();
        }

        _disposed = true;
    }

    private protected virtual void DisposeUi()
    {
        if (_ui == null) return;
        _ui.OnlineStatusChange -= UiOnOnlineStatusChange;
        _ui.SigChange -= UiOnSigChange;
        _ui.UnRegister();
        _ui.Dispose();
    }

    private protected void RebuildInterface()
    {
        DisposeUi();
        if (_uiData == null)
        {
            Logger.Error(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                Id,
                "RebuildInterface() - UI data is null.");
            
            return;
        }

        switch (_uiData.Model.ToUpper())
        {
            case "TSW770":
            case "TSW-770":
            case "TSW770-HTML": // backwards compatability with old configs
                _ui = new Tsw770(_ipId, _parent);
                break;
            
            case "TSW1070":
            case "TSW-1070":
                _ui = new Tsw1070(_ipId, _parent);
                break;
            
            case "TSW570":
            case "TSW-570":
                _ui = new Tsw570(_ipId, _parent);
                break;
            
            case "TSW570P":
            case "TSW-570P":
                _ui = new Tsw570P(_ipId, _parent);
                break;
            
            case "XPANEL":
                _ui = new XpanelForSmartGraphics(_ipId, _parent);
                break;
            
            default:
                Logger.Error(
                    LogServiceTypes.Presentation,
                    LogDeviceTypes.UserInterface,
                    Id,
                    $"RebuildInterface() - Unsupported model: {_uiData.Model}.");
                return;
        }

        _ui.SigChange += UiOnSigChange;
        _ui.OnlineStatusChange += UiOnOnlineStatusChange;
    }

    private protected void UiOnSigChange(BasicTriList currentDevice, SigEventArgs args)
    {
        if (args.Sig.Type != eSigType.String) return;
        if (_apiHandlerActions.TryGetValue(args.Sig.Number, out var handler))
        {
            handler.Invoke(args.Sig.StringValue);
        }
    }

    private protected void UiOnOnlineStatusChange(GenericBase currentDevice, OnlineOfflineEventArgs args)
    {
        IsOnline = args.DeviceOnLine;
        if (IsOnline)
        {
            foreach (var component in _uiComponents)
            {
                component.SendConfig();
            }
        }

        var temp = OnlineStatusChanged;
        temp?.Invoke(this, new GenericSingleEventArgs<string>(Id));
    }

    private protected virtual void CreateComponents()
    {
        if (_ui == null || _uiData == null)
        {
            Logger.Error(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                Id,
                "CreateComponents() - ui or uiData has not been set.");
            
            return;
        }

        if (_appService == null)
        {
            Logger.Error(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                Id,
                "CreateComponents() - Call SetApplicationService() first.");
            
            return;
        }

        try
        {
            Logger.Debug(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                Id,
                "CreateComponents()");
            
            SecurityComponent? securityComponent = null;
            if (_appService is ITechAuthGroupAppService techApp)
            {
                securityComponent = new SecurityComponent(_ui, _uiData, techApp);
                _uiComponents.Add(securityComponent);
                _apiHandlerActions.Add((uint)ApiHooks.Security, securityComponent.HandleSerialResponse);
            }

            var roomInfoComponent = new RoomInfoComponent(_ui, _uiData, _appService, securityComponent);
            _uiComponents.Add(roomInfoComponent);
            _apiHandlerActions.Add((uint)ApiHooks.RoomConfig, roomInfoComponent.HandleSerialResponse);

            var audioComponent = new AudioControlComponent(_ui, _uiData, _appService);
            _uiComponents.Add(audioComponent);
            _apiHandlerActions.Add((uint)ApiHooks.AudioControl, audioComponent.HandleSerialResponse);

            var errorComponent = new ErrorComponent(_ui, _uiData);
            _uiComponents.Add(errorComponent);
            _apiHandlerActions.Add((uint)ApiHooks.Errors, errorComponent.HandleSerialResponse);
            
            var endpointComponent = new EndpointComponent(_ui, _uiData,  _appService);
            _uiComponents.Add(endpointComponent);
            _apiHandlerActions.Add((uint)ApiHooks.Endpoints, endpointComponent.HandleSerialResponse);

            if (_appService is ICameraControlApp camApp)
            {
                var cameraComponent = new CameraControlComponent(_ui, _uiData, camApp);
                _uiComponents.Add(cameraComponent);
                _apiHandlerActions.Add((uint)ApiHooks.Camera, cameraComponent.HandleSerialResponse);
                                
            }

            if (_appService is ICustomEventAppService eventApp)
            {
                var customEventComponent = new CustomEventComponent(_ui, _uiData, eventApp);
                _uiComponents.Add(customEventComponent);
                _apiHandlerActions.Add((uint)ApiHooks.Event, customEventComponent.HandleSerialResponse);
                
            }

            if (_appService is ILightingControlApp lightingApp)
            {
                var lightingComponent = new LightingComponent(_ui, _uiData, lightingApp);
                _uiComponents.Add(lightingComponent);
                _apiHandlerActions.Add((uint)ApiHooks.LightingControl, lightingComponent.HandleSerialResponse);
                
            }

            if (_appService is ITransportControlApp transportApp)
            {
                var transportComponent = new TransportComponent(_ui, _uiData, transportApp);
                _uiComponents.Add(transportComponent);
                _apiHandlerActions.Add((uint)ApiHooks.DeviceControl, transportComponent.HandleSerialResponse);
            }

            if (_appService is IVideoWallApp videoWallApp)
            {
                var videoWallComponent = new VideoWallComponent(_ui, _uiData, videoWallApp);
                _uiComponents.Add(videoWallComponent);
                _apiHandlerActions.Add((uint)ApiHooks.VideoWall, videoWallComponent.HandleSerialResponse);
            }

            if (_appService is IAvRoutingApp routingApp)
            {
                var avComponent = new VideoControlComponent(_ui, _uiData, routingApp);
                _uiComponents.Add(avComponent);
                _apiHandlerActions.Add((uint)ApiHooks.VideoControl, avComponent.HandleSerialResponse);
                
            }

            if (_appService is IDisplayControlApp displayApp)
            {
                var displayComponent = new DisplayControlComponent(_ui, _uiData, displayApp);
                _uiComponents.Add(displayComponent);
                _apiHandlerActions.Add((uint)ApiHooks.DisplayChange, displayComponent.HandleSerialResponse);
            }
        }
        catch (Exception e)
        {
            Logger.Error(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                Id,
                $"CreateComponents() - CreateComponents() - Failed to initialize all components: {e.Message}");
        }
    }

    private protected T? FindComponent<T>()
    {
        foreach (var comp in _uiComponents)
        {
            if (comp is T found)
            {
                return found;
            }
        }

        return default;
    }
}