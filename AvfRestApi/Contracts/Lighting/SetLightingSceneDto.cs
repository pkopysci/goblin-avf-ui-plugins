using System.ComponentModel.DataAnnotations;

namespace AvfRestApi.Contracts.Lighting;

internal record SetLightingSceneDto([Required] string SceneId);