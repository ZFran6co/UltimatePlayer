namespace UltimatePlayer.Core.Cut;

/// <summary>Mode de découpage.</summary>
public enum CutMode
{
    /// <summary>Copie des flux sans réencodage : début aligné sur l'image clé précédente, quelques secondes.</summary>
    Fast,

    /// <summary>Vidéo réencodée en H.264 pour couper à l'image près ; audio copié.</summary>
    Precise,
}

/// <summary>Choix de l'encodeur du mode précis.</summary>
public enum CutEncoderPreference
{
    /// <summary>NVENC (h264_nvenc) si la carte l'accepte, vérifié au lancement de l'export ; sinon libx264.</summary>
    Auto,

    /// <summary>Processeur (libx264, CRF 18, preset medium).</summary>
    Cpu,
}

/// <summary>Demande de découpage d'un passage de vidéo.</summary>
public sealed record CutRequest(string SourcePath, TimeSpan Start, TimeSpan End, CutMode Mode, CutEncoderPreference Encoder = CutEncoderPreference.Auto)
{
    public TimeSpan SelectionDuration => End - Start;
}

/// <summary>Étape de l'export.</summary>
public enum CutPhase
{
    Preparing,
    Exporting,
    Verifying,
    Finalizing,
}

/// <summary>Avancement de l'export.</summary>
/// <param name="Phase">Étape en cours.</param>
/// <param name="Fraction">Avancement de l'export (0 à 1), <c>null</c> si inconnu.</param>
/// <param name="Remaining">Temps restant estimé d'après la vitesse d'encodage mesurée, <c>null</c> si inconnu.</param>
/// <param name="EncodingSpeed">Vitesse mesurée (ligne speed de -progress), par exemple 2,5 pour « 2.5x ».</param>
public readonly record struct CutProgress(CutPhase Phase, double? Fraction = null, TimeSpan? Remaining = null, double? EncodingSpeed = null);

/// <summary>
/// Preuve qu'un clip produit par le Cut a passé toutes les vérifications. Seul ce jeton permet
/// de proposer la suppression de l'original.
/// </summary>
public sealed record VerifiedCut(string SourcePath, string OutputPath, long OutputLength, TimeSpan OutputDuration, DateTime VerifiedAtUtc);

/// <summary>Résultat d'un export.</summary>
public sealed record CutResult
{
    public bool Success { get; init; }

    public bool Cancelled { get; init; }

    /// <summary>Nom final du clip (après renommage), si l'export a réussi.</summary>
    public string? OutputPath { get; init; }

    /// <summary>Explication en français de l'échec.</summary>
    public string? FailureReason { get; init; }

    /// <summary>Renseigné uniquement si le fichier produit a passé toutes les vérifications.</summary>
    public VerifiedCut? Verified { get; init; }

    /// <summary>Début réel du clip (image clé en mode rapide, début demandé en mode précis).</summary>
    public TimeSpan? ActualStart { get; init; }

    /// <summary>Encodeur vidéo utilisé (« copy », « libx264 », « h264_nvenc »).</summary>
    public string? VideoEncoder { get; init; }

    public static CutResult Failed(string reason) => new() { FailureReason = reason };

    public static CutResult WasCancelled() => new() { Cancelled = true, FailureReason = "Export annulé : l'original est intact." };
}
