using System.ComponentModel.DataAnnotations;

namespace AvfRestApi.Contracts.Cameras;

internal record SetCameraPresetDto(
    [Required] string Preset
);