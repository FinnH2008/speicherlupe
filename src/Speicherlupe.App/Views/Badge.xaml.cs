using System.Windows;
using System.Windows.Controls;
using Speicherlupe.Core;

namespace Speicherlupe.App.Views;

/// <summary>Sagt mit Zeichen und Wort, wie sicher das Löschen ist.</summary>
public partial class Badge : UserControl
{
    public static readonly DependencyProperty SafetyProperty = DependencyProperty.Register(nameof(Safety), typeof(Safety), typeof(Badge),
        new PropertyMetadata(Safety.Check, (d, _) => ((Badge)d).Fill()));
    public Safety Safety { get => (Safety)GetValue(SafetyProperty); set => SetValue(SafetyProperty, value); }

    public Badge() { InitializeComponent(); Fill(); }

    private void Fill()
    {
        var (glyph, label, color) = Safety switch
        {
            Safety.Safe => ("\uE73E", "Unbedenklich", "Good"),
            Safety.Check => ("\uE7BA", "Erst prüfen", "Warn"),
            _ => ("\uE72E", "Nicht von Hand löschen", "Stop"),
        };
        Glyph.Text = glyph;
        Label.Text = label;
        Glyph.SetResourceReference(TextBlock.ForegroundProperty, color);
        Label.SetResourceReference(TextBlock.ForegroundProperty, color);
    }
}
