using System.ComponentModel.DataAnnotations;

namespace AvfRestApi.Contracts.Tuners;

internal record SetTunerTransportDto(
    [Required] string Transport
);