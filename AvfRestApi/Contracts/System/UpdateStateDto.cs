using System.ComponentModel.DataAnnotations;

namespace AvfRestApi.Contracts.System;

public record UpdateStateDto([Required]bool State);