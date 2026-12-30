using System.ComponentModel.DataAnnotations;

namespace AvfRestApi.Contracts.Audio;

internal record SetAudioRouteDto(
    [Required] string Input,
    [Required] string Output
);