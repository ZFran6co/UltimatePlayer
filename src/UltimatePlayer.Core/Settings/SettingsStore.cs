using System.Text.Json;
using UltimatePlayer.Core.Diagnostics;

namespace UltimatePlayer.Core.Settings;

/// <summary>
/// Lecture et écriture du fichier de réglages. La lecture est tolérante : un fichier corrompu
/// est copié en .bak, les valeurs par défaut sont utilisées et l'application démarre normalement.
/// </summary>
public sealed class SettingsStore
{
    private readonly IAppLogger _logger;
    private readonly object _writeGate = new();

    public SettingsStore(string filePath, IAppLogger? logger = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(filePath);
        FilePath = filePath;
        _logger = logger ?? NullLogger.Instance;
    }

    public string FilePath { get; }

    public string BackupPath => FilePath + ".bak";

    /// <summary>Vrai si le dernier chargement a trouvé un fichier illisible (sauvegardé en .bak).</summary>
    public bool LastLoadRecoveredFromCorruption { get; private set; }

    public AppSettings Load()
    {
        LastLoadRecoveredFromCorruption = false;
        try
        {
            if (!File.Exists(FilePath))
            {
                return new AppSettings();
            }

            var bytes = File.ReadAllBytes(FilePath);
            var settings = JsonSerializer.Deserialize(bytes, SettingsJsonContext.Default.AppSettings);
            if (settings is null)
            {
                throw new JsonException("Fichier de réglages vide.");
            }

            return settings.Normalize();
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException or ArgumentException)
        {
            _logger.Warn($"Réglages illisibles ({ex.Message}) : copie en .bak et valeurs par défaut.");
            LastLoadRecoveredFromCorruption = true;
            TryBackupCorruptFile();
            return new AppSettings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Warn($"Réglages inaccessibles ({ex.Message}) : valeurs par défaut.");
            return new AppSettings();
        }
    }

    /// <summary>Écrit les réglages de façon atomique (fichier temporaire puis remplacement).</summary>
    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        lock (_writeGate)
        {
            try
            {
                var directory = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                var bytes = JsonSerializer.SerializeToUtf8Bytes(settings, SettingsJsonContext.Default.AppSettings);
                var temporary = FilePath + ".new";
                File.WriteAllBytes(temporary, bytes);
                File.Move(temporary, FilePath, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.Warn($"Impossible d'enregistrer les réglages : {ex.Message}");
            }
        }
    }

    private void TryBackupCorruptFile()
    {
        try
        {
            File.Copy(FilePath, BackupPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Warn($"Impossible de sauvegarder les réglages corrompus : {ex.Message}");
        }
    }
}
