using AvfRestApi.Contracts.System;
using GoblinApplication;
using goblin_tools.Logging;
using goblin_tools.Logging.LoggingTypes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace AvfRestApi.Endpoints;

internal static class SystemEndpoints
{
    private static IApplicationService? _appService;

    public static RouteGroupBuilder MapSystemEndpoints(this WebApplication app, IApplicationService service)
    {
        _appService = service;
        var group = app.MapGroup("system");

        group.MapGet("/info", () =>
        {
            try
            {
                var roomInfo = _appService.GetRoomInfo();
                var dto = new SystemInfoDto(
                    Id: roomInfo.Id,
                    Label: roomInfo.Label,
                    Manufacturer: string.Empty,
                    Model: string.Empty,
                    HelpContact: roomInfo.HelpContact,
                    SystemType: roomInfo.SystemType,
                    Tags: roomInfo.Tags);

                return Results.Ok(dto);
            }
            catch (Exception e)
            {
                Logger.Error(
                    LogServiceTypes.Presentation,
                    LogDeviceTypes.UserInterface,
                    nameof(SystemEndpoints),
                    $"AVF REST API - Get room info - {e.Message}");
                
                return Results.Problem("Internal Server Error");
            }
        }).WithName("Info");

        group.MapGet("/userInterfaces", () =>
        {
            try
            {
                var allUis = _appService.GetAllUserInterfaces();
                List<UserInterfaceDto> dtos = [];
                foreach (var ui in allUis)
                {
                    List<MenuItemDto> menu = [];
                    foreach (var item in ui.MenuItems)
                    {
                        menu.Add(new MenuItemDto(
                            Id: item.Id,
                            Label: item.Label,
                            Control: item.Control,
                            Icon: item.Icon,
                            Tags: item.Tags));
                    }


                    dtos.Add(new UserInterfaceDto(
                        Id: ui.Id,
                        Label: ui.Label,
                        Manufacturer: ui.Manufacturer,
                        Model: ui.Model,
                        Tags: ui.Tags,
                        IsOnline: ui.IsOnline,
                        IpId: ui.IpId,
                        MenuItems: menu
                    ));
                }

                return Results.Ok(dtos);
            }
            catch (Exception e)
            {
                Logger.Error(
                    LogServiceTypes.Presentation,
                    LogDeviceTypes.UserInterface,
                    nameof(SystemEndpoints),
                    $"AVF REST API - Get user interface - {e.Message}");
                
                return Results.Problem("Internal Server Error");
            }
        }).WithName("UserInterfaces");

        group.MapGet("/userInterfaces/{id}", (string id) =>
        {
            try
            {
                var found = _appService.GetAllUserInterfaces().FirstOrDefault(u => u.Id == id);
                if (found == null)
                {
                    return Results.NotFound();
                }

                List<MenuItemDto> menu = [];
                foreach (var item in found.MenuItems)
                {
                    menu.Add(new MenuItemDto(
                        Id: item.Id,
                        Label: item.Label,
                        Control: item.Control,
                        Icon: item.Icon,
                        Tags: item.Tags
                    ));
                }

                return Results.Ok(new UserInterfaceDto(
                    Id: found.Id,
                    Label: found.Label,
                    Manufacturer: found.Manufacturer,
                    Model: found.Model,
                    Tags: found.Tags,
                    IsOnline: found.IsOnline,
                    IpId: found.IpId,
                    MenuItems: menu
                ));
            }
            catch (Exception e)
            {
                Logger.Error(
                    LogServiceTypes.Presentation,
                    LogDeviceTypes.UserInterface,
                    nameof(SystemEndpoints),
                    $"AVF REST API - Get user interface {id} - {e.Message}");
                
                return Results.Problem("Internal Server Error");
            }
        });

        group.MapGet("/state", () =>
        {
            try
            {
                return Results.Ok(new UseStateDto(State: _appService.CurrentSystemState));
            }
            catch (Exception e)
            {
                Logger.Error(
                    LogServiceTypes.Presentation,
                    LogDeviceTypes.UserInterface,
                    nameof(SystemEndpoints),
                    $"AVF REST API - Get system state - {e.Message}");
                
                return Results.Problem("Internal Server Error");
            }
        });

        group.MapPut("/state", (UpdateStateDto stateDto) =>
        {
            try
            {
                if (stateDto.State)
                {
                    _appService.SetActive();
                }
                else
                {
                    _appService.SetStandby();
                }
                
                return Results.NoContent();
            }
            catch (Exception e)
            {
                Logger.Error(
                    LogServiceTypes.Presentation,
                    LogDeviceTypes.UserInterface,
                    nameof(SystemEndpoints),
                    $"AVF REST API - Put system state - {e.Message}");
                
                return Results.Problem("Internal Server Error");
            }
        });

        return group;
    }
}