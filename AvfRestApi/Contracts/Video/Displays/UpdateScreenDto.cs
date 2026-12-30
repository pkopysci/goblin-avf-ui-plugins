using System.ComponentModel.DataAnnotations;

namespace AvfRestApi.Contracts.Video.Displays;

public record UpdateScreenDto([Required] bool Position);