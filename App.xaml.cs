using System.Windows;
using Microsoft.Win32;
using Microsoft.VisualBasic;
using System.IO.Pipes;
using System.Threading;
using System.Threading.Tasks;
using MyFinance.Security;

namespace MyFinance;

public partial class App : System.Windows.Application
{
    private Mutex? _instanceMutex;
    private bool _ownsInstanceMutex;
    private CancellationTokenSource? _activationServerCancellation;
    private Task? _activationServerTask;
    private string _activationPipeName = string.Empty;
    private bool _pendingActivation;

    public PinService PinService { get; private set; } = null!;
    public static string StartupStage { get; set; } = "Ilova ishga tushmoqda";

    private static string WriteStartupDiagnostic(Exception exception)
    {
        var defaultFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyFinance");
        var logPath = Path.Combine(defaultFolder, "startup-error.txt");
        try
        {
            var dataOverride = Environment.GetEnvironmentVariable(AppStoragePaths.DataRootVariable);
            var folder = string.IsNullOrWhiteSpace(dataOverride) ? defaultFolder : Path.GetFullPath(dataOverride);
            logPath = Path.Combine(folder, "startup-error.txt");
            Directory.CreateDirectory(folder);
            var content = $"Moliyaviy Ko‘makchi startup diagnostic\r\n" +
                          $"Vaqt: {DateTime.Now:yyyy-MM-dd HH:mm:ss}\r\n" +
                          $"Bosqich: {StartupStage}\r\n\r\n" +
                          exception.ToString();
            File.WriteAllText(logPath, content, new System.Text.UTF8Encoding(false));
            return logPath;
        }
        catch (Exception logException)
        {
            return $"Log yozilmadi: {logException.Message}";
        }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        StartupStage = "Yagona nusxa mutex tekshiruvi";
        // Safety guard for a stale Task Scheduler entry from older versions.
        // Reminder-only launches must not reopen the main app or leave a process running.
        if (e.Args.Any(arg => string.Equals(arg, "--check-reminders", StringComparison.OrdinalIgnoreCase)))
        {
            Shutdown();
            return;
        }

        var isolatedProfileRequested = AppStoragePaths.IsolatedModeRequested;
        try
        {
            var mutexName = isolatedProfileRequested ? @"Local\MyFinance-SingleInstance-Test" : @"Local\MyFinance-SingleInstance";
            _instanceMutex = new Mutex(false, mutexName);
            try { _ownsInstanceMutex = _instanceMutex.WaitOne(0); }
            catch (AbandonedMutexException) { _ownsInstanceMutex = true; }
            if (!_ownsInstanceMutex)
            {
                // A second launch asks the already-running foreground instance to restore its window.
                SignalExistingInstance(mutexName);
                Shutdown();
                return;
            }

            _activationPipeName = isolatedProfileRequested
                ? "MoliyaviyKomakchi-Activation-Test"
                : "MoliyaviyKomakchi-Activation";
            StartActivationServer();
        }
        catch (Exception ex)
        {
            MessageBox.Show("Moliyaviy Ko‘makchi yagona nusxa nazoratini ishga tushira olmadi: " + ex.Message, "Moliyaviy Ko‘makchi", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(-1);
            return;
        }


        try
        {
            StartupStage = "Shifrlash xizmati va Windows kalitini tekshirish";
            var storagePaths = AppStoragePaths.Resolve();
            var appData = storagePaths.AppDataFolder;
            var backup = storagePaths.BackupFolder;
            StartupStage = "Interfeys mavzusini yuklash";
            ThemeService.Initialize(appData);
            var security = new SecurityService();
            try
            {
                security.Initialize(appData, backup);
            }
            catch (RecoveryRequiredException)
            {
                MessageBox.Show("Moliyaviy Ko‘makchi shifrlash kaliti ushbu Windows profilida ochilmadi. Davom etish uchun oldin saqlagan MyFinance-Recovery.mfr paketini va 32 belgili tiklash kalitini tanlang.",
                    "Moliyaviy Ko‘makchi — ma'lumotlarni tiklash", MessageBoxButton.OK, MessageBoxImage.Warning);
                var packageDialog = new OpenFileDialog
                {
                    Title = "Moliyaviy Ko‘makchi tiklash paketini tanlang",
                    Filter = "Moliyaviy Ko‘makchi tiklash paketi (*.mfr)|*.mfr",
                    CheckFileExists = true,
                    Multiselect = false
                };
                if (packageDialog.ShowDialog() != true)
                {
                    Shutdown();
                    return;
                }
                var recoveryKey = Interaction.InputBox("32 belgili Moliyaviy Ko‘makchi tiklash kalitini kiriting:", "Tiklash kaliti", "");
                if (string.IsNullOrWhiteSpace(recoveryKey))
                {
                    Shutdown();
                    return;
                }
                security.ImportRecoveryPackage(packageDialog.FileName, recoveryKey);
            }

            StartupStage = "PIN xizmatini yaratish";
            PinService = new PinService(appData);
            StartupStage = "PIN oynasini ochish";
            var gate = new PinGateWindow(PinService);
            if (gate.ShowDialog() != true)
            {
                Shutdown();
                return;
            }
            StartupStage = "Asosiy oynani yaratish";
            var main = new MainWindow(security);
            MainWindow = main;
            StartupStage = "Asosiy oynani ko'rsatish";
            main.Show();
            if (_pendingActivation)
            {
                _pendingActivation = false;
                main.Dispatcher.BeginInvoke(new Action(main.RestoreFromActivation));
            }
            // The main window is the foreground lifetime of the app. Closing it shuts
            // down WPF and releases the mutex and activation pipe.
            ShutdownMode = System.Windows.ShutdownMode.OnMainWindowClose;
            StartupStage = "Ishga tushirish yakunlandi";
        }
        catch (Exception ex)
        {
            var logPath = WriteStartupDiagnostic(ex);
            MessageBox.Show(
                "Moliyaviy Ko‘makchi ishga tushmadi:\n\n" + ex.Message +
                "\n\nBosqich: " + StartupStage +
                "\n\nTo'liq xato tafsiloti: " + logPath,
                "Ishga tushirish xatosi", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(-1);
        }
    }


    private void StartActivationServer()
    {
        _activationServerCancellation = new CancellationTokenSource();
        var token = _activationServerCancellation.Token;
        _activationServerTask = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    using var server = new NamedPipeServerStream(
                        _activationPipeName,
                        PipeDirection.In,
                        1,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await server.WaitForConnectionAsync(token).ConfigureAwait(false);
                    var buffer = new byte[1];
                    var count = await server.ReadAsync(buffer.AsMemory(0, 1), token).ConfigureAwait(false);
                    if (count > 0 && buffer[0] == 1)
                    {
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (MainWindow is MainWindow main)
                                main.RestoreFromActivation();
                            else
                                _pendingActivation = true;
                        }));
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    break;
                }
                catch
                {
                    if (!token.IsCancellationRequested)
                        await Task.Delay(300, token).ConfigureAwait(false);
                }
            }
        }, token);
    }

    private static void SignalExistingInstance(string mutexName)
    {
        var pipeName = mutexName.EndsWith("-Test", StringComparison.OrdinalIgnoreCase)
            ? "MoliyaviyKomakchi-Activation-Test"
            : "MoliyaviyKomakchi-Activation";

        // The primary instance owns the mutex before creating its pipe listener.
        // Retry briefly to cover that small startup race.
        for (var attempt = 0; attempt < 12; attempt++)
        {
            try
            {
                using var client = new NamedPipeClientStream(
                    ".",
                    pipeName,
                    PipeDirection.Out,
                    PipeOptions.CurrentUserOnly);
                client.Connect(250);
                client.WriteByte(1);
                client.Flush();
                return;
            }
            catch
            {
                Thread.Sleep(100);
            }
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { _activationServerCancellation?.Cancel(); } catch { }
        try { _activationServerTask?.Wait(500); } catch { }
        _activationServerCancellation?.Dispose();
        if (_ownsInstanceMutex)
        {
            try { _instanceMutex?.ReleaseMutex(); } catch (ApplicationException) { }
        }
        _instanceMutex?.Dispose();
        base.OnExit(e);
    }

}
