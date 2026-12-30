using System.ComponentModel.DataAnnotations;

namespace AvfRestApi.Contracts.Audio;

internal record SetAudioInputDto(
    [Required] bool Mute,
    [Required] int Level
);