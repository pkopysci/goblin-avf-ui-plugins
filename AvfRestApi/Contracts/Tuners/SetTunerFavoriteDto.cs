using System.ComponentModel.DataAnnotations;

namespace AvfRestApi.Contracts.Tuners;

internal record SetTunerFavoriteDto(
    [Required] string Id
);