using MudBlazor;

namespace WorkReportTool.UI;

/// <summary>
/// MudBlazor theme matching the ledger design from the mockup: ink/stone
/// neutrals with a deep teal primary and a brass secondary, not the default
/// MudBlazor blue/purple.
/// </summary>
public static class AppMudTheme
{
    public static MudTheme Instance { get; } = new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = "#1C6E71",
            Secondary = "#B97A26",
            Background = "#EEF1ED",
            Surface = "#FFFFFF",
            AppbarBackground = "#FFFFFF",
            DrawerBackground = "#FFFFFF",
            TextPrimary = "#171B17",
            TextSecondary = "#5B6459",
            Success = "#3D8F5B",
            Warning = "#C2812A",
            Error = "#C04B3F",
            LinesDefault = "#D7DED4",
        },
        PaletteDark = new PaletteDark
        {
            Primary = "#4FB3AF",
            Secondary = "#D99B45",
            Background = "#11151A",
            Surface = "#181D23",
            AppbarBackground = "#181D23",
            DrawerBackground = "#181D23",
            TextPrimary = "#E7ECE6",
            TextSecondary = "#96A098",
            Success = "#57B67F",
            Warning = "#D99B45",
            Error = "#DD7569",
            LinesDefault = "#2A3139",
        },
        LayoutProperties = new LayoutProperties
        {
            DefaultBorderRadius = "6px",
        },
        Typography = new Typography
        {
            Default = new DefaultTypography { FontFamily = FontStack, FontSize = "0.8125rem" },
            // Matches the original mockup's page-title treatment (.view-head h1:
            // 20px / 650 / -0.1px tracking) — page titles use Typo.h1, not h5.
            H1 = new H1Typography { FontFamily = FontStack, FontSize = "1.25rem", FontWeight = "650", LetterSpacing = "-0.01em" },
            H2 = new H2Typography { FontFamily = FontStack, FontSize = "1.1875rem", FontWeight = "650" },
            H3 = new H3Typography { FontFamily = FontStack, FontSize = "1.0625rem", FontWeight = "650" },
            H4 = new H4Typography { FontFamily = FontStack, FontSize = "1rem", FontWeight = "650" },
            H5 = new H5Typography { FontFamily = FontStack, FontSize = "0.9375rem", FontWeight = "650" },
            H6 = new H6Typography { FontFamily = FontStack, FontSize = "0.9375rem", FontWeight = "650" },
            Subtitle1 = new Subtitle1Typography { FontFamily = FontStack, FontSize = "0.8125rem" },
            Subtitle2 = new Subtitle2Typography { FontFamily = FontStack, FontSize = "0.8125rem", FontWeight = "650" },
            Body1 = new Body1Typography { FontFamily = FontStack, FontSize = "0.8125rem" },
            Body2 = new Body2Typography { FontFamily = FontStack, FontSize = "0.8125rem" },
            Button = new ButtonTypography { FontFamily = FontStack, FontSize = "0.8125rem", FontWeight = "600" },
            Caption = new CaptionTypography { FontFamily = FontStack, FontSize = "0.71875rem" },
            Overline = new OverlineTypography { FontFamily = FontStack, FontSize = "0.6875rem" },
        },
    };

    // MudBlazor's typography variants each carry their own font-family
    // default (not inherited from Typography.Default), so every variant has
    // to be set explicitly — otherwise most text silently stays on
    // MudBlazor's stock font while only a few elements pick up Segoe UI.
    private static readonly string[] FontStack =
        ["Segoe UI Variable Text", "Segoe UI", "system-ui", "sans-serif"];
}
