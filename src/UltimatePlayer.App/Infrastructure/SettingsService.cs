using UltimatePlayer.Core.Diagnostics;
using UltimatePlayer.Core.Settings;

namespace UltimatePlayer.App.Infrastructure;

/// <summary>
/// Réglages courants de l'application. Chaque modification est enregistrée dans
/// %APPDATA%\UltimatePlayer\settings.json, regroupée (une écriture au plus toutes les 400 ms).
/// </summary>
public sealed class SettingsService : IDisposable
{
    private readonly SettingsStore _store;
    private readonly DebouncedSaver _saver;
    private readonly IAppLogger _logger;
    private readonly object _gate = new();

    public SettingsService(SettingsStore store, IAppLogger logger)
    {
        _store = store;
        _logger = logger;
        Current = store.Load();
        RecoveredFromCorruption = store.LastLoadRecoveredFromCorruption;
        _saver = new DebouncedSaver(SaveNow);
    }

    /// <summary>Réglages en vigueur (à modifier uniquement via <see cref="Update"/>).</summary>
    public AppSettings Current { get; }

    /// <summary>Le fichier était illisible : une copie .bak a été faite et les valeurs par défaut restaurées.</summary>
    public bool RecoveredFromCorruption { get; }

    public void Update(Action<AppSettings> change)
    {
        lock (_gate)
        {
            change(Current);
            Current.Normalize();
        }

        _saver.Request();
    }

    public void Flush() => _saver.Flush();

    public void Dispose() => _saver.Dispose();

    private void SaveNow()
    {
        AppSettings snapshot;
        lock (_gate)
        {
            snapshot = Current.Clone();
        }

        try
        {
            _store.Save(snapshot);
        }
        catch (Exception ex)
        {
            _logger.Error("Enregistrement des réglages impossible", ex);
        }
    }
}
