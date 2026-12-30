using System.ComponentModel.DataAnnotations;

namespace AvfRestApi.Contracts.Audio;

public record SetAudioMuteDto([Required] bool Mute);