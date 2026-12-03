using MudBlazor;

namespace Gateway.Portal.Presentation;

/// <summary>
/// Portal palette (UX-REVIEW.md item 14). Calm, neutral chrome so the only strong colours
/// on screen are status colours. Secondary is grey on purpose: MudBlazor's default pink
/// made ordinary captions read like warnings. Swap Primary for the FOM brand colour when
/// that's decided.
/// </summary>
public static class PortalTheme
{
    public static readonly MudTheme Theme = new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = "#2F5F8F",
            Secondary = "#5F6B7A",
            Tertiary = "#5F6B7A",
            Info = "#2F6FB0",
            Success = "#2E7D32",
            Warning = "#B26A00",
            Error = "#C62828",
            AppbarBackground = "#1E2A38",
            AppbarText = "#F2F4F7",
            Background = "#F5F6F8",
            BackgroundGray = "#ECEEF1",
            Surface = "#FFFFFF",
            TextPrimary = "rgba(17, 24, 39, 0.92)",
            TextSecondary = "rgba(17, 24, 39, 0.62)",
            LinesDefault = "rgba(17, 24, 39, 0.10)",
            TableLines = "rgba(17, 24, 39, 0.08)",
            Divider = "rgba(17, 24, 39, 0.10)",
        },
        PaletteDark = new PaletteDark
        {
            Primary = "#8AB4E8",
            Secondary = "#9AA5B4",
            Tertiary = "#9AA5B4",
            Info = "#7DB3F0",
            Success = "#66BB6A",
            Warning = "#FFB74D",
            Error = "#EF6461",
            AppbarBackground = "#0F141A",
            AppbarText = "#E6E9EE",
            Background = "#12171D",
            BackgroundGray = "#1A2027",
            Surface = "#1A2027",
            DrawerBackground = "#1A2027",
            TextPrimary = "rgba(255, 255, 255, 0.90)",
            TextSecondary = "rgba(255, 255, 255, 0.62)",
            LinesDefault = "rgba(255, 255, 255, 0.12)",
            TableLines = "rgba(255, 255, 255, 0.08)",
            Divider = "rgba(255, 255, 255, 0.12)",
        },
        LayoutProperties = new LayoutProperties
        {
            DefaultBorderRadius = "8px"
        }
    };
}
