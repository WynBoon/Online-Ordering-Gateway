using Gateway.Domain.Enums;
using MudBlazor;

namespace Gateway.Portal.Presentation;

/// <summary>The one place a <see cref="Tone"/> becomes a MudBlazor colour and icon.</summary>
public static class ToneStyle
{
    public static Color Color(Tone tone) => tone switch
    {
        Tone.Good => MudBlazor.Color.Success,
        Tone.Attention => MudBlazor.Color.Warning,
        Tone.Problem => MudBlazor.Color.Error,
        _ => MudBlazor.Color.Default
    };

    public static string Icon(Tone tone) => tone switch
    {
        Tone.Good => Icons.Material.Outlined.CheckCircle,
        Tone.Attention => Icons.Material.Outlined.HourglassTop,
        Tone.Problem => Icons.Material.Outlined.ErrorOutline,
        _ => Icons.Material.Outlined.Info
    };

    public static string LaneName(Lane lane) => lane switch
    {
        Lane.Channel => "Channel",
        Lane.Pos => "POS",
        Lane.Callback => "Callback",
        Lane.Status => "Status",
        Lane.Menu => "Menu",
        _ => "Other"
    };

    public static Color StoreStateColor(StoreState state) => state switch
    {
        StoreState.Active => MudBlazor.Color.Success,
        StoreState.Paused => MudBlazor.Color.Warning,
        StoreState.Deactivated => MudBlazor.Color.Dark,
        _ => MudBlazor.Color.Default
    };

    public static string StoreStateBorder(StoreState state) => state switch
    {
        StoreState.Active => "var(--mud-palette-success)",
        StoreState.Paused => "var(--mud-palette-warning)",
        _ => "var(--mud-palette-lines-default)"
    };

    public static string PosLabel(PosType? type) => type switch
    {
        PosType.Pilot => "Pilot UAT",
        PosType.PilotLive => "Pilot Live",
        PosType.Gaap => "GAAP",
        _ => "No POS"
    };
}
