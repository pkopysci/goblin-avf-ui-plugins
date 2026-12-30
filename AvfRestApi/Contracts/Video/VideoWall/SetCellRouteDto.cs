using System.ComponentModel.DataAnnotations;

namespace AvfRestApi.Contracts.Video.VideoWall;

internal record SetCellRouteDto(
    [Required] string VideoWall,
    [Required] string Canvas,
    [Required] string Cell,
    [Required] string Input
);