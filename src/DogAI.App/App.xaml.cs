using System.IO;
using System.Windows;
using DogAI.Core;
using DogAI.Core.Appearance;
using DogAI.Core.Chat;
using DogAI.Core.Models;
using DogAI.Core.Net;
using DogAI.Core.Privacy;
using DogAI.Core.Search;
using DogAI.Engine;
using DogAI.Core.Settings;
using DogAI.Data;
using DogAI.Hub;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;

namespace DogAI.App;

public partial class App : Application
{
    private ServiceProvider? _services;
    private MemoryLog? _memoryLog;

    /// <summary>Given to a restarted DOG.ai: wait for this process (the old one) to exit before touching any files.</summary>
    public const string AfterArgument = "--after";

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // A restarted DOG.ai waits for the old process first, so renames below never meet files it still holds.
        WaitForPreviousInstance(e.Args);
        // May move the earlier-named per-user folder (DOG-AI) to DOG.ai; see AppPaths.AdoptLegacyFolder.
        var paths = AppPaths.ForProgram();
        paths.EnsureCreated();
        var renamedDatabase = paths.RenameLegacyDatabase();
        // Portable: the engines and libraries inherit this, so their scratch files stay in the folder too.
        paths.UseOwnTempFolder();

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore", Serilog.Events.LogEventLevel.Warning)
            .WriteTo.File(
                Path.Combine(paths.LogsDirectory, "DOG.ai-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14)
            .CreateLogger();

        DispatcherUnhandledException += (_, args) =>
        {
            Log.Fatal(args.Exception, "Unhandled UI exception");
            MessageBox.Show(args.Exception.Message, "DOG.ai hit a problem", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        try
        {
            if (renamedDatabase) Log.Information("Renamed the database from {Old} to {New}.", AppPaths.LegacyDatabaseName, AppPaths.DatabaseName);
            // 0. An erase that was cut short (wrong tries at the lock screen) is finished before anything looks at the data.
            if (DogAI.Core.Privacy.DataWipe.Resume(paths) is { } erased)
            {
                Log.Warning(erased ? "Finished erasing DOG.ai's data." : "DOG.ai's data could not be erased yet: another program holds a file.");
                if (!erased)
                {
                    MessageBox.Show(DogAI.Core.Privacy.AttemptLimit.NotFinished, "DOG.ai", MessageBoxButton.OK, MessageBoxImage.Warning);
                    Shutdown(0);
                    return;
                }
            }
            // The order matters (locked data, M8):
            // 1. A restore waiting from last time is swapped in. This only moves files, so it needs no key, and it has to
            //    come first because a restored backup can bring its own lock.
            if (DatabaseBackup.ApplyPending(paths) is { } restored) Log.Information(restored);
            // 2. A portable folder that was moved or copied is noticed (the saved paths are inside the database, so they
            //    can only be rewritten once it is open).
            if (PortableMove.MovedFrom(paths) is { } movedFrom) Log.Information("This portable folder used to be at {Old}.", movedFrom);
            // 3. Unlock. While the lock screen is up nothing else exists: no services, no tray icon, no global key, no model.
            //    The lock screen is not the main window, so closing it must not end the app by itself.
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            if (Unlock(paths, e.Args.Contains(HiddenArgument)) is not { } key)
            {
                Shutdown(0);
                return;
            }
            // 4. Only now may anything open the database.
            DatabaseBackup.FinishRestore(paths, key.Bytes);
            if (PortableMove.Apply(paths, key.Bytes) is { } moved) Log.Information(moved);

            _services = BuildServices(paths, key);
            var log = _services.GetRequiredService<ILogger<App>>();
            log.LogInformation("DOG.ai starting. Data folder: {Root}{Portable}", paths.Root, paths.IsPortable ? " (portable)" : "");
            _memoryLog = MemoryLog.StartIfAsked();

            var audit = _services.GetRequiredService<NetworkAudit>();
            audit.Recorded += entry =>
            {
                if (!entry.Allowed)
                    log.LogWarning("Blocked {Source} request to {Target} ({Reason})", entry.Source, entry.Target, entry.Reason);
            };

            var engine = _services.GetRequiredService<EngineManager>();
            engine.Output += line => log.LogDebug("engine: {Line}", line);
            string? pictureInputLogged = null;
            var expertsLogged = false;
            engine.Changed += () =>
            {
                if (engine.State == EngineState.Failed) log.LogWarning("Engine failed for {Model}: {Error}", engine.ModelPath, DogAI.Core.Text.ScreenNames.Plain(engine.Error));
                else log.LogInformation("Engine {State} {Model}", engine.State, engine.ModelPath);
                // Picture input (M17): which projector the model was loaded with, or why it was left out. Once per load.
                if (engine.State != EngineState.Ready)
                {
                    pictureInputLogged = null;
                    expertsLogged = false;
                    return;
                }
                // A mixture-of-experts model with its experts in system memory (M24 step 3), or why it was split by
                // layers instead. Once per load, like the picture input.
                if (!expertsLogged)
                {
                    expertsLogged = true;
                    if (engine.ExpertLayersInRam > 0)
                        log.LogInformation("Experts of {Layers} layers kept in system memory, every layer on the graphics card", engine.ExpertLayersInRam);
                    if (engine.ExpertsProblem is { } expertsProblem) log.LogWarning("{Problem}", DogAI.Core.Text.ScreenNames.Plain(expertsProblem));
                }
                var pictureInput = engine.PictureInputProblem ?? engine.Projector;
                if (pictureInput is null || pictureInput == pictureInputLogged) return;
                pictureInputLogged = pictureInput;
                if (engine.PictureInputProblem is { } problem) log.LogWarning("{Problem}", DogAI.Core.Text.ScreenNames.Plain(problem));
                else log.LogInformation("Picture input: loaded with {Projector}", Path.GetFileName(pictureInput));
            };

            var search = _services.GetRequiredService<EmbeddingServer>();
            search.Output += line => log.LogDebug("search engine: {Line}", line);
            search.Changed += () =>
            {
                if (search.Error is { } error) log.LogWarning("Document search model problem: {Error}", DogAI.Core.Text.ScreenNames.Plain(error));
            };

            var pictures = _services.GetRequiredService<DogAI.Engine.Images.ImageServer>();
            // Only the lines its filter lets through: status lines, never one that could carry a prompt. Start errors
            // come only from lines printed before any prompt was sent, so they are safe to log.
            pictures.Logged += line => log.LogInformation("picture engine: {Line}", line);
            var lastPictureError = (string?)null;
            pictures.Changed += () =>
            {
                if (pictures.Error is { } error && error != lastPictureError) log.LogWarning("Picture engine problem: {Error}", DogAI.Core.Text.ScreenNames.Plain(error));
                lastPictureError = pictures.Error;
            };
            // The video engine's lines go through the same kind of filter: status lines only, none sharing a word with
            // a sentence that was sent.
            var video = _services.GetRequiredService<DogAI.Engine.Video.VideoServer>();
            video.Logged += line => log.LogInformation("video engine: {Line}", line);
            var lastVideoError = (string?)null;
            video.Changed += () =>
            {
                if (video.Error is { } error && error != lastVideoError) log.LogWarning("Video engine problem: {Error}", DogAI.Core.Text.ScreenNames.Plain(error));
                lastVideoError = video.Error;
            };
            // Made now, not when the first picture is asked for: it is what makes chat model loads wait for a picture.
            // Its notes say what was moved and the memory numbers, never a prompt.
            _services.GetRequiredService<DogAI.Core.Images.CardCoordinator>().Noted += note => log.LogInformation("Graphics card: {Note}", note);

            await _services.MigrateDogDatabaseAsync();
            await EnsureFirstRunDefaultsAsync(_services, paths);
            await StartModelServicesAsync(_services, log);
            await _services.GetRequiredService<AppearanceState>().LoadAsync();
            await _services.GetRequiredService<DogAI.Core.Stories.StoryOptions>().LoadAsync();
            await _services.GetRequiredService<ChatOptions>().LoadAsync();
            await _services.GetRequiredService<PresetCatalog>().LoadAsync();
            await _services.GetRequiredService<DogAI.Core.Library.LibraryCatalog>().LoadAsync();
            await _services.GetRequiredService<DogAI.Core.Images.ImageModelCatalog>().LoadAsync();
            await _services.GetRequiredService<DogAI.Core.Images.ImagesMemory>().LoadAsync();
            await _services.GetRequiredService<DogAI.Core.Images.SavedPicturePrompts>().LoadAsync();
            await _services.GetRequiredService<DogAI.Core.Video.VideoChoices>().LoadAsync();
            await _services.GetRequiredService<DogAI.Core.Video.VideoLoraCatalog>().LoadAsync();
            await _services.GetRequiredService<DogAI.Core.Video.VideoCheckpointNames>().LoadAsync();
            await _services.GetRequiredService<InterfaceMemory>().LoadAsync();
            await _services.GetRequiredService<InterfaceSize>().LoadAsync();
            await _services.GetRequiredService<DogAI.Core.Voice.VoiceSpeeds>().LoadAsync();

            var window = new MainWindow(_services);
            // WPF takes the first window it ever shows as the main one; after a lock screen that would be a closed window.
            MainWindow = window;
            ShutdownMode = ShutdownMode.OnLastWindowClose;
            window.Show();
            await _services.GetRequiredService<WindowsIntegration>().ApplyAsync();
            await _services.GetRequiredService<AppLock>().StartAsync();
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Startup failed");
            MessageBox.Show(ex.Message, "DOG.ai couldn’t start", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    /// <summary>Given to a DOG.ai restarted by a lock while its window was hidden in the tray: the lock screen waits there too.</summary>
    public const string HiddenArgument = "--hidden";

    /// <summary>
    /// Finds out whether the data is locked and, if so, shows the lock screen until the owner opens it. Returns the key to
    /// run with (<see cref="DatabaseKey.None"/> when there is no lock), or null when DOG.ai should close instead: the owner
    /// closed the lock screen or chose Quit, or the lock file is damaged or missing.
    /// </summary>
    private static DatabaseKey? Unlock(AppPaths paths, bool hidden)
    {
        DataLockState state;
        DogAI.Core.Privacy.LockFile? file;
        try
        {
            state = DataLock.Look(paths, out file);
        }
        catch (DogAI.Core.Privacy.LockFileException ex)
        {
            Log.Fatal("The data lock cannot be read: {Problem}", ex.Message);
            MessageBox.Show(ex.Message, "DOG.ai can’t open your data", MessageBoxButton.OK, MessageBoxImage.Error);
            return null;
        }
        if (state == DataLockState.Off || file is null) return DatabaseKey.None;

        Log.Information("The data is locked ({State}); waiting at the lock screen.", state);
        var screen = new LockWindow(paths, file, state, new WindowsHello());
        // While locked, the tray icon (when it is on) offers nothing but Quit; clicking it shows the lock screen.
        using var tray = file.Tray ? LockedTray(screen) : null;
        if (tray is not null) Log.Information("Locked: tray icon shown with Quit only.");
        var frame = new System.Windows.Threading.DispatcherFrame();
        screen.Closed += (_, _) => frame.Continue = false;
        // Hidden only when there is a tray icon to bring it back with.
        if (!(hidden && tray is not null)) screen.Show();
        System.Windows.Threading.Dispatcher.PushFrame(frame);
        if (screen.Result is null)
        {
            Log.Information("The lock screen was closed without unlocking.");
            return null;
        }
        Log.Information("Unlocked.");
        return screen.Result;
    }

    private static System.Windows.Forms.NotifyIcon LockedTray(LockWindow screen)
    {
        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("Quit", null, (_, _) => screen.Close());
        var tray = new System.Windows.Forms.NotifyIcon
        {
            Text = "DOG.ai (locked)",
            Icon = Environment.ProcessPath is { } exe ? System.Drawing.Icon.ExtractAssociatedIcon(exe) : System.Drawing.SystemIcons.Application,
            ContextMenuStrip = menu,
            Visible = true,
        };
        tray.MouseClick += (_, e) =>
        {
            if (e.Button != System.Windows.Forms.MouseButtons.Left) return;
            screen.Show();
            if (screen.WindowState == WindowState.Minimized) screen.WindowState = WindowState.Normal;
            screen.Activate();
        };
        return tray;
    }

    private static ServiceProvider BuildServices(AppPaths paths, DatabaseKey key)
    {
        var services = new ServiceCollection();
        services.AddLogging(b => b.AddSerilog(dispose: true));
        services.AddSingleton(paths);
        // The key the database opens with during this run (no key when the lock is off). AddDogData reads it.
        services.AddSingleton(key);
        services.AddSingleton<DogAI.Core.Privacy.IHelloSigner, WindowsHello>();
        services.AddSingleton(sp => new DogAI.Core.Privacy.PrivacyLock(paths, key, sp.GetRequiredService<DogAI.Core.Privacy.IHelloSigner>()));
        services.AddSingleton<AppLock>();
        services.AddSingleton<DogAI.Core.Privacy.IAppLock>(sp => sp.GetRequiredService<AppLock>());
        services.AddSingleton<OnlineGate>();
        services.AddSingleton<NetworkAudit>();
        services.AddSingleton<HubHttp>();
        services.AddSingleton<OnlineSession>();
        services.AddSingleton<HfToken>();
        services.AddSingleton(sp => new HuggingFaceClient(sp.GetRequiredService<HubHttp>().Client, sp.GetRequiredService<HfToken>()));
        services.AddSingleton<DownloadManager>();
        services.AddSingleton(sp => new EngineUpdater(sp.GetRequiredService<HubHttp>().Client, sp.GetRequiredService<AppPaths>()));
        services.AddSingleton(sp => new ImageEngineUpdater(sp.GetRequiredService<HubHttp>().Client, sp.GetRequiredService<AppPaths>()));
        services.AddSingleton(sp => new VoiceEngineUpdater(sp.GetRequiredService<HubHttp>().Client, sp.GetRequiredService<AppPaths>()));
        services.AddSingleton<HardwareProbe>();
        services.AddSingleton<ModelLauncher>();
        services.AddSingleton<ModelBenchmark>();
        services.AddSingleton<DogAI.UI.ModelsContext>();
        services.AddSingleton<AppearanceState>();
        services.AddSingleton<IDesktopShell, WpfDesktopShell>();
        services.AddSingleton<LoopbackHttp>();
        services.AddSingleton<LlamaServerLocator>();
        services.AddSingleton<EngineManager>();
        services.AddSingleton<IChatEngine>(sp => sp.GetRequiredService<EngineManager>());
        // The door the card's guests ask at (M21): closed while a video is made, so the document search model and the
        // speech model then run on the processor. The guests and the coordinator share this one.
        services.AddSingleton<DogAI.Core.Images.CardDoor>();
        services.AddSingleton<EmbeddingServer>();
        services.AddSingleton<DogAI.Core.Documents.IEmbedder>(sp => sp.GetRequiredService<EmbeddingServer>());
        services.AddSingleton<DogAI.Engine.Images.SdServerLocator>();
        services.AddSingleton<DogAI.Engine.Images.ImageServer>();
        services.AddSingleton<DogAI.Engine.Images.ExtraTags>();
        // Everything that draws gets the coordinator, which shares the graphics card with the chat model; only the
        // engine's own screens (install, update) know the server itself.
        // It also measures the voice servers (M31), which are built with this meter: they are asked for at each reading.
        services.AddSingleton<DogAI.Core.Images.ICardMeter>(sp => new DogAI.Engine.Images.CardMeter(sp.GetRequiredService<HardwareProbe>(),
            sp.GetRequiredService<EngineManager>(), sp.GetRequiredService<DogAI.Engine.Images.ImageServer>(),
            () => sp.GetRequiredService<DogAI.Engine.Voice.SpeechServers>().All.Select(s => s.ProcessId)));
        // Its guests are the other things that can sit in graphics memory: they make way when the card needs the
        // room, and "Unload everything" lets them go.
        services.AddSingleton(sp => new DogAI.Core.Images.CardCoordinator(sp.GetRequiredService<DogAI.Engine.Images.ImageServer>(),
            sp.GetRequiredService<EngineManager>(), sp.GetRequiredService<DogAI.Core.Images.ICardMeter>(),
            guests: new DogAI.Core.Images.ICardGuest[] { sp.GetRequiredService<EmbeddingServer>() }
                .Concat(sp.GetRequiredService<DogAI.Engine.Voice.SpeechServers>().All)
                .Concat(sp.GetRequiredService<DogAI.Core.Voice.ISpeechRecognizer>() is DogAI.Core.Images.ICardGuest speech ? [speech] : []),
            video: sp.GetRequiredService<DogAI.Engine.Video.VideoServer>(),
            door: sp.GetRequiredService<DogAI.Core.Images.CardDoor>()));
        services.AddSingleton<DogAI.Core.Images.IImageEngine>(sp => sp.GetRequiredService<DogAI.Core.Images.CardCoordinator>());
        // Video (M20): the picture engine's program started with a video model. A clip takes the whole card, so
        // everything that makes one gets the coordinator, never the server itself.
        services.AddSingleton<DogAI.Engine.Video.VideoServer>();
        // LTX-2.3 (M38 step 4): DOG.ai's copies of the owner's checkpoints, made when asked, one at a time, never while a clip is made.
        services.AddSingleton(sp => new DogAI.Engine.Video.LtxCopier(sp.GetRequiredService<DogAI.Core.Images.CardCoordinator>()));
        services.AddSingleton<DogAI.Core.Video.IVideoEngine>(sp => sp.GetRequiredService<DogAI.Core.Images.CardCoordinator>());
        services.AddSingleton<DogAI.Core.Documents.DocumentLibrary>();
        services.AddSingleton<WindowsIntegration>();
        services.AddSingleton<IWindowsIntegration>(sp => sp.GetRequiredService<WindowsIntegration>());
        services.AddSingleton<PresetCatalog>();
        services.AddSingleton(sp => new DogAI.Core.Library.LibraryCatalog(sp.GetRequiredService<IDocumentStore>()));
        services.AddSingleton(sp => new DogAI.Core.Images.ImageModelCatalog(sp.GetRequiredService<IDocumentStore>()));
        services.AddSingleton(sp => new DogAI.Core.Images.ImagesMemory(sp.GetRequiredService<IDocumentStore>()));
        services.AddSingleton(sp => new DogAI.Core.Images.SavedPicturePrompts(sp.GetRequiredService<IDocumentStore>()));
        // The Create tab's boxes and tries: memory only, never saved (M16 step 2).
        services.AddSingleton<DogAI.Core.Images.ImagesSession>();
        services.AddSingleton<DogAI.Core.Images.MakerCheckpoint>();
        // The Video section (M20 step 4): its three remembered controls, and its sentence, frame and tries in memory only.
        services.AddSingleton(sp => new DogAI.Core.Video.VideoChoices(sp.GetRequiredService<IDocumentStore>()));
        services.AddSingleton(sp => new DogAI.Core.Video.VideoLoraCatalog(sp.GetRequiredService<IDocumentStore>()));
        services.AddSingleton(sp => new DogAI.Core.Video.VideoCheckpointNames(sp.GetRequiredService<IDocumentStore>()));
        services.AddSingleton(sp => new RamSpeed(sp.GetRequiredService<IDocumentStore>()));
        services.AddSingleton<DogAI.Core.Video.VideoSession>();
        services.AddSingleton<DogAI.Core.Video.VideoQueue>();
        services.AddSingleton(sp => new InterfaceMemory(sp.GetRequiredService<IDocumentStore>()));
        services.AddSingleton(sp => new InterfaceSize(sp.GetRequiredService<ISettingsStore>()));
        services.AddSingleton<SidePanelDrawer>();
        services.AddSingleton<ReturnPlace>();
        services.AddSingleton<UnsavedForms>();
        services.AddSingleton<ChatService>();
        services.AddSingleton<DogAI.Core.Search.QuickJumpIndex>();
        services.AddSingleton<DogAI.Core.Search.JumpKey>();
        services.AddSingleton<DogAI.Core.Characters.CardBuilder>();
        services.AddSingleton<DogAI.Core.Images.PictureWriter>();
        // Write the lines (M34): the engine drops a connection now and then (twice in 120 answers in step 2); the writer
        // then loads the same model again through the launcher (which takes the card turn) and asks once more.
        services.AddSingleton(sp =>
        {
            var engine = sp.GetRequiredService<EngineManager>();
            var launcher = sp.GetRequiredService<ModelLauncher>();
            return new DogAI.Core.Images.LetteringWriter(engine, async ct =>
            {
                if (engine.ModelPath is { } path) await launcher.LoadAsync(path, engine.ContextLength).ConfigureAwait(false);
            });
        });
        // A try's lettering while DOG.ai is open: memory only, like the try (M34 step 3).
        services.AddSingleton<DogAI.Core.Images.TryLettering>();
        services.AddSingleton<DogAI.Core.Video.VideoWriter>();
        services.AddSingleton<DogAI.Core.Stories.StoryBuilder>();
        services.AddSingleton<DogAI.Core.Stories.StoryOptions>();
        services.AddSingleton<ChatOptions>();
        AddVoice(services);
        services.AddDogData();
        services.AddWpfBlazorWebView();
#if DEBUG
        services.AddBlazorWebViewDeveloperTools();
#endif
        return services.BuildServiceProvider();
    }

    /// <summary>Test runs can replace the microphone with a WAV file and the speakers with a folder of WAV files.</summary>
    public const string TestMicVariable = "DOGAI_TEST_MIC";
    public const string TestSpeakersVariable = "DOGAI_TEST_SPEAKERS";

    private static void AddVoice(IServiceCollection services)
    {
        services.AddSingleton<DogAI.Engine.Voice.AudioDevices>();
        services.AddSingleton<DogAI.Core.Voice.IAudioDevices>(sp => sp.GetRequiredService<DogAI.Engine.Voice.AudioDevices>());
        // Voices on the graphics card (M30 steps 3 and 4): the voice engine's speech servers, one for Chatterbox and one
        // for the owner's cloned voices (Qwen3-TTS), each a guest of the card like the search model, asking at the same
        // door and measuring the card before it comes on.
        services.AddSingleton<DogAI.Engine.Voice.VoiceServerLocator>();
        services.AddSingleton(sp =>
        {
            DogAI.Engine.Voice.SpeechServer Server(DogAI.Core.Voice.CardVoiceModel voice) => new(sp.GetRequiredService<LoopbackHttp>(),
                sp.GetRequiredService<DogAI.Engine.Voice.VoiceServerLocator>(), sp.GetRequiredService<DogAI.Core.Images.ICardMeter>(),
                sp.GetRequiredService<DogAI.Core.Images.CardDoor>(), voice);
            return new DogAI.Engine.Voice.SpeechServers(Server(DogAI.Core.Voice.CardVoiceModel.Chatterbox), Server(DogAI.Core.Voice.CardVoiceModel.Cloned));
        });
        services.AddSingleton<DogAI.Core.Voice.ISpeechSynthesizer>(sp => new DogAI.Engine.Voice.VoiceBox(
            sp.GetRequiredService<ISettingsStore>(), sp.GetRequiredService<DogAI.Engine.Voice.SpeechServers>().Chatterbox,
            sp.GetRequiredService<DogAI.Engine.Voice.SpeechServers>().Cloned, sp.GetRequiredService<DogAI.Core.Voice.IClonedVoiceStore>(),
            sp.GetRequiredService<DogAI.Core.Voice.VoiceSpeeds>()));
        services.AddSingleton<DogAI.Core.Voice.ISpeechRecognizer, DogAI.Engine.Voice.WhisperRecognizer>();
        services.AddSingleton<DogAI.Core.Voice.IMicrophone>(sp =>
            Environment.GetEnvironmentVariable(TestMicVariable) is { Length: > 0 } wav
                ? new DogAI.Engine.Voice.RecordingMicrophone(wav)
                : new DogAI.Engine.Voice.Microphone(sp.GetRequiredService<ISettingsStore>(), sp.GetRequiredService<DogAI.Engine.Voice.AudioDevices>()));
        services.AddSingleton<DogAI.Core.Voice.IAudioOutput>(sp =>
            Environment.GetEnvironmentVariable(TestSpeakersVariable) is { Length: > 0 } folder
                ? new DogAI.Engine.Voice.RecordingSpeakers(folder)
                : new DogAI.Engine.Voice.Speakers(sp.GetRequiredService<ISettingsStore>(), sp.GetRequiredService<DogAI.Engine.Voice.AudioDevices>()));
        services.AddSingleton<DogAI.Core.Voice.ReadAloud>();
        services.AddSingleton<DogAI.Core.Voice.ReplyVoice>();
        services.AddSingleton<DogAI.Core.Voice.Dictation>();
    }

    private static async Task StartModelServicesAsync(IServiceProvider services, Microsoft.Extensions.Logging.ILogger log)
    {
        var settings = await services.GetRequiredService<ISettingsStore>().LoadAsync();
        services.GetRequiredService<HfToken>().Load(settings.HfTokenProtected);
        var engine = services.GetRequiredService<EngineManager>();
        engine.IdleUnloadAfter = settings.IdleUnloadMinutes > 0 ? TimeSpan.FromMinutes(settings.IdleUnloadMinutes) : null;
        engine.UnloadedForIdle += () => log.LogInformation("Model unloaded after {Minutes} idle minutes", settings.IdleUnloadMinutes);

        // How fast this PC's memory is read (M24): what was kept for this PC, else measured now, once, off this thread.
        // The speed guesses of models that run partly from RAM use it; until it is known they take the old 60 GB/s.
        var ramSpeed = services.GetRequiredService<RamSpeed>();
        ramSpeed.Changed += () => log.LogInformation("Memory speed for this PC: {Gbps} GB a second", ramSpeed.Gbps);
        // For checks (the guide's pictures): a speed given for this run, never measured and never kept.
        if (HardwareProbe.TestRamGbps() is { } pretend) ramSpeed.Use(pretend);
        else _ = Task.Run(async () =>
        {
            try
            {
                var card = services.GetRequiredService<DogAI.Core.Images.CardCoordinator>();
                await ramSpeed.EnsureAsync(HardwareProbe.Pc(), () =>
                {
                    // At a quiet moment, not while DOG.ai starts: measured then it read 58 GB a second where this PC reads 79.
                    var measured = RamSpeedMeter.MeasureWhenQuiet(() => engine.State == EngineState.Loading || card.IsBusy, TimeSpan.FromSeconds(20));
                    // The half gigabyte it read goes back to Windows at once.
                    OwnMemory.GiveBack();
                    return measured;
                });
            }
            catch (Exception e)
            {
                log.LogWarning("Memory speed could not be measured or kept: {Reason}", e.Message);
            }
        });

        // The document search model is not stopped between two batches of passages while documents are being indexed.
        var library = services.GetRequiredService<DogAI.Core.Documents.DocumentLibrary>();
        services.GetRequiredService<EmbeddingServer>().KeepWhile = () => library.IsIndexing;

        var downloads = services.GetRequiredService<DownloadManager>();
        var records = services.GetRequiredService<IModelRecordStore>();
        var voices = services.GetRequiredService<DogAI.Core.Voice.ISpeechSynthesizer>();
        var extraTags = services.GetRequiredService<DogAI.Engine.Images.ExtraTags>();
        extraTags.Changed += () =>
        {
            // Counts only: the tags themselves are never logged.
            if (extraTags.Problem is { } problem) log.LogWarning("Extra tags: {Problem}", DogAI.Core.Text.ScreenNames.Plain(problem));
            else log.LogInformation("Extra tags: {State}", extraTags.IsOn ? $"on, {extraTags.Count} extra {(extraTags.Count == 1 ? "tag" : "tags")}" : "off");
        };
        _ = extraTags.LoadAsync(settings.ImageFolder());
        // A copy of an LTX-2.3 checkpoint whose checkpoint was deleted outside DOG.ai (about 29 GB) goes at the start
        // (M38 step 4). Counted only: no checkpoint's name reaches the log.
        var videoRoot = settings.VideoFolder();
        _ = Task.Run(() =>
        {
            try
            {
                if (videoRoot is not null && DogAI.Engine.Video.LtxCheckpointLibrary.DeleteOrphans(videoRoot) is var gone and > 0)
                    log.LogInformation("Video checkpoints: {Count} file(s) of DOG.ai's copies deleted, their checkpoints are gone", gone);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        });
        downloads.Completed += job =>
        {
            log.LogInformation("Downloaded {Repo} {Title} to {Path}", job.Repo, job.Title, job.MainPath);
            // Voice models are not chat models: they get no library record.
            if (job.UseCase == DogAI.UI.Components.Models.VoiceTab.VoiceUse) voices.Refresh();
            // Image models are not chat models either; the Pictures tabs find them by looking in the image folder.
            else if (job.UseCase == DogAI.Core.Images.ImageDownloads.UseCase) { }
            // Nor is the video model (M20 step 3): its tabs find its four files by looking in the video folder.
            else if (job.UseCase == DogAI.Core.Video.VideoDownloads.UseCase) { }
            // Nor a picture model kind's set (M33 step 3: Qwen-Image-2512 and the optional ones), found in its own folder.
            else if (job.UseCase == DogAI.Core.Images.PictureKindDownloads.UseCase) { }
            // Anima's two shared files (M35): files of the picture engine, never a chat-model record.
            else if (job.UseCase == DogAI.Core.Images.AnimaFiles.UseCase) { }
            // The full tag list (Models › On this PC › Pictures › Tags), checked against its pinned SHA-256 by the download itself.
            else if (job.UseCase == DogAI.Engine.Images.ExtraTags.UseCase) _ = extraTags.LoadAsync(Path.GetDirectoryName(Path.GetDirectoryName(job.MainPath)));
            // A projector fetched on its own (Get picture input) is found beside its model by rule at the next load: no record.
            else if (job.UseCase == Projectors.UseCase) { }
            else _ = records.SaveAsync(new ModelRecord { Path = job.MainPath, Repo = job.Repo, Quant = job.Quant, UseCase = job.UseCase });
        };
        await downloads.LoadAsync();

        var reader = services.GetRequiredService<DogAI.Core.Voice.ReadAloud>();
        reader.Changed += () =>
        {
            if (reader.Problem is { } problem) log.LogWarning("Reading aloud stopped: {Problem}", DogAI.Core.Text.ScreenNames.Plain(problem));
        };
        await services.GetRequiredService<DogAI.Core.Voice.ReplyVoice>().LoadAsync();

        // Documents added while no search model was set up, or before the model changed, are indexed now.
        // Nothing starts if every document is already indexed.
        services.GetRequiredService<DogAI.Core.Documents.DocumentLibrary>().StartIndexing();
    }

    /// <summary>After a restart for a restore, the old window may still be closing; wait for it (at most 20 seconds).</summary>
    private static void WaitForPreviousInstance(string[] args)
    {
        var at = Array.IndexOf(args, AfterArgument);
        if (at < 0 || at + 1 >= args.Length || !int.TryParse(args[at + 1], out var pid)) return;
        try
        {
            using var previous = System.Diagnostics.Process.GetProcessById(pid);
            previous.WaitForExit(TimeSpan.FromSeconds(20));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Already gone.
        }
    }

    private static async Task EnsureFirstRunDefaultsAsync(IServiceProvider services, AppPaths paths)
    {
        var store = services.GetRequiredService<ISettingsStore>();
        var settings = await store.LoadAsync();
        // Portable: the models folder is always the one inside the program's folder.
        if (paths.IsPortable)
        {
            var own = paths.SuggestModelsDirectory();
            if (!string.Equals(settings.ModelsDirectory, own, StringComparison.OrdinalIgnoreCase))
                await store.SaveAsync(settings with { ModelsDirectory = own });
        }
        // A restored backup can name a drive this PC does not have; fall back to a folder that exists here.
        else if (settings.ModelsDirectory is null || !DriveExists(settings.ModelsDirectory))
            await store.SaveAsync(settings with { ModelsDirectory = paths.SuggestModelsDirectory() });
    }

    private static bool DriveExists(string folder)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(folder));
            return !string.IsNullOrEmpty(root) && Directory.Exists(root);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _services?.Dispose();
        Log.CloseAndFlush();
        base.OnExit(e);
    }
}
