using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using UltimatePlayer.Core.Diagnostics;

namespace UltimatePlayer.Windows;

/// <summary>
/// Instance unique : la première instance garde un mutex et écoute un tube nommé propre à l'utilisateur.
/// Une instance suivante lui transmet ses fichiers par le tube, l'autorise à passer au premier plan,
/// puis se ferme aussitôt.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private readonly string _pipeName;
    private readonly IAppLogger _logger;
    private readonly CancellationTokenSource _stop = new();
    private Mutex? _mutex;
    private Task? _serverLoop;

    private SingleInstance(string scope, IAppLogger logger)
    {
        _pipeName = $"UltimatePlayer.{scope}";
        _logger = logger;
    }

    /// <summary>Fichiers reçus d'une autre instance (levé sur un thread du pool).</summary>
    public event EventHandler<IReadOnlyList<string>>? FilesReceived;

    /// <summary>
    /// Vrai si ce processus est la première instance (il doit continuer) ; faux si les fichiers
    /// ont été transmis à l'instance existante (il doit se fermer).
    /// </summary>
    public bool IsPrimary { get; private set; }

    /// <summary>Tente de devenir l'instance principale, sinon transmet <paramref name="files"/> à l'instance existante.</summary>
    public static SingleInstance Acquire(IReadOnlyList<string> files, IAppLogger logger)
    {
        var scope = CurrentUserScope();
        var instance = new SingleInstance(scope, logger);
        instance._mutex = new Mutex(initiallyOwned: true, $@"Local\UltimatePlayer.{scope}", out var createdNew);
        if (createdNew)
        {
            instance.IsPrimary = true;
            instance._serverLoop = Task.Run(instance.ServeAsync);
            return instance;
        }

        instance._mutex.Dispose();
        instance._mutex = null;
        if (instance.TrySend(files))
        {
            instance.IsPrimary = false;
            return instance;
        }

        // L'instance existante ne répond pas : ce processus s'ouvre normalement plutôt que de perdre le fichier.
        logger.Warn("Instance existante injoignable : ouverture dans une nouvelle fenêtre.");
        instance.IsPrimary = true;
        return instance;
    }

    private bool TrySend(IReadOnlyList<string> files)
    {
        var deadline = DateTime.UtcNow.AddSeconds(3);
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                using var client = new NamedPipeClientStream(".", _pipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
                client.Connect(500);
                WindowHelpers.AllowAnyProcessToTakeForeground();
                var payload = new StringBuilder();
                foreach (var file in files)
                {
                    payload.Append(file).Append('\n');
                }

                payload.Append('\n');
                var bytes = Encoding.UTF8.GetBytes(payload.ToString());
                client.Write(bytes, 0, bytes.Length);
                client.Flush();
                client.WaitForPipeDrain();
                return true;
            }
            catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
            {
                // L'instance principale démarre peut-être encore : nouvel essai.
                Thread.Sleep(100);
            }
        }

        return false;
    }

    private async Task ServeAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(
                    _pipeName,
                    PipeDirection.In,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(_stop.Token).ConfigureAwait(false);

                using var reader = new StreamReader(server, Encoding.UTF8);
                var files = new List<string>();
                while (await reader.ReadLineAsync(_stop.Token).ConfigureAwait(false) is { Length: > 0 } line)
                {
                    files.Add(line);
                }

                if (files.Count > 0)
                {
                    FilesReceived?.Invoke(this, files);
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                _logger.Warn($"Tube d'instance unique : {ex.Message}");
                await Task.Delay(200).ConfigureAwait(false);
            }
        }
    }

    private static string CurrentUserScope()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return identity.User?.Value ?? Environment.UserName;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
        {
            return Environment.UserName;
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        try
        {
            _serverLoop?.Wait(TimeSpan.FromSeconds(1));
        }
        catch (AggregateException)
        {
        }

        if (_mutex is not null)
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
            }

            _mutex.Dispose();
        }

        _stop.Dispose();
    }
}
