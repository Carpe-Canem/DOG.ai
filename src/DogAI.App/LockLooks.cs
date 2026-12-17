using System.Windows;
using System.Windows.Media;

namespace DogAI.App;

/// <summary>
/// The lock screen's colours, fonts and corners (one look since M42; before it, six: see docs/looks-before-m42.md). The lock screen is a plain WPF window (nothing else may run
/// before the unlock, the web view included), so the values are copied from the tokens at the top of
/// <c>DogAI.UI/wwwroot/css/app.css</c>. Keep the two in step when the colours change.
/// </summary>
public sealed record LockPalette(
    string Bg, string Surface, string Surface2, string Line, string Text, string Muted, string Accent, string Ink, string Bad,
    double Radius, double ButtonRadius, string UiFont, string HeadFont, double FontSize, bool AccentWordmark)
{
    private const string Segoe = "Segoe UI Variable Text, Segoe UI";

    /// <summary>The one look since M42: Workbench dark.</summary>
    public static readonly LockPalette Workbench =
        new("#16181c", "#1c1f24", "#262a31", "#2f343c", "#e6e8eb", "#8d95a2", "#f2a93b", "#1a1206", "#f28b82", 6, 6, Segoe, Segoe, 13.5, false);

    /// <summary>Puts the palette into a window's resources, where the lock screen's styles read it.</summary>
    public void ApplyTo(FrameworkElement target)
    {
        var r = target.Resources;
        r["Bg"] = Brush(Bg);
        r["Surface"] = Brush(Surface);
        r["Surface2"] = Brush(Surface2);
        r["Line"] = Brush(Line);
        r["Text"] = Brush(Text);
        r["Muted"] = Brush(Muted);
        r["Accent"] = Brush(Accent);
        r["Ink"] = Brush(Ink);
        r["Bad"] = Brush(Bad);
        r["Radius"] = new CornerRadius(Radius);
        r["BoxRadius"] = new CornerRadius(Math.Min(Radius, 10));
        r["ButtonRadius"] = new CornerRadius(Math.Min(ButtonRadius, 20));
        r["UiFont"] = new FontFamily(UiFont);
        r["HeadFont"] = new FontFamily(HeadFont);
    }

    public static SolidColorBrush Brush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}
