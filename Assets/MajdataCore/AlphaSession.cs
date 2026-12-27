using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;

namespace MajdataCore
{
    // Shared by Unity, Edit and Launcher. No Unity or WPF dependencies.
    public sealed class AlphaSession
    {
        public string Id = "";
        public int Slot;
        public int ViewPort;
        public int EditPort;
        public int PetPort;
        public int EditPid;
        public long EditStart;
        public int ViewPid;
        public long ViewStart;
        public long Created;
        public string Label { get { return Slot.ToString("00"); } }
        public string ColorHex { get { return Colors[(Slot - 1) % Colors.Length]; } }
        private static readonly string[] Colors = { "#3DA5FF", "#C779EF", "#36C9A0", "#F3AA43", "#F57391", "#65CEDB", "#A7C957", "#B39DDB" };
        public string DirectoryPath { get { return Path.Combine(Root, Id); } }
        public static string InstallRoot
        {
            get
            {
#if UNITY_EDITOR
                return Directory.GetCurrentDirectory();
#else
                if (MacSystem.IsMac) return MacSystem.DataRoot;
#if UNITY_5_3_OR_NEWER
                var directory = new DirectoryInfo(Path.GetDirectoryName(UnityEngine.Application.dataPath));
#else
                var directory = new DirectoryInfo(AppContext.BaseDirectory);
#endif
                if (directory.Name == "Managed" && directory.Parent.Name.EndsWith("_Data", StringComparison.OrdinalIgnoreCase))
                    directory = directory.Parent.Parent;
                if (directory.Parent?.Name.Equals("App", StringComparison.OrdinalIgnoreCase) == true)
                    directory = directory.Parent.Parent;
                return directory.FullName;
#endif
            }
        }
        public static string EditorDataRoot { get { return Path.Combine(InstallRoot, "App", "MajdataEdit"); } }
        // Writable counterpart of a program folder. A signed macOS bundle must stay unmodified.
        public static string DataFolder(string programFolder) => MacSystem.IsMac ? EditorDataRoot : programFolder;
        public static long StartTicks(Process process) =>
            MacSystem.IsMac ? MacSystem.StartTicks(process.Id) : process.StartTime.ToUniversalTime().Ticks;
        public static string Root
        {
            get
            {
#if ALPHA_SESSION_TESTS
                return Environment.GetEnvironmentVariable("MAJDATA_SESSION_TEST_ROOT");
#else
                return Path.Combine(EditorDataRoot, "Cache", "Sessions");
#endif
            }
        }
        public static bool IsRegisteredProcess(int pid, bool view)
        {
            return List().Any(s => view ? s.ViewPid == pid && IsProcess(s.ViewPid, s.ViewStart)
                : s.EditPid == pid && IsProcess(s.EditPid, s.EditStart));
        }
        private static readonly Lazy<AlphaSession> current = new Lazy<AlphaSession>(() => FromArguments(Environment.GetCommandLineArgs()));
        private static AlphaSession automaticSession;
        private static readonly HashSet<string> cleanedChartFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public static AlphaSession Current { get { return automaticSession ?? current.Value; } }
        public static void EnsureEditorSession()
        {
            if (Current == null) automaticSession = Create(false);
        }
        public bool ShowIdentity { get { return File.Exists(Path.Combine(DirectoryPath, "identity")); } }
        public bool IsBackgroundWorker { get { return File.Exists(Path.Combine(DirectoryPath, "background-worker")); } }
        public static void EnableIdentities()
        {
            foreach (var session in List())
                File.WriteAllText(Path.Combine(session.DirectoryPath, "identity"), "1");
        }
        public static string ViewEndpoint { get { return "http://localhost:" + (Current == null ? 8013 : Current.ViewPort) + "/"; } }
        // For a numeric address .NET's HttpListener looks up this computer's own name. On macOS that asks the user
        // for access to the local network and holds the editor until the question is answered.
        public static string EditEndpoint { get { return (MacSystem.IsMac ? "http://localhost:" : "http://127.0.0.1:") + (Current == null ? 8014 : Current.EditPort) + "/"; } }
        public static string PetEndpoint { get { return "http://127.0.0.1:" + (Current == null ? 8015 : Current.PetPort) + "/pet"; } }
        public static string FileName(string name)
        {
            return Current == null ? name : Path.GetFileNameWithoutExtension(name) + "-" + Current.Id + Path.GetExtension(name);
        }
        public static string ChartWorkFile(string chartFolder, string name)
        {
            CleanLegacyChartWork(chartFolder);
            var folder = Current == null
                ? Path.Combine(EditorDataRoot, "Cache", "ChartWork",
                    Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture))
                : Path.Combine(Current.DirectoryPath, "ChartWork");
            Directory.CreateDirectory(folder);
            return Path.Combine(folder, FileName(name));
        }
        private static void CleanLegacyChartWork(string chartFolder)
        {
            var folder = Path.GetFullPath(chartFolder);
            lock (cleanedChartFolders)
            {
                if (!cleanedChartFolders.Add(folder)) return;
            }
            var legacy = Path.Combine(folder, ".majdata");
            if (!Directory.Exists(legacy)) return;
            var activeIds = new HashSet<string>(List().Select(session => session.Id), StringComparer.OrdinalIgnoreCase);
            foreach (var path in Directory.EnumerateFiles(legacy))
            {
                var name = Path.GetFileName(path);
                var prefix = name.StartsWith("majdata-", StringComparison.OrdinalIgnoreCase) ? "majdata-"
                    : name.StartsWith("majSetting-", StringComparison.OrdinalIgnoreCase) ? "majSetting-"
                    : name.StartsWith("out-", StringComparison.OrdinalIgnoreCase) ? "out-" : null;
                if (prefix == null || name.Length != prefix.Length + 32 + (prefix == "out-" ? 4 : 5) ||
                    !name.EndsWith(prefix == "out-" ? ".wav" : ".json", StringComparison.OrdinalIgnoreCase))
                    continue;
                var id = name.Substring(prefix.Length, 32);
                if (!Guid.TryParseExact(id, "N", out _) || activeIds.Contains(id) ||
                    !name.Equals(prefix + id + (prefix == "out-" ? ".wav" : ".json"), StringComparison.OrdinalIgnoreCase))
                    continue;
                try { File.Delete(path); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    Trace.WriteLine($"Could not remove old chart work file {path}: {error.Message}");
                }
            }
            try
            {
                if (!Directory.EnumerateFileSystemEntries(legacy).Any())
                    Directory.Delete(legacy);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Trace.WriteLine($"Could not remove old chart work directory {legacy}: {error.Message}");
            }
        }
        public static string PipeName { get { return Current == null ? "majdataRec" : "majdataRec-" + Current.Id; } }
        public static string SettingsPath(string baseline)
        {
            if (Current == null) return baseline;
            Directory.CreateDirectory(Current.DirectoryPath);
            var path = Path.Combine(Current.DirectoryPath, Path.GetFileName(baseline));
            if (!File.Exists(path) && File.Exists(baseline)) File.Copy(baseline, path, false);
            return path;
        }
        public static AlphaSession FromArguments(string[] args)
        {
            var index = Array.IndexOf(args, "--alpha-session");
            if (index < 0) return null;
            Guid guid;
            if (index + 1 >= args.Length || !Guid.TryParseExact(args[index + 1], "N", out guid))
                throw new ArgumentException("Invalid --alpha-session identifier.");
            return Read(guid.ToString("N"));
        }
        public static AlphaSession Create(bool identified = true)
        {
            return WithRegistryLock(() =>
            {
                Directory.CreateDirectory(Root);
                var occupied = new HashSet<int>(List().Select(s => s.Slot));
                for (int slot = 1; slot <= 1000; slot++)
                {
                    if (occupied.Contains(slot)) continue;
                    int port = 18010 + slot * 3;
                    if (!PortsAvailable(port)) continue;
                    var session = new AlphaSession { Id = Guid.NewGuid().ToString("N"), Slot = slot,
                        ViewPort = port, EditPort = port + 1, PetPort = port + 2, Created = DateTime.UtcNow.Ticks };
                    Directory.CreateDirectory(session.DirectoryPath);
                    if (identified) File.WriteAllText(Path.Combine(session.DirectoryPath, "identity"), "1");
                    session.Write();
                    return session;
                }
                throw new IOException("No free Edit/View port group is available.");
            });
        }
        private static bool PortsAvailable(int port)
        {
            var listeners = new List<TcpListener>();
            try
            {
                for (int i = 0; i < 3; i++)
                {
                    var listener = new TcpListener(IPAddress.Loopback, port + i);
                    listener.Server.ExclusiveAddressUse = true;
                    listeners.Add(listener); listener.Start();
                }
                return true;
            }
            catch (SocketException) { return false; }
            finally { foreach (var listener in listeners) listener.Stop(); }
        }
        public static List<AlphaSession> List()
        {
            var result = new List<AlphaSession>();
            if (!Directory.Exists(Root)) return result;
            foreach (var dir in Directory.GetDirectories(Root))
            {
                // RoomCache and RecordBatches live beside the sessions.
                if (!Guid.TryParseExact(Path.GetFileName(dir), "N", out _)) continue;
                try
                {
                    var item = Read(Path.GetFileName(dir));
                    if (item.IsAlive || DateTime.UtcNow.Ticks - item.Created < TimeSpan.FromMinutes(2).Ticks)
                        result.Add(item);
                    else if ((new DirectoryInfo(dir).Attributes & FileAttributes.ReparsePoint) == 0)
                    {
                        try { Directory.Delete(dir, true); }
                        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                        { Trace.WriteLine($"Could not remove expired session {dir}: {error.Message}"); }
                    }
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException || e is ArgumentException) { }
            }
            return result.OrderBy(s => s.Slot).ToList();
        }
        public bool IsAlive { get { return IsProcess(EditPid, EditStart) || IsProcess(ViewPid, ViewStart); } }
        public void PublishViewState(bool recording, long generation, int dynamicMuri = 0, string[] details = null)
        {
            using (var process = Process.GetCurrentProcess())
            {
                var path = Path.Combine(DirectoryPath, "view-state.txt");
                var temporary = path + ".tmp";
                var values = new List<string> {
                    process.Id.ToString(), StartTicks(process).ToString(),
                    DateTime.UtcNow.Ticks.ToString(), recording ? "1" : "0", generation.ToString(), dynamicMuri.ToString() };
                if (details != null) values.AddRange(details);
                File.WriteAllLines(temporary, values);
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
        }
        public bool? ReadViewRecording()
        {
            long generation;
            return ReadViewRecording(out generation);
        }
        public bool? ReadViewRecording(out long generation)
        {
            var values = ReadViewState(out generation);
            return values == null ? (bool?)null : values[3] == "1";
        }

        private string[] ReadViewState(out long generation)
        {
            generation = -1;
            try
            {
                var values = File.ReadAllLines(Path.Combine(DirectoryPath, "view-state.txt"));
                var latest = Read(Id);
                if (values.Length < 5 || int.Parse(values[0]) != latest.ViewPid || long.Parse(values[1]) != latest.ViewStart ||
                    !IsProcess(latest.ViewPid, latest.ViewStart) || DateTime.UtcNow.Ticks - long.Parse(values[2]) > TimeSpan.FromSeconds(5).Ticks)
                    return null;
                generation = long.Parse(values[4]);
                return values;
            }
            catch { return null; }
        }
        public int ReadDynamicMuri()
        {
            ReadDynamicMuriDetails(out var count);
            return count;
        }

        public string[] ReadDynamicMuriDetails() => ReadDynamicMuriDetails(out _);

        public string[] ReadDynamicMuriDetails(out int count)
        {
            var values = ReadViewState(out _);
            count = values != null && values.Length >= 6 && int.TryParse(values[5], out var parsed) ? Math.Max(0, parsed) : 0;
            return values != null && values.Length > 6 ? values.Skip(6).ToArray() : Array.Empty<string>();
        }
        public static bool IsProcess(int pid, long start)
        {
            if (pid <= 0 || start <= 0) return false;
            if (MacSystem.IsMac) return MacSystem.StartTicks(pid) == start;
            try { using (var p = Process.GetProcessById(pid)) return !p.HasExited && p.StartTime.ToUniversalTime().Ticks == start; }
            catch { return false; }
        }
        public Process GetProcess(bool view)
        {
            var latest = Read(Id);
            int pid = view ? latest.ViewPid : latest.EditPid;
            long start = view ? latest.ViewStart : latest.EditStart;
            return IsProcess(pid, start) ? Process.GetProcessById(pid) : null;
        }
        public void Register(bool view, Process process)
        {
            WithRegistryLock(() =>
            {
                var latest = Read(Id);
                int oldPid = view ? latest.ViewPid : latest.EditPid;
                long oldStart = view ? latest.ViewStart : latest.EditStart;
                if (IsProcess(oldPid, oldStart) && oldPid != process.Id)
                    throw new InvalidOperationException("This group already has a " + (view ? "View" : "Edit") + " process.");
                if (view) { latest.ViewPid = process.Id; latest.ViewStart = StartTicks(process); }
                else { latest.EditPid = process.Id; latest.EditStart = StartTicks(process); }
                latest.Write();
                return true;
            });
        }
        // Exists while View shows its picture in Edit's window, see PreviewLink.cs.
        public const string EmbeddedMarker = "preview-embedded";
        public Process StartProcess(string executable, bool view, bool batchWorker = false, string playbackViewSession = null, string startupOrigin = null)
        {
            if (view)
                foreach (var name in new[] { "view-ready", "view-window", "startup-frame.png", "startup-capture", "startup-show", "startup-hidden", "startup-picture" })
                    File.Delete(Path.Combine(DirectoryPath, name));
            if (batchWorker && !view)
                File.WriteAllText(Path.Combine(DirectoryPath, "background-worker"), "1");
            var info = new ProcessStartInfo(executable, "--alpha-session " + Id + (batchWorker ? " --batch-worker" : "")) {
                WorkingDirectory = Path.GetDirectoryName(executable), UseShellExecute = false,
                CreateNoWindow = true, WindowStyle = batchWorker || startupOrigin != null ? ProcessWindowStyle.Hidden : ProcessWindowStyle.Normal };
            // Unity would restore the full screen of the last run, in a window that is not to be seen.
            if (view && File.Exists(Path.Combine(DirectoryPath, EmbeddedMarker))) info.Arguments += " -screen-fullscreen 0";
            if (batchWorker && !view && playbackViewSession != null)
                info.EnvironmentVariables["MAJDATA_PLAYBACK_VIEW_SESSION"] = playbackViewSession;
            info.EnvironmentVariables.Remove("MAJDATA_STARTUP_ORIGIN");
            if (!batchWorker && startupOrigin != null)
                info.EnvironmentVariables["MAJDATA_STARTUP_ORIGIN"] = startupOrigin;
            var process = Process.Start(info);
            if (process == null) throw new IOException("Unable to start " + executable);
            Register(view, process);
            return process;
        }
        public static AlphaSession Read(string id)
        {
            return WithRegistryLock(() => ReadUnlocked(id));
        }
        private static AlphaSession ReadUnlocked(string id)
        {
            Guid guid;
            if (!Guid.TryParseExact(id, "N", out guid)) throw new FormatException("Invalid group identifier.");
            var path = Path.Combine(Root, id, "session.txt");
            string[] values = null;
            for (var attempt = 0; attempt < 6; attempt++)
            {
                try
                {
                    values = File.ReadAllLines(path);
                    break;
                }
                catch (IOException) when (attempt < 5) { Thread.Sleep(20); }
                catch (UnauthorizedAccessException) when (attempt < 5) { Thread.Sleep(20); }
            }
            if (values.Length != 10) throw new FormatException("Invalid group manifest.");
            var s = new AlphaSession { Id = id, Slot = int.Parse(values[0]), ViewPort = int.Parse(values[1]),
                EditPort = int.Parse(values[2]), PetPort = int.Parse(values[3]), EditPid = int.Parse(values[4]),
                EditStart = long.Parse(values[5]), ViewPid = int.Parse(values[6]), ViewStart = long.Parse(values[7]), Created = long.Parse(values[8]) };
            if (values[9] != "1" || s.Slot < 1 || s.Slot > 1000 || s.ViewPort != 18010 + 3 * s.Slot || s.EditPort != s.ViewPort + 1 || s.PetPort != s.ViewPort + 2)
                throw new FormatException("Unsupported group manifest.");
            return s;
        }
        private void Write()
        {
            var path = Path.Combine(DirectoryPath, "session.txt");
            var temporary = path + ".tmp";
            File.WriteAllLines(temporary, new[] { Slot.ToString(CultureInfo.InvariantCulture), ViewPort.ToString(), EditPort.ToString(),
                PetPort.ToString(), EditPid.ToString(), EditStart.ToString(), ViewPid.ToString(), ViewStart.ToString(), Created.ToString(), "1" });
            if (File.Exists(path)) File.Replace(temporary, path, null); else File.Move(temporary, path);
        }
        private static T WithRegistryLock<T>(Func<T> action)
        {
            if (MacSystem.IsMac) return MacSystem.WithFileLock(Path.Combine(Root, "..", "registry.lock"), action);
            using (var mutex = new Mutex(false, "Local\\MajdataAlpha.SessionRegistry"))
            {
                bool acquired;
                try { acquired = mutex.WaitOne(TimeSpan.FromSeconds(10)); }
                catch (AbandonedMutexException) { acquired = true; }
                if (!acquired) throw new TimeoutException("The instance registry is busy.");
                try { return action(); } finally { mutex.ReleaseMutex(); }
            }
        }
    }

    // Edit runs on .NET and View on Mono. Both runtimes must agree on process identity and
    // locking, so these go straight to the kernel instead of through each runtime's own version.
    internal static class MacSystem
    {
        internal static readonly bool IsMac = RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
        internal static string DataRoot => Path.Combine(
            Environment.GetEnvironmentVariable("HOME"), "Library", "Application Support", "MajdataAlpha");

        private static readonly object gate = new object();
        private static int depth;
        private static int lockFile;

        internal static long StartTicks(int pid)
        {
            // struct proc_bsdinfo: pbi_status at 4, pbi_start_tvsec at 120, pbi_start_tvusec at 128.
            var info = new byte[136];
            if (proc_pidinfo(pid, 3, 0, info, info.Length) != info.Length) return 0;
            const uint zombie = 5;
            if (BitConverter.ToUInt32(info, 4) == zombie) return 0;
            return 621355968000000000L + BitConverter.ToInt64(info, 120) * TimeSpan.TicksPerSecond +
                BitConverter.ToInt64(info, 128) * 10;
        }

        internal static T WithFileLock<T>(string path, Func<T> action)
        {
            var deadline = DateTime.UtcNow.AddSeconds(10);
            if (!Monitor.TryEnter(gate, TimeSpan.FromSeconds(10))) throw new TimeoutException("The instance registry is busy.");
            try
            {
                if (depth == 0) lockFile = Acquire(Path.GetFullPath(path), deadline);
                depth++;
                try { return action(); }
                finally { if (--depth == 0) close(lockFile); }
            }
            finally { Monitor.Exit(gate); }
        }

        private static int Acquire(string path, DateTime deadline)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (!File.Exists(path)) new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite).Dispose();
            const int readWriteCloseOnExec = 0x1000002, exclusiveNonBlocking = 6;
            var file = open(path, readWriteCloseOnExec);
            if (file < 0) throw new IOException("Unable to open " + path);
            while (flock(file, exclusiveNonBlocking) != 0)
            {
                if (DateTime.UtcNow > deadline) { close(file); throw new TimeoutException("The instance registry is busy."); }
                Thread.Sleep(5);
            }
            return file;
        }

        [DllImport("/usr/lib/libSystem.dylib")] private static extern int proc_pidinfo(int pid, int flavor, ulong arg, byte[] buffer, int size);
        [DllImport("/usr/lib/libSystem.dylib")] private static extern int open([MarshalAs(UnmanagedType.LPStr)] string path, int flags);
        [DllImport("/usr/lib/libSystem.dylib")] private static extern int flock(int file, int operation);
        [DllImport("/usr/lib/libSystem.dylib")] private static extern int close(int file);
    }
}
