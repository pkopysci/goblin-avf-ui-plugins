using System.ComponentModel.DataAnnotations;

namespace AvfRestApi.Contracts.Cameras;

internal record SetCameraPowerDto(
    [Required] bool State
);