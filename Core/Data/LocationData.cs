using System.Text.Json;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Data;

/// <summary>Loads Profiles/locations.json (the place names left of the channel box). Data, not code, so a later release can add a
/// place without a code change. A missing or broken file gives an empty book: the place read then finds nothing.</summary>
public static class LocationData
{
    public const string FileName = "locations.json";

    public static LocationBook Load(string profilesDir)
    {
        try
        {
            string path = Path.Combine(profilesDir, FileName);
            if (!File.Exists(path)) return LocationBook.Empty;
            var file = JsonSerializer.Deserialize<LocationFile>(File.ReadAllText(path), Options);
            return new([.. (file?.Places ?? []).Where(p => !string.IsNullOrWhiteSpace(p.Name)).Select(p =>
                new Place(p.Name!, p.Raid, p.Gate, Kind(p.Kind), p.Note, p.Aliases))]);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return LocationBook.Empty; }
    }

    static PlaceKind Kind(string? s) => s switch
    {
        "prep" => PlaceKind.Prep,
        "fight" => PlaceKind.Fight,
        "field" => PlaceKind.Field,
        "town" => PlaceKind.Town,
        "영지" => PlaceKind.Estate,
        "nonraid" => PlaceKind.NonRaid,
        "guardian" => PlaceKind.Guardian,
        _ => PlaceKind.Instance,
    };

    static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    sealed record LocationFile(List<PlaceRow>? Places);
    sealed record PlaceRow(string? Name, string? Raid, string? Gate, string? Kind, string? Note, List<string>? Aliases);
}
