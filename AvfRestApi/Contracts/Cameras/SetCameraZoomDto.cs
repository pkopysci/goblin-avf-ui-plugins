using System.ComponentModel.DataAnnotations;

namespace AvfRestApi.Contracts.Cameras;

internal record SetCameraZoomDto(
    [Required] [Range(0,100)] int Speed
);