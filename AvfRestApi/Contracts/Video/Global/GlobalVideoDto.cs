using System.ComponentModel.DataAnnotations;

namespace AvfRestApi.Contracts.Video.Global;

internal record GlobalVideoDto(bool Blank, bool Freeze);

internal record SetGlobalVideoDto([Required] bool Blank, [Required] bool Freeze);