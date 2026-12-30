using System.ComponentModel.DataAnnotations;
namespace AvfRestApi.Contracts.Audio;

internal record SetAudioLevelDto([Required]int Level);