using System.ComponentModel.DataAnnotations;

namespace AvfRestApi.Contracts.Audio;

internal record SetAudioOutputDto(
    [Required] bool Mute,
    [Required] int Level
);