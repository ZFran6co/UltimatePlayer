using UltimatePlayer.Core.Diagnostics;
using UltimatePlayer.Core.IO;
using UltimatePlayer.Core.Playlist;

namespace UltimatePlayer.Core.Cut;

public enum DeletionOutcome
{
    /// <summary>L'original a été supprimé définitivement.</summary>
    Deleted,

    /// <summary>Suppression refusée par les règles (export non vérifié, clip découpé absent ou modifié) : rien n'a été touché.</summary>
    Refused,

    /// <summary>Échec de la suppression (fichier utilisé, droits insuffisants) : les deux fichiers sont conservés.</summary>
    Failed,

    /// <summary>L'original n'existait déjà plus.</summary>
    AlreadyGone,
}

public sealed record DeletionResult(DeletionOutcome Outcome, string? Reason = null)
{
    public bool Deleted => Outcome == DeletionOutcome.Deleted;
}

/// <summary>
/// Suppression de l'original après un Cut réussi et vérifié, uniquement après un « Oui » explicite.
/// Suppression directe et définitive, sans Corbeille. C'est la seule suppression de fichier de l'application.
/// </summary>
public sealed class OriginalDeletionService
{
    public const int MaxAttempts = 3;

    private readonly IFileOperations _files;
    private readonly IAppLogger _logger;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    public OriginalDeletionService(IFileOperations? files = null, IAppLogger? logger = null, Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _files = files ?? FileOperations.Instance;
        _logger = logger ?? NullLogger.Instance;
        _delay = delay ?? Task.Delay;
    }

    /// <summary>Délai entre deux tentatives : trois tentatives sur environ une seconde.</summary>
    public static TimeSpan RetryDelay { get; } = TimeSpan.FromMilliseconds(500);

    /// <summary>La fenêtre de confirmation ne peut être proposée qu'après un export réussi ET vérifié.</summary>
    public static bool CanOfferDeletion(CutResult? result) =>
        result is { Success: true, Cancelled: false, Verified: not null };

    /// <summary>
    /// Supprime l'original. À n'appeler qu'après un clic explicite sur « Oui, supprimer l'original ».
    /// </summary>
    /// <param name="cut">Résultat de l'export.</param>
    /// <param name="releaseOriginalAsync">
    /// Ouvre le nouveau clip dans le lecteur et relâche l'original (qui n'est alors plus utilisé par l'application).
    /// </param>
    public async Task<DeletionResult> DeleteOriginalAsync(CutResult cut, Func<Task> releaseOriginalAsync, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cut);
        ArgumentNullException.ThrowIfNull(releaseOriginalAsync);

        if (!CanOfferDeletion(cut))
        {
            return Refuse("Export non vérifié : la suppression de l'original est refusée.");
        }

        var verified = cut.Verified!;

        // 1. Revérification du nouveau fichier.
        if (PathComparison.AreSame(Path.GetFullPath(verified.SourcePath), Path.GetFullPath(verified.OutputPath)))
        {
            return Refuse("Le clip découpé et l'original sont le même fichier.");
        }

        if (!_files.FileExists(verified.OutputPath))
        {
            return Refuse("Le clip découpé est introuvable : l'original est conservé.");
        }

        long length;
        try
        {
            length = _files.GetLength(verified.OutputPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Refuse($"Le clip découpé est inaccessible ({ex.Message}) : l'original est conservé.");
        }

        if (length <= 0)
        {
            return Refuse("Le clip découpé est vide : l'original est conservé.");
        }

        if (length != verified.OutputLength)
        {
            return Refuse("Le clip découpé a changé depuis sa vérification : l'original est conservé.");
        }

        if (!_files.FileExists(verified.SourcePath))
        {
            return new DeletionResult(DeletionOutcome.AlreadyGone, "L'original n'existe déjà plus.");
        }

        // 2. Le lecteur ouvre le nouveau clip et relâche l'original.
        await releaseOriginalAsync().ConfigureAwait(true);

        // 3. Suppression, avec trois tentatives si le fichier est verrouillé.
        Exception? lastError = null;
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                _files.DeleteFile(verified.SourcePath);
                _logger.Info($"Original supprimé définitivement après Cut vérifié : {verified.SourcePath} (clip conservé : {verified.OutputPath})");
                return new DeletionResult(DeletionOutcome.Deleted);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                lastError = ex;
                if (attempt < MaxAttempts)
                {
                    await _delay(RetryDelay, cancellationToken).ConfigureAwait(true);
                }
            }
        }

        // 4. Échec : motif donné, les deux fichiers sont conservés.
        var reason = lastError switch
        {
            UnauthorizedAccessException => "Droits insuffisants pour supprimer l'original. Les deux fichiers sont conservés.",
            _ => "L'original est utilisé par un autre programme. Les deux fichiers sont conservés.",
        };
        _logger.Warn($"Suppression de l'original en échec ({lastError?.Message}) : {verified.SourcePath}");
        return new DeletionResult(DeletionOutcome.Failed, reason);
    }

    private DeletionResult Refuse(string reason)
    {
        _logger.Warn($"Suppression refusée : {reason}");
        return new DeletionResult(DeletionOutcome.Refused, reason);
    }
}
