using UltimatePlayer.Core.Diagnostics;
using UltimatePlayer.Tests.Helpers;

namespace UltimatePlayer.Tests.Core;

public class LoggerTests
{
    [Fact]
    public void Le_journal_tourne_sur_cinq_fichiers_de_taille_bornee()
    {
        using var dir = new TempDirectory();
        using (var logger = new RollingFileLogger(dir.Path, maxBytes: 4096, maxFiles: 5))
        {
            var line = new string('x', 200);
            for (var i = 0; i < 500; i++)
            {
                logger.Info($"{i:0000} {line}");
            }
        }

        var files = Directory.GetFiles(dir.Path);
        Assert.Equal(5, files.Length);
        Assert.All(files, f => Assert.True(new FileInfo(f).Length <= 4096, $"{f} dépasse la taille maximale"));
        Assert.Contains("0499", File.ReadAllText(Path.Combine(dir.Path, "UltimatePlayer.log")), StringComparison.Ordinal);
    }

    [Fact]
    public void Chaque_ligne_est_lisible_aussitot_ecrite()
    {
        using var dir = new TempDirectory();
        using var logger = new RollingFileLogger(dir.Path);
        logger.Info("Ouverture : C:\\Vidéos\\clip été.mp4");
        logger.Error("Erreur", new InvalidOperationException("boum"));

        using var stream = new FileStream(logger.CurrentFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        var content = reader.ReadToEnd();
        Assert.Contains("clip été.mp4", content, StringComparison.Ordinal);
        Assert.Contains("boum", content, StringComparison.Ordinal);
    }

    [Fact]
    public void Le_journal_de_performance_n_ecrit_que_s_il_est_actif()
    {
        var logger = new MemoryLogger();
        var tracker = new PerformanceTracker(logger);
        tracker.OpenRequested("clip.mp4", "Flèche");
        tracker.FirstFrame();
        Assert.Empty(logger.Lines);
        Assert.NotNull(tracker.LastOpenDuration);

        tracker.Enabled = true;
        tracker.OpenRequested("clip.mp4", "Flèche");
        tracker.FirstFrame();
        Assert.Single(logger.Lines);
        Assert.Contains("première image", logger.Lines[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Les_etapes_du_demarrage_sont_datees_depuis_le_lancement()
    {
        var logger = new MemoryLogger();
        var started = DateTime.Now.AddMilliseconds(-1500);
        var tracker = new PerformanceTracker(logger, () => started);
        tracker.Milestone("fenêtre affichée");
        Assert.Empty(logger.Lines);

        tracker.Enabled = true;
        tracker.Milestone("fenêtre affichée");
        var line = Assert.Single(logger.Lines);
        Assert.StartsWith("Perf étape : fenêtre affichée (", line, StringComparison.Ordinal);
        Assert.Contains("ms depuis le lancement du processus", line, StringComparison.Ordinal);
    }

    private sealed class MemoryLogger : IAppLogger
    {
        public List<string> Lines { get; } = [];

        public void Info(string message) => Lines.Add(message);

        public void Warn(string message) => Lines.Add(message);

        public void Error(string message, Exception? exception = null) => Lines.Add(message);
    }
}
