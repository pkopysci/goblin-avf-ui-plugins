namespace CrComLibUi.Components.Endpoints;

internal class EndpointData
{
    public string Id { get; init; } =  string.Empty;
    public string Label { get; init; } =  string.Empty;
    public string Model { get; init; } = string.Empty;
    public string Manufacturer { get; init; } = string.Empty;
    public bool IsOnline { get; init; } = false;
}