namespace AvfRestApi.Contracts.Audio;

internal record ZoneControlDto(
    string Id,
    string Label,
    bool Enabled
);