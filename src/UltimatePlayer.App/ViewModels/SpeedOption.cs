using CommunityToolkit.Mvvm.ComponentModel;
using UltimatePlayer.Core.Playback;

namespace UltimatePlayer.App.ViewModels;

/// <summary>Une vitesse du menu « Vitesse » (la vitesse choisie est cochée).</summary>
public sealed partial class SpeedOption(double value) : ObservableObject
{
    public double Value { get; } = value;

    public string Label { get; } = PlaybackSpeeds.IsNormal(value) ? "Normale (1x)" : PlaybackSpeeds.Format(value);

    /// <summary>« Ralenti », « Vitesse normale » ou « Lecture accélérée » au-dessus de la première vitesse de chaque famille.</summary>
    public string? GroupHeader { get; } = PlaybackSpeeds.GroupHeader(value);

    public bool HasGroupHeader => GroupHeader is not null;

    [ObservableProperty]
    private bool _isSelected;

    /// <summary>Nom lu par les lecteurs d'écran et UI Automation pour la ligne du menu (« 2x »).</summary>
    public override string ToString() => Label;
}
