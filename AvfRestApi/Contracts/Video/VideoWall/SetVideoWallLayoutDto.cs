using System.ComponentModel.DataAnnotations;

namespace AvfRestApi.Contracts.Video.VideoWall;

internal record SetVideoWallLayoutDto(
    [Required] string VideoWall,
    [Required] string Canvas,
    [Required] string Layout
);
