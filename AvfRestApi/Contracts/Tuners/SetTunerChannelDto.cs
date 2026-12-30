using System.ComponentModel.DataAnnotations;

namespace AvfRestApi.Contracts.Tuners;

internal record SetTunerChannelDto(
    [Required] string Channel
);