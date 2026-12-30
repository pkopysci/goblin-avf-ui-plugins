using AvfRestApi.Configuration;
using AvfRestApi.Tools;
using goblin_tools.Logging;
using goblin_tools.Logging.LoggingTypes;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AvfRestApi.Services;

public sealed class ProgramService : BackgroundService
{
    private readonly ILogger<ProgramService> _logger;
    private readonly IControlSystemContext _controlSystemContext;

    private readonly HostConfig _hostConfig;

    public ProgramService(ILogger<ProgramService> logger, IOptions<HostConfig> hostConfig, IControlSystemContext controlSystemContext)
    {
        _logger = logger;
        _controlSystemContext = controlSystemContext;
        _hostConfig = hostConfig.Value;

        TaskScheduler.UnobservedTaskException += (_, args) => logger.LogError(args.Exception, "An unobserved task exception occurred");
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            Logger.Notice(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                nameof(ProgramService),
                $"AVF REST API started.");
        }
        catch (OperationCanceledException ex) when (ex.CancellationToken == stoppingToken)
        {
            // Ignore
        }
        catch (Exception ex)
        {
            Logger.Error(
                LogServiceTypes.Presentation,
                LogDeviceTypes.UserInterface,
                nameof(ProgramService),
                $"AVF REST API - {ex.Message}");
        }

        return Task.CompletedTask;
    }
}