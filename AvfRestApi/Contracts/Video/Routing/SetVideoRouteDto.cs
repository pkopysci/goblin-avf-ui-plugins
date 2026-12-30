using System.ComponentModel.DataAnnotations;

namespace AvfRestApi.Contracts.Video.Routing;

internal record SetVideoRouteDto(
    [Required] string Input,
    [Required] string Output
);