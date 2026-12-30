namespace CrComLibUi.Components.RoomInfo;

internal class UserInterfaceData
{
    public string Id { get; init; } = string.Empty;
    public string Model { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public bool IsOnline { get; init; }
    public List<string> Tags { get; init; } = [];
}