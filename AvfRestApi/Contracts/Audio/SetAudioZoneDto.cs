using System.ComponentModel.DataAnnotations;

namespace AvfRestApi.Contracts.Audio;

internal record SetAudioZoneDto(
    [Required] string Input,
    [Required] string Zone,
    [Required] bool Enable
);