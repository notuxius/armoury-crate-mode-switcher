using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using Microsoft.Win32.SafeHandles;

internal static class Program {
    internal const string StateKey = @"Software\ASUSModeShortcuts";
    internal static string[] Modes = { "Silent", "Performance", "Turbo" };

    [STAThread]
    static int Main(string[] args) {
        long received = Stopwatch.GetTimestamp();
        bool start = args.Length == 0 || (args.Length == 1 && args[0] == "--start");
        try {
            // The normal menu path only signals an already-running helper.
            if (args.Length == 2 && args[0] == "--request" && Array.IndexOf(Modes, args[1]) >= 0) {
                if (ModeRequests.TrySend(Array.IndexOf(Modes, args[1]), received)) return 0;
                // Recovery only: preserve prompt-free operation if the resident helper is absent.
                dynamic scheduler = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
                scheduler.Connect();
                scheduler.GetFolder(@"\").GetTask("ASUS " + args[1] + " Mode").Run(null);
                return 0;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (start) { WatcherTask.Start(); return 0; }
            if (args.Length == 1 && args[0] == "--check") { ArmouryService.Check(); return 0; }
            if (args.Length == 1 && args[0] == "--refresh-menu") { ModeMenu.Refresh(); return 0; }
            if (args.Length == 1 && args[0] == "--clear-checkmark") { ModeMenu.Invalidate("Manual diagnostic"); return 0; }
            if (args.Length == 1 && args[0] == "--stop-watch") { ModeWatcher.Stop(); return 0; }
            if (args.Length == 1 && args[0] == "--watch") {
                bool first;
                using (var single = new System.Threading.Mutex(true, @"Local\ASUSModeCheckmarkWatcher", out first)) {
                    if (!first) return 0;
                    using (var watcher = new ModeWatcher()) Application.Run(watcher);
                }
                return 0;
            }
            if (args.Length < 2 || Array.IndexOf(Modes, args[1]) < 0) return 2;
            string mode = args[1];
            if (args[0] == "--osd-test") return NativeAsusOsd.Show(mode) ? 0 : 3;
            if (args[0] != "--apply") return 2;
            ApplyMode(mode, received);
            RefreshMenuSafely(true, true);
            return 0;
        } catch (Exception error) {
            Log(error.ToString(), args.Length == 1 && args[0] == "--watch" ? "watcher-error.txt" : "last-result.txt");
            if (start)
                MessageBox.Show("Could not start Armoury Crate Mode Switcher.", "Armoury Crate Mode Switcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
            else if (args.Length > 0 && (args[0] == "--apply" || args[0] == "--request"))
                Application.Run(new ModeToast(ErrorMessage(error)));
            return 1;
        }
    }

    internal static void ApplyMode(string mode, long received) {
        long started = Stopwatch.GetTimestamp();
        if (mode == "Turbo" && SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline)
            throw new InvalidOperationException("Connect AC power for Turbo mode");
        bool servicePopup = ArmouryService.Select(mode);
        long confirmed = Stopwatch.GetTimestamp();
        bool nativeShown = servicePopup || NativeAsusOsd.Show(mode);
        long feedback = Stopwatch.GetTimestamp();
        string popupStatus = nativeShown ? "observed" : "unavailable";
        Log("Armoury Crate service confirmed " + mode + "; ASUS native OSD " + popupStatus
            + "; DispatchMs=" + Milliseconds(received, started) + "; ConfirmMs=" + Milliseconds(started, confirmed)
            + "; OsdMs=" + Milliseconds(confirmed, feedback));
        try {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(StateKey)) {
                key.SetValue("LastAppliedMode", mode);
                key.SetValue("LastAppliedUtc", DateTime.UtcNow.ToString("o"));
            }
        } catch (Exception error) { Log(error.ToString(), "watcher-error.txt"); }
    }

    static long Milliseconds(long start, long end) {
        return (long)((end - start) * 1000.0 / Stopwatch.Frequency);
    }

    internal static void RefreshMenuSafely(bool serviceAvailable, bool repair = false) {
        try { ModeMenu.Sync(serviceAvailable, repair); }
        catch (Exception error) { Log(error.ToString(), "watcher-error.txt"); }
    }

    internal static string ErrorMessage(Exception error) {
        return error is InvalidOperationException ? error.Message : "Could not change mode";
    }

    internal static bool Log(string message, string file = "last-result.txt") {
        try {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ASUS Mode Shortcuts");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, file), DateTime.Now.ToString("s") + " " + message);
            return true;
        } catch { return false; }
    }
}

internal static class WatcherTask {
    const string Name = "ASUS Mode Checkmark Watcher";
    const int InteractiveToken = 3;
    const int UpdateDefinition = 4;
    const int KeepPrincipalPermissions = 16;
    const int IgnoreRegistrationTriggers = 32;
    const int DaclSecurityInformation = 4;
    const int LogonTrigger = 9;

    static dynamic Root() {
        dynamic scheduler = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
        scheduler.Connect();
        return scheduler.GetFolder(@"\");
    }

    static dynamic GetOwnedTask(dynamic folder) {
        dynamic task = folder.GetTask(Name);
        dynamic definition = task.Definition;
        string helper = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            @"ASUS Mode Shortcuts\AsusMode.exe");
        if (definition.Actions.Count != 1 || definition.Actions[1].Type != 0 ||
            !String.Equals((string)definition.Actions[1].Path, helper, StringComparison.OrdinalIgnoreCase) ||
            (string)definition.Actions[1].Arguments != "--watch" || definition.Principal.LogonType != InteractiveToken)
            throw new InvalidOperationException("The background task does not belong to Armoury Crate Mode Switcher.");

        string account = definition.Principal.UserId;
        SecurityIdentifier owner = account.StartsWith("S-1-", StringComparison.OrdinalIgnoreCase)
            ? new SecurityIdentifier(account) : (SecurityIdentifier)new NTAccount(account).Translate(typeof(SecurityIdentifier));
        using (WindowsIdentity current = WindowsIdentity.GetCurrent())
            if (!owner.Equals(current.User)) throw new InvalidOperationException("The background task belongs to another Windows account.");
        return task;
    }

    static dynamic GetLogonTrigger(dynamic definition) {
        if (definition.Triggers.Count != 1 || definition.Triggers[1].Type != LogonTrigger)
            throw new InvalidOperationException("The background task does not have the expected sign-in trigger.");
        return definition.Triggers[1];
    }

    internal static bool StartsWithWindows {
        get {
            dynamic task = GetOwnedTask(Root());
            return GetLogonTrigger(task.Definition).Enabled;
        }
        set {
            dynamic folder = Root();
            dynamic task = GetOwnedTask(folder);
            dynamic definition = task.Definition;
            dynamic trigger = GetLogonTrigger(definition);
            if ((bool)trigger.Enabled == value) return;
            trigger.Enabled = value;
            // The task itself stays enabled so it can still run from Start.
            folder.RegisterTaskDefinition(Name, definition, UpdateDefinition | KeepPrincipalPermissions | IgnoreRegistrationTriggers,
                definition.Principal.UserId, null, InteractiveToken, task.GetSecurityDescriptor(DaclSecurityInformation));
        }
    }

    internal static void Start() {
        dynamic task = GetOwnedTask(Root());
        task.Run(null);
    }
}

internal static class ModeMenu {
    internal const string SelectionMark = "  \u2713";
    const string DesktopMenuKey = @"Software\Classes\Directory\Background\shell\ArmouryCrateModes";
    const string DisabledValue = "LegacyDisable";
    const string SavedPositionValue = "ASUSModeShortcutsPosition";
    const string NativePositionValue = "Position";
    [DllImport("shell32.dll")]
    static extern void SHChangeNotify(uint eventId, uint flags, IntPtr item1, IntPtr item2);

    static RegistryKey OpenDesktopMenu(bool writable) {
        RegistryKey key = Registry.LocalMachine.OpenSubKey(DesktopMenuKey, writable);
        if (key != null && Equals(key.GetValue("ASUSModeShortcuts"), "1")) return key;
        if (key != null) key.Dispose();
        throw new InvalidOperationException("The Armoury Crate Modes desktop menu is not installed.");
    }

    internal static bool DesktopMenuEnabled {
        get {
            using (RegistryKey key = OpenDesktopMenu(false))
                return key.GetValue(DisabledValue) == null;
        }
        set {
            using (RegistryKey key = OpenDesktopMenu(true)) {
                if (value) key.DeleteValue(DisabledValue, false);
                else key.SetValue(DisabledValue, "1", RegistryValueKind.String);
            }
            NotifyDesktopMenuChanged();
        }
    }

    internal static string DesktopMenuPosition {
        get {
            using (RegistryKey key = OpenDesktopMenu(false)) {
                string position = key.GetValue(SavedPositionValue) as string;
                return position == "Top" || position == "Bottom" ? position : "Auto";
            }
        }
        set {
            if (value != "Auto" && value != "Top" && value != "Bottom")
                throw new ArgumentOutOfRangeException("value");
            using (RegistryKey key = OpenDesktopMenu(true)) {
                string previous = key.GetValue(NativePositionValue) as string;
                SetNativeMenuPosition(key, value == "Auto" ? null : value);
                try { key.SetValue(SavedPositionValue, value, RegistryValueKind.String); }
                catch { SetNativeMenuPosition(key, previous); throw; }
            }
            NotifyDesktopMenuChanged();
        }
    }

    static void SetNativeMenuPosition(RegistryKey key, string position) {
        if (position == null) key.DeleteValue(NativePositionValue, false);
        else key.SetValue(NativePositionValue, position, RegistryValueKind.String);
    }

    static void NotifyDesktopMenuChanged() {
        SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
    }

    static void Locked(Action action) {
        using (var gate = new System.Threading.Mutex(false, @"Local\ASUSModeMenuState")) {
            bool owned = false;
            try {
                try { owned = gate.WaitOne(3000); } catch (System.Threading.AbandonedMutexException) { owned = true; }
                if (!owned) throw new TimeoutException("Mode menu state is busy");
                action();
            } finally { if (owned) gate.ReleaseMutex(); }
        }
    }
    internal static void Sync(bool serviceAvailable, bool repair) {
        Locked(delegate {
            string mode = serviceAvailable ? ArmouryService.CurrentMode() : "";
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(Program.StateKey)) {
                if (!String.Equals(key.GetValue("CheckedMode") as string, mode)) {
                    RefreshCore(mode);
                    key.SetValue("CheckedMode", mode);
                } else if (repair) RefreshCore(mode);
            }
        });
    }
    internal static void Invalidate(string reason) {
        Locked(delegate {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(Program.StateKey)) {
                key.SetValue("CheckedMode", "");
                key.SetValue("LastInvalidatedReason", reason);
                key.SetValue("LastInvalidatedUtc", DateTime.UtcNow.ToString("o"));
            }
            RefreshCore("");
        });
    }
    internal static void Refresh() {
        Locked(delegate {
            using (RegistryKey state = Registry.CurrentUser.OpenSubKey(Program.StateKey))
                RefreshCore(state == null ? null : state.GetValue("CheckedMode") as string);
        });
    }
    static void RefreshCore(string selected) {
        using (RegistryKey commands = Registry.LocalMachine.OpenSubKey(
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\CommandStore\shell")) {
            if (commands != null && RefreshCommands(commands, selected)) NotifyDesktopMenuChanged();
        }
    }

    static bool RefreshCommands(RegistryKey commands, string selected) {
        string iconValue = TrayColors.UsesDarkTheme("AppsUseLightTheme") ? "IconDark" : "IconLight";
        bool iconChanged = false;
        foreach (string mode in Program.Modes) {
            using (RegistryKey entry = commands.OpenSubKey("ASUSModeShortcuts." + mode, true)) {
                if (entry == null || (string)entry.GetValue("ASUSModeShortcuts", "") != "1") continue;
                // This reflects Armoury Crate service state, not raw firmware telemetry.
                string label = mode == selected ? mode + SelectionMark : mode;
                if (!String.Equals(entry.GetValue("MUIVerb") as string, label)) entry.SetValue("MUIVerb", label);
                if (!String.Equals(entry.GetValue("") as string, label)) entry.SetValue("", label);
                string path = entry.GetValue(iconValue) as string;
                if (!String.IsNullOrEmpty(path) && !String.Equals(entry.GetValue("Icon") as string, path + ",0")) {
                    entry.SetValue("Icon", path + ",0");
                    iconChanged = true;
                }
            }
        }
        return iconChanged;
    }
}

// The current user and SYSTEM can submit one of three fixed actions. The newest
// pending request replaces older requests without interrupting an active switch.
internal sealed class ModeRequests : IDisposable {
    const int SlotSize = 16;
    const int ModeOffset = 8;
    readonly MemoryMappedFile map;
    readonly MemoryMappedViewAccessor slot;
    readonly Mutex gate;
    internal readonly EventWaitHandle Signal;

    static string Prefix(SecurityIdentifier user) { return @"Local\ASUSArmouryFastMode.v2." + user.Value; }

    internal ModeRequests() {
        SecurityIdentifier user;
        using (var identity = WindowsIdentity.GetCurrent()) user = identity.User;
        var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        var memorySecurity = new MemoryMappedFileSecurity();
        var mutexSecurity = new MutexSecurity();
        var eventSecurity = new EventWaitHandleSecurity();
        foreach (SecurityIdentifier sid in new[] { user, system }) {
            memorySecurity.AddAccessRule(new AccessRule<MemoryMappedFileRights>(sid, MemoryMappedFileRights.FullControl, AccessControlType.Allow));
            mutexSecurity.AddAccessRule(new MutexAccessRule(sid, MutexRights.FullControl, AccessControlType.Allow));
            eventSecurity.AddAccessRule(new EventWaitHandleAccessRule(sid, EventWaitHandleRights.FullControl, AccessControlType.Allow));
        }
        string name = Prefix(user);
        bool created;
        try {
            map = MemoryMappedFile.CreateNew(name + ".Slot", SlotSize, MemoryMappedFileAccess.ReadWrite,
                MemoryMappedFileOptions.None, memorySecurity, HandleInheritability.None);
            slot = map.CreateViewAccessor(0, SlotSize);
            gate = new Mutex(false, name + ".Gate", out created, mutexSecurity);
            Signal = new EventWaitHandle(false, EventResetMode.AutoReset, name + ".Ready", out created, eventSecurity);
        } catch { Dispose(); throw; }
    }

    internal static bool TrySend(int mode, long received) {
        string name;
        using (var identity = WindowsIdentity.GetCurrent()) name = Prefix(identity.User);
        try {
            using (var signal = EventWaitHandle.OpenExisting(name + ".Ready", EventWaitHandleRights.Modify))
            using (var sharedGate = Mutex.OpenExisting(name + ".Gate", MutexRights.Synchronize | MutexRights.Modify))
            using (var sharedMap = MemoryMappedFile.OpenExisting(name + ".Slot", MemoryMappedFileRights.ReadWrite))
            using (var sharedSlot = sharedMap.CreateViewAccessor(0, SlotSize))
                return Publish(sharedSlot, sharedGate, signal, mode, received);
        } catch (WaitHandleCannotBeOpenedException) { return false; }
          catch (FileNotFoundException) { return false; }
          catch (UnauthorizedAccessException) { return false; }
    }

    static bool Enter(Mutex mutex) {
        try { return mutex.WaitOne(250); }
        catch (AbandonedMutexException) { return true; }
    }

    static bool Publish(MemoryMappedViewAccessor queue, Mutex mutex, EventWaitHandle signal, int mode, long received) {
        if (!Enter(mutex)) return false;
        try {
            if (received >= queue.ReadInt64(0)) {
                // Wake the worker while we still hold the gate. If the sender is
                // terminated mid-write, an empty slot is safer than a mixed request.
                signal.Set();
                queue.Write(ModeOffset, 0);
                queue.Write(0, received);
                queue.Write(ModeOffset, mode + 1);
            }
            return true;
        } finally { mutex.ReleaseMutex(); }
    }

    internal void Request(int mode) {
        if (!Publish(slot, gate, Signal, mode, Stopwatch.GetTimestamp()))
            Program.Log("The mode request slot was busy.", "watcher-error.txt");
    }

    internal int Take(out long received) {
        received = 0;
        if (!Enter(gate)) {
            Signal.Set();
            return -1;
        }
        try {
            int mode = slot.ReadInt32(ModeOffset) - 1;
            received = slot.ReadInt64(0);
            slot.Write(ModeOffset, 0);
            return mode;
        } finally { gate.ReleaseMutex(); }
    }

    public void Dispose() {
        if (Signal != null) Signal.Dispose();
        if (gate != null) gate.Dispose();
        if (slot != null) slot.Dispose();
        if (map != null) map.Dispose();
    }
}

// A message-only window registers the three hotkeys; it never takes focus.
internal sealed class ModeHotkeys : NativeWindow, IDisposable {
    const string EnabledValue = "HotkeysEnabled";
    static readonly uint[] Keys = { 0x53, 0x50, 0x54 };
    readonly ModeRequests requests;
    readonly bool[] registered = new bool[Keys.Length];
    internal event Action EnabledChanged;
    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window, int id);
    internal ModeHotkeys(ModeRequests requests) {
        this.requests = requests;
        using (RegistryKey key = Registry.CurrentUser.OpenSubKey(Program.StateKey))
            Enabled = key == null || !Equals(key.GetValue(EnabledValue), 0);
        CreateHandle(new CreateParams { Caption = "ASUS Mode Hotkeys", Parent = new IntPtr(-3) });
        RegisterMissing();
    }
    internal bool Enabled { get; private set; }
    internal void SetEnabled(bool enabled) {
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(Program.StateKey))
            key.SetValue(EnabledValue, enabled ? 1 : 0, RegistryValueKind.DWord);
        Enabled = enabled;
        if (enabled) RegisterMissing();
        else UnregisterAll();
        if (EnabledChanged != null) EnabledChanged();
    }
    internal void RegisterMissing() {
        if (!Enabled) return;
        for (int i = 0; i < Keys.Length; i++)
            if (!registered[i]) registered[i] = RegisterHotKey(Handle, i + 1, 0x4003, Keys[i]);
    }
    internal bool NeedsRetry { get { return Enabled && !(registered[0] && registered[1] && registered[2]); } }
    internal string Status {
        get { return Enabled ? "S=" + registered[0] + ", P=" + registered[1] + ", T=" + registered[2] : "disabled"; }
    }
    protected override void WndProc(ref Message message) {
        if (Enabled && message.Msg == 0x0312) {
            int index = message.WParam.ToInt32() - 1;
            if (index >= 0 && index < Keys.Length && registered[index]) requests.Request(index);
        }
        base.WndProc(ref message);
    }
    void UnregisterAll() {
        for (int i = 0; i < Keys.Length; i++) {
            if (registered[i]) UnregisterHotKey(Handle, i + 1);
            registered[i] = false;
        }
    }
    public void Dispose() {
        UnregisterAll();
        DestroyHandle();
    }
}

// The existing resident watcher also handles requests immediately on a worker.
internal sealed class ModeWatcher : ApplicationContext {
    readonly System.Windows.Forms.Timer healthTimer = new System.Windows.Forms.Timer { Interval = 15000 };
    readonly System.Windows.Forms.Timer retryTimer = new System.Windows.Forms.Timer { Interval = 1000 };
    readonly EventWaitHandle stop = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\ASUSModeCheckmarkStop");
    readonly WindowsFormsSynchronizationContext ui = new WindowsFormsSynchronizationContext();
    readonly ModeRequests requests;
    readonly RegistryModeWatch registryWatch;
    readonly RegistryModeWatch themeWatch;
    readonly RegisteredWaitHandle stopWait;
    readonly Thread worker;
    readonly ModeHotkeys hotkeys;
    readonly int pid;
    ModeTray tray;
    string lastHotkeyStatus;
    ModeToast errorToast;
    bool serviceAvailable;
    volatile bool disposed;

    internal ModeWatcher() {
        try {
            stop.Reset();
            using (Process self = Process.GetCurrentProcess()) pid = self.Id;
            requests = new ModeRequests();
            hotkeys = new ModeHotkeys(requests);
            hotkeys.EnabledChanged += UpdateStatus;
            registryWatch = new RegistryModeWatch(ArmouryService.OpenModeKey, delegate { Post(OnRegistryChange); });
            themeWatch = new RegistryModeWatch(TrayColors.OpenThemeKey, delegate { Post(OnThemeChange); });
            stopWait = ThreadPool.RegisterWaitForSingleObject(stop, delegate { Post(ExitThread); }, null, Timeout.Infinite, true);
            worker = new Thread(RunRequests) { IsBackground = true, Name = "ASUS mode requests" };
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
            CheckHealth();
            healthTimer.Tick += delegate { CheckHealth(); };
            healthTimer.Start();
            retryTimer.Tick += delegate { hotkeys.RegisterMissing(); UpdateStatus(); };
            UpdateStatus();
        } catch { Dispose(); throw; }
    }

    void Post(Action action) {
        if (disposed) return;
        try { ui.Post(delegate { if (!disposed) action(); }, null); }
        catch (InvalidOperationException error) {
            if (!disposed) Program.Log(error.ToString(), "watcher-error.txt");
        }
    }

    void RunRequests() {
        WaitHandle[] handles = { stop, requests.Signal };
        while (WaitHandle.WaitAny(handles) == 1) {
            try {
                long received;
                int mode = requests.Take(out received);
                if (!disposed && mode >= 0 && mode < Program.Modes.Length)
                    Program.ApplyMode(Program.Modes[mode], received);
            } catch (Exception error) {
                Program.Log(error.ToString());
                Post(delegate {
                    if (errorToast != null) errorToast.Dispose();
                    errorToast = new ModeToast(Program.ErrorMessage(error));
                    errorToast.Show();
                });
            }
        }
    }

    void UpdateStatus() {
        string status = hotkeys.Status;
        if (status != lastHotkeyStatus && Program.Log("Fast request listener active; hotkeys " + status
                + "; PID=" + pid + "; tracking Armoury Crate service state", "watcher-status.txt"))
            lastHotkeyStatus = status;
        retryTimer.Enabled = hotkeys.NeedsRetry || status != lastHotkeyStatus;
    }

    void CheckHealth() {
        serviceAvailable = ArmouryService.IsAvailable();
        registryWatch.EnsureRegistered();
        themeWatch.EnsureRegistered();
        RefreshTray();
        Program.RefreshMenuSafely(serviceAvailable, true);
    }

    void OnRegistryChange() {
        registryWatch.Rearm();
        RefreshTray();
        Program.RefreshMenuSafely(serviceAvailable);
    }

    void OnThemeChange() {
        themeWatch.Rearm();
        RefreshTray();
        Program.RefreshMenuSafely(serviceAvailable, true);
    }

    void RefreshTray() {
        try {
            if (tray == null) tray = new ModeTray(requests.Request, delegate { Post(ExitThread); }, hotkeys);
            tray.Update(serviceAvailable ? ArmouryService.CurrentMode() : "", serviceAvailable);
        } catch (Exception error) { Program.Log(error.ToString(), "watcher-error.txt"); }
    }

    internal static void Stop() {
        try { using (var signal = EventWaitHandle.OpenExisting(@"Local\ASUSModeCheckmarkStop")) signal.Set(); }
        catch (WaitHandleCannotBeOpenedException) { }
    }
    protected override void Dispose(bool disposing) {
        if (disposing && !disposed) {
            disposed = true;
            if (stopWait != null) stopWait.Unregister(null);
            healthTimer.Dispose();
            retryTimer.Dispose();
            if (registryWatch != null) registryWatch.Dispose();
            if (themeWatch != null) themeWatch.Dispose();
            if (tray != null) tray.Dispose();
            if (errorToast != null) errorToast.Dispose();
            if (hotkeys != null) hotkeys.Dispose();
            ui.Dispose();
            stop.Set();
            if (worker == null || !worker.IsAlive || worker.Join(1000)) {
                if (requests != null) requests.Dispose();
                stop.Dispose();
            }
        }
        base.Dispose(disposing);
    }
}

internal sealed class ModeTray : IDisposable {
    const float TrayArtworkScale = 9f / 8f;
    const uint ImageIcon = 1;
    const uint LoadFromFile = 0x0010;
    const int LowLevelMouseHook = 14;
    const int LeftButtonDown = 0x0201, LeftButtonUp = 0x0202;
    const int RightButtonDown = 0x0204, RightButtonUp = 0x0205;
    readonly NotifyIcon notification = new NotifyIcon();
    readonly ContextMenuStrip modeMenu = CreateMenu();
    readonly ContextMenuStrip actionMenu = CreateMenu(tintImages: true);
    readonly NativeWindow menuOwner = new NativeWindow();
    readonly Icon[,] modeIcons = new Icon[Program.Modes.Length, 2];
    readonly Image[,] menuImages = new Image[Program.Modes.Length, 2];
    readonly Bitmap settingsImage, exitImage;
    readonly Icon appIcon;
    readonly Font menuFont;
    readonly ModeHotkeys hotkeys;
    readonly MouseHook observeMouse;
    SettingsWindow settings;
    Rectangle trayIconBounds;
    MouseButtons openMenuButton, dismissPress;
    IntPtr taskbar, mouseHook;
    int selected = -1;

    [StructLayout(LayoutKind.Sequential)]
    struct NotificationIconId {
        public uint Size;
        public IntPtr Window;
        public uint Id;
        public Guid Guid;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect { public int Left, Top, Right, Bottom; }

    delegate IntPtr MouseHook(int code, IntPtr message, IntPtr data);

    [DllImport("shell32.dll")]
    static extern int Shell_NotifyIconGetRect(ref NotificationIconId id, out NativeRect bounds);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr GetModuleHandle(string name);
    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SetWindowsHookEx(int kind, MouseHook callback, IntPtr module, uint thread);
    [DllImport("user32.dll")]
    static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")]
    static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr LoadImage(IntPtr module, string path, uint type, int width, int height, uint flags);
    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr icon);

    internal ModeTray(Action<int> requestMode, Action exit, ModeHotkeys hotkeys) {
        this.hotkeys = hotkeys;
        observeMouse = ObserveMouse;
        try {
            menuFont = SystemFonts.MenuFont;
            modeMenu.Font = actionMenu.Font = menuFont;
            string executable = typeof(ModeTray).Assembly.Location;
            string iconFolder = Path.Combine(Path.GetDirectoryName(executable), "icons");
            appIcon = Icon.ExtractAssociatedIcon(executable) ?? (Icon)SystemIcons.Application.Clone();
            Size iconSize = SystemInformation.SmallIconSize;
            for (int i = 0; i < Program.Modes.Length; i++) {
                int index = i;
                string mode = Program.Modes[i];
                for (int theme = 0; theme < 2; theme++) {
                    string path = Path.Combine(iconFolder, mode + (theme == 0 ? "-light-asus6.ico" : "-dark-asus6.ico"));
                    Icon themedIcon = LoadModeIcon(path, iconSize);
                    using (Icon icon = themedIcon ?? LoadModeIcon(Path.Combine(iconFolder, mode + "-menu-asus6.ico"), iconSize)) {
                        if (icon == null) continue;
                        menuImages[i, theme] = icon.ToBitmap();
                        modeIcons[i, theme] = (themedIcon == null ? CreateOriginalTrayIcon(icon) : CreateTrayIcon(path, iconSize))
                            ?? (Icon)icon.Clone();
                    }
                }
                modeMenu.Items.Add(mode, null, delegate { requestMode(index); });
            }
            modeMenu.Opening += delegate {
                modeMenu.ShowCheckMargin = HasNilesoftShell();
                UpdateModeSelection(TrayColors.UsesDarkTheme("SystemUsesLightTheme") ? 1 : 0);
            };
            settingsImage = new Bitmap(iconSize.Width, iconSize.Height);
            exitImage = new Bitmap(iconSize.Width, iconSize.Height);
            DrawActionImage(settingsImage, settings: true);
            DrawActionImage(exitImage, settings: false);
            // Show Settings once the tray popup has released its menu focus.
            actionMenu.Items.Add("Settings", settingsImage, delegate { actionMenu.BeginInvoke((Action)OpenSettings); });
            actionMenu.Items.Add(new ToolStripSeparator());
            actionMenu.Items.Add("Exit", exitImage, delegate { exit(); });
            modeMenu.Closed += OnMenuClosed;
            actionMenu.Closed += OnMenuClosed;
            notification.MouseUp += ToggleMenu;
        } catch { Dispose(); throw; }
    }

    static Icon LoadModeIcon(string path, Size size) {
        // The installed ICOs contain small PNG frames. Let Windows decode them.
        return CopyAndDestroyIcon(LoadImage(IntPtr.Zero, path, ImageIcon, size.Width, size.Height, LoadFromFile));
    }

    static Icon CreateOriginalTrayIcon(Icon icon) {
        using (Bitmap source = icon.ToBitmap())
        using (var frame = new Bitmap(source.Width, source.Height)) {
            using (Graphics graphics = Graphics.FromImage(frame))
            using (var attributes = new ImageAttributes()) {
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                attributes.SetWrapMode(WrapMode.TileFlipXY);
                graphics.TranslateTransform(frame.Width * (1 - TrayArtworkScale) / 2, frame.Height * (1 - TrayArtworkScale) / 2);
                graphics.ScaleTransform(TrayArtworkScale, TrayArtworkScale);
                graphics.DrawImage(source, new Rectangle(Point.Empty, frame.Size), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
            }
            return CopyAndDestroyIcon(frame.GetHicon());
        }
    }

    static Icon CreateTrayIcon(string path, Size size) {
        const int artworkSize = 256;
        const int strokeRadius = 4;
        const int referenceExtent = 214;
        using (Icon artwork = LoadModeIcon(path, new Size(artworkSize, artworkSize))) {
            if (artwork == null) return null;
            using (Bitmap source = artwork.ToBitmap())
            using (var frame = new Bitmap(size.Width, size.Height)) {
                Rectangle bounds;
                Color ink;
                byte[,] mask = ThickenTrayArtwork(source, strokeRadius, out bounds, out ink);
                if (ink.A == 0) return null;

                // Keep a common scale for the ASUS symbols and fit the enlarged artwork inside the tray frame.
                int paddedExtent = Math.Max(referenceExtent, Math.Max(bounds.Width, bounds.Height)) + 2 * strokeRadius;
                double pixelsPerSample = paddedExtent / (Math.Min(size.Width, size.Height) * 0.875 * TrayArtworkScale);
                double left = bounds.Left + (bounds.Width - size.Width * pixelsPerSample) / 2;
                double top = bounds.Top + (bounds.Height - size.Height * pixelsPerSample) / 2;
                for (int y = 0; y < size.Height; y++) {
                    double y1 = top + y * pixelsPerSample, y2 = y1 + pixelsPerSample;
                    for (int x = 0; x < size.Width; x++) {
                        double x1 = left + x * pixelsPerSample, x2 = x1 + pixelsPerSample;
                        double coverage = 0;
                        for (int sy = Math.Max(0, (int)Math.Floor(y1)); sy < Math.Min(mask.GetLength(0), Math.Ceiling(y2)); sy++) {
                            double row = Math.Min(sy + 1, y2) - Math.Max(sy, y1);
                            for (int sx = Math.Max(0, (int)Math.Floor(x1)); sx < Math.Min(mask.GetLength(1), Math.Ceiling(x2)); sx++) {
                                double column = Math.Min(sx + 1, x2) - Math.Max(sx, x1);
                                coverage += mask[sy, sx] * row * column;
                            }
                        }
                        int alpha = (int)Math.Round(coverage / (pixelsPerSample * pixelsPerSample));
                        frame.SetPixel(x, y, Color.FromArgb(alpha, ink));
                    }
                }
                return CopyAndDestroyIcon(frame.GetHicon());
            }
        }
    }

    static byte[,] ThickenTrayArtwork(Bitmap source, int radius, out Rectangle bounds, out Color ink) {
        var mask = new byte[source.Height + 2 * radius, source.Width + 2 * radius];
        var stroke = new int[2 * radius + 1];
        for (int row = 0; row < stroke.Length; row++) {
            int offset = row - radius;
            stroke[row] = (int)Math.Sqrt(radius * radius - offset * offset);
        }

        bounds = Rectangle.Empty;
        ink = Color.Empty;
        for (int y = 0; y < source.Height; y++) {
            for (int x = 0; x < source.Width; x++) {
                Color pixel = source.GetPixel(x, y);
                if (pixel.A == 0) continue;
                if (pixel.A > ink.A) ink = pixel;
                int centerX = x + radius;
                var pixelBounds = new Rectangle(centerX, y + radius, 1, 1);
                bounds = bounds.IsEmpty ? pixelBounds : Rectangle.Union(bounds, pixelBounds);
                for (int row = 0; row < stroke.Length; row++) {
                    for (int sx = centerX - stroke[row]; sx <= centerX + stroke[row]; sx++) {
                        mask[y + row, sx] = Math.Max(mask[y + row, sx], pixel.A);
                    }
                }
            }
        }
        return mask;
    }

    static Icon CopyAndDestroyIcon(IntPtr handle) {
        if (handle == IntPtr.Zero) return null;
        try { using (Icon borrowed = Icon.FromHandle(handle)) return (Icon)borrowed.Clone(); }
        finally { DestroyIcon(handle); }
    }

    static void DrawActionImage(Bitmap image, bool settings) {
        using (Graphics graphics = Graphics.FromImage(image)) {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.ScaleTransform(image.Width / 16f, image.Height / 16f);
            using (var pen = new Pen(Color.Black, 1.5f) { LineJoin = LineJoin.Round }) {
                if (settings) {
                    graphics.DrawPolygon(pen, new[] {
                        new PointF(8f, 1.7f), new PointF(13.5f, 4.8f), new PointF(13.5f, 11.2f),
                        new PointF(8f, 14.3f), new PointF(2.5f, 11.2f), new PointF(2.5f, 4.8f)
                    });
                    graphics.DrawEllipse(pen, 5.7f, 5.7f, 4.6f, 4.6f);
                } else {
                    graphics.DrawLines(pen, new[] {
                        new PointF(8.5f, 4.5f), new PointF(8.5f, 2.5f), new PointF(2.5f, 2.5f),
                        new PointF(2.5f, 13.5f), new PointF(8.5f, 13.5f), new PointF(8.5f, 11.5f)
                    });
                    graphics.DrawLine(pen, 5.5f, 8f, 14f, 8f);
                    graphics.DrawLines(pen, new[] { new PointF(11f, 5f), new PointF(14f, 8f), new PointF(11f, 11f) });
                }
            }
        }
    }

    static ContextMenuStrip CreateMenu(bool tintImages = false) {
        var menu = new ContextMenuStrip {
            ShowImageMargin = true,
            ImageScalingSize = SystemInformation.SmallIconSize
        };
        menu.HandleCreated += delegate {
            const int windowCornerPreference = 33; // DWMWA_WINDOW_CORNER_PREFERENCE
            int roundSmall = 3; // DWMWCP_ROUNDSMALL
            DesktopWindowManager.DwmSetWindowAttribute(menu.Handle, windowCornerPreference, ref roundSmall, sizeof(int));
        };
        int itemInset = (int)Math.Round(2 * menu.DeviceDpi / 96.0);
        menu.ItemAdded += delegate(object sender, ToolStripItemEventArgs e) {
            e.Item.Margin = new Padding(0, itemInset, 0, itemInset);
        };
        menu.Opening += delegate {
            var colors = new TrayColors();
            menu.Renderer = new TrayMenuRenderer(colors, tintImages);
            menu.ForeColor = colors.HighContrast ? Color.Empty : colors.Text;
        };
        return menu;
    }

    static bool HasNilesoftShell() {
        try {
            string dll = Registry.GetValue(@"HKEY_CLASSES_ROOT\CLSID\{BAE3934B-8A6A-4BFB-81BD-3FC599A1BAF1}\InprocServer32",
                "", null) as string;
            if (String.IsNullOrWhiteSpace(dll)) return false;
            dll = Environment.ExpandEnvironmentVariables(dll).Trim().Trim('"');
            if (!File.Exists(dll) || !File.Exists(Path.Combine(Path.GetDirectoryName(dll), "shell.nss"))) return false;

            var version = FileVersionInfo.GetVersionInfo(dll);
            return version.FileMajorPart > 1 || (version.FileMajorPart == 1 && version.FileMinorPart >= 9);
        } catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        catch (System.Security.SecurityException) { return false; }
    }

    void OpenSettings() {
        if (settings != null && !settings.IsDisposed) {
            settings.Activate();
            return;
        }
        settings = new SettingsWindow(appIcon, hotkeys);
        settings.ShowPrepared();
        settings.Activate();
    }

    Rectangle GetTrayIconBounds() {
        // .NET Framework's NotifyIcon keeps the shell registration's HWND and ID private.
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        var window = typeof(NotifyIcon).GetField("window", fields).GetValue(notification) as NativeWindow;
        if (window == null || window.Handle == IntPtr.Zero) return Rectangle.Empty;
        var id = new NotificationIconId {
            Size = (uint)Marshal.SizeOf(typeof(NotificationIconId)),
            Window = window.Handle,
            Id = unchecked((uint)(int)typeof(NotifyIcon).GetField("id", fields).GetValue(notification))
        };
        NativeRect bounds;
        return Shell_NotifyIconGetRect(ref id, out bounds) == 0
            ? Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom) : Rectangle.Empty;
    }

    IntPtr ObserveMouse(int code, IntPtr message, IntPtr data) {
        if (code == 0) {
            int kind = message.ToInt32();
            if (kind == LeftButtonDown || kind == RightButtonDown) {
                MouseButtons button = kind == LeftButtonDown ? MouseButtons.Left : MouseButtons.Right;
                // Capture the press before Explorer can dismiss the popup and forward its click.
                dismissPress = button == openMenuButton && trayIconBounds.Contains(Marshal.PtrToStructure<Point>(data))
                    ? button : MouseButtons.None;
            } else if ((kind == LeftButtonUp && dismissPress == MouseButtons.Left) ||
                       (kind == RightButtonUp && dismissPress == MouseButtons.Right)) {
                if (!trayIconBounds.Contains(Marshal.PtrToStructure<Point>(data))) dismissPress = MouseButtons.None;
            }
            StopTrackingIfIdle();
        }
        return CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    void OnMenuClosed(object sender, ToolStripDropDownClosedEventArgs close) {
        openMenuButton = MouseButtons.None;
        // WinForms may report a tray press as CloseCalled as well as a focus change.
        if (close.CloseReason == ToolStripDropDownCloseReason.Keyboard ||
            close.CloseReason == ToolStripDropDownCloseReason.ItemClicked) dismissPress = MouseButtons.None;
        StopTrackingIfIdle();
    }

    void StopTrackingIfIdle() {
        if (openMenuButton == MouseButtons.None && dismissPress == MouseButtons.None) StopTracking();
    }

    void StopTracking() {
        if (mouseHook == IntPtr.Zero) return;
        UnhookWindowsHookEx(mouseHook);
        mouseHook = IntPtr.Zero;
    }

    void ToggleMenu(object sender, MouseEventArgs click) {
        if (click.Button != MouseButtons.Left && click.Button != MouseButtons.Right) return;
        ContextMenuStrip menu = click.Button == MouseButtons.Left ? modeMenu : actionMenu;
        bool hide = click.Button == dismissPress;
        dismissPress = MouseButtons.None;
        if (hide || menu.Visible) {
            if (menu.Visible) menu.Close();
            StopTrackingIfIdle();
            return;
        }
        (menu == modeMenu ? actionMenu : modeMenu).Close();
        Rectangle bounds = GetTrayIconBounds();
        // Give the popup a foreground owner so the menu loop sees Escape and outside clicks.
        if (menuOwner.Handle == IntPtr.Zero) menuOwner.CreateHandle(new CreateParams());
        SetForegroundWindow(menuOwner.Handle);
        menu.Show(Cursor.Position, ToolStripDropDownDirection.AboveLeft);
        if (!menu.Visible) return;
        openMenuButton = click.Button;
        trayIconBounds = bounds;
        if (mouseHook == IntPtr.Zero && !bounds.IsEmpty)
            mouseHook = SetWindowsHookEx(LowLevelMouseHook, observeMouse, GetModuleHandle(null), 0);
    }

    internal void Update(string mode, bool serviceAvailable) {
        int theme = TrayColors.UsesDarkTheme("SystemUsesLightTheme") ? 1 : 0;
        selected = serviceAvailable ? Array.IndexOf(Program.Modes, mode) : -1;
        notification.Icon = selected >= 0 ? modeIcons[selected, theme] ?? appIcon : appIcon;
        string status = serviceAvailable ? "No supported mode selected" : "Service unavailable";
        if (selected >= 0) status = mode;
        notification.Text = "Armoury Crate Mode Switcher: " + status;
        UpdateModeSelection(theme);

        // Re-register even if the elevated watcher missed Explorer's restart broadcast.
        IntPtr currentTaskbar = FindWindow("Shell_TrayWnd", null);
        if (currentTaskbar != taskbar) {
            notification.Visible = false;
            notification.Visible = currentTaskbar != IntPtr.Zero;
            taskbar = currentTaskbar;
        }
    }

    void UpdateModeSelection(int theme) {
        for (int i = 0; i < modeMenu.Items.Count; i++) {
            var item = (ToolStripMenuItem)modeMenu.Items[i];
            item.Image = menuImages[i, theme];
            item.Checked = i == selected;
            string label = Program.Modes[i];
            item.Text = item.Checked && !modeMenu.ShowCheckMargin ? label + ModeMenu.SelectionMark : label;
        }
    }

    public void Dispose() {
        StopTracking();
        notification.Dispose();
        modeMenu.Dispose();
        actionMenu.Dispose();
        if (settingsImage != null) settingsImage.Dispose();
        if (exitImage != null) exitImage.Dispose();
        if (settings != null) settings.Dispose();
        menuOwner.DestroyHandle();
        foreach (Image image in menuImages) if (image != null) image.Dispose();
        foreach (Icon icon in modeIcons) if (icon != null) icon.Dispose();
        if (appIcon != null) appIcon.Dispose();
        if (menuFont != null) menuFont.Dispose();
    }
}

internal sealed class TrayColors {
    const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    internal readonly bool HighContrast = SystemInformation.HighContrast;
    internal readonly bool Dark;
    internal readonly Color Background, Border, Hover, Accent, Text;
    internal readonly Color ControlFill, ControlHover, ControlPressed, ControlText, ControlOutline;
    internal readonly Color CheckedChoiceOutline, CheckedChoiceMark;

    internal static RegistryKey OpenThemeKey() {
        return Registry.CurrentUser.OpenSubKey(PersonalizeKey);
    }

    internal static bool UsesDarkTheme(string setting) {
        if (SystemInformation.HighContrast) return SystemColors.MenuText.GetBrightness() >= 0.5f;
        using (RegistryKey key = OpenThemeKey()) return key != null && Equals(key.GetValue(setting), 0);
    }

    internal TrayColors() {
        if (HighContrast) {
            Background = SystemColors.Menu;
            Text = SystemColors.MenuText;
            return;
        }
        Dark = UsesDarkTheme("SystemUsesLightTheme");
        Background = Dark ? Color.FromArgb(41, 41, 41) : Color.FromArgb(250, 250, 250);
        Border = Dark ? Color.FromArgb(69, 69, 69) : Color.FromArgb(211, 211, 211);
        Hover = Dark ? Color.FromArgb(64, 64, 64) : Color.FromArgb(235, 235, 235);
        Accent = Dark ? Color.FromArgb(255, 121, 145) : Color.FromArgb(184, 32, 69);
        Text = Dark ? Color.FromArgb(245, 245, 245) : Color.FromArgb(30, 30, 30);
        ControlFill = Dark ? Color.FromArgb(212, 212, 212) : Color.FromArgb(48, 48, 48);
        ControlHover = Dark ? Color.FromArgb(203, 203, 203) : Color.FromArgb(64, 64, 64);
        ControlPressed = Dark ? Color.FromArgb(191, 191, 191) : Color.FromArgb(34, 34, 34);
        ControlText = Dark ? Color.FromArgb(32, 32, 32) : Color.White;
        ControlOutline = Dark ? Color.FromArgb(150, 150, 150) : Color.FromArgb(112, 112, 112);
        CheckedChoiceOutline = Dark ? Color.FromArgb(174, 174, 174) : Color.FromArgb(65, 65, 65);
        CheckedChoiceMark = Dark ? Color.White : Color.FromArgb(68, 68, 68);
    }

    internal Color ChoiceOutline(bool isChecked) {
        return isChecked ? CheckedChoiceOutline : ControlOutline;
    }
}

internal sealed class TrayMenuRenderer : ToolStripSystemRenderer {
    readonly TrayColors colors;
    readonly bool tintImages;

    internal TrayMenuRenderer(TrayColors colors, bool tintImages) {
        this.colors = colors;
        this.tintImages = tintImages;
    }

    protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e) {
        if (!tintImages || e.Image == null) { base.OnRenderItemImage(e); return; }

        Color ink = colors.HighContrast && e.Item.Selected ? SystemColors.HighlightText : colors.Text;
        var tint = new ColorMatrix { Matrix40 = ink.R / 255f, Matrix41 = ink.G / 255f, Matrix42 = ink.B / 255f };
        using (var attributes = new ImageAttributes()) {
            attributes.SetColorMatrix(tint);
            e.Graphics.DrawImage(e.Image, e.ImageRectangle, 0, 0, e.Image.Width, e.Image.Height, GraphicsUnit.Pixel, attributes);
        }
    }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) {
        if (colors.HighContrast) { base.OnRenderToolStripBackground(e); return; }
        using (var brush = new SolidBrush(colors.Background)) e.Graphics.FillRectangle(brush, e.AffectedBounds);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) {
        if (colors.HighContrast) { base.OnRenderToolStripBorder(e); return; }
        using (var pen = new Pen(colors.Border)) e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) {
        if (colors.HighContrast || e.Vertical) { base.OnRenderSeparator(e); return; }
        Rectangle bounds = e.Item.ContentRectangle;
        int inset = (int)Math.Round(12 * e.ToolStrip.DeviceDpi / 96.0);
        int center = bounds.Top + bounds.Height / 2;
        using (var pen = new Pen(colors.Border))
            e.Graphics.DrawLine(pen, bounds.Left + inset, center, bounds.Right - inset - 1, center);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e) {
        if (colors.HighContrast) {
            base.OnRenderMenuItemBackground(e);
        } else if (e.Item.Selected) {
            // WinForms includes the left border in item bounds and stops before the right border.
            var bounds = new Rectangle(1, 1, e.Item.Width - 1, e.Item.Height - 2);
            using (var brush = new SolidBrush(colors.Hover)) e.Graphics.FillRectangle(brush, bounds);
        }

        var menu = e.Item.Owner as ToolStripDropDownMenu;
        var item = e.Item as ToolStripMenuItem;
        if (menu != null && menu.ShowCheckMargin && item != null) DrawRadioButton(e.Graphics, menu, item);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) {
        // The item background pass draws the radio for both checked and unchecked rows.
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) {
        var menu = e.Item.Owner as ToolStripDropDownMenu;
        if (menu != null && menu.ShowImageMargin) {
            // Keep the same icon-to-label gap with and without WinForms' check column.
            int shift = (int)Math.Round((menu.ShowCheckMargin ? 10 : 7) * menu.DeviceDpi / 96.0);
            Rectangle bounds = e.TextRectangle;
            bounds.Offset(e.Item.RightToLeft == RightToLeft.Yes ? shift : -shift, 0);
            e.TextRectangle = bounds;
        }
        base.OnRenderItemText(e);
    }

    void DrawRadioButton(Graphics graphics, ToolStripDropDownMenu menu, ToolStripMenuItem item) {
        int left = (int)Math.Round(6 * menu.DeviceDpi / 96.0);
        if (item.RightToLeft == RightToLeft.Yes)
            left = item.Width - left - SettingsChoiceAppearance.RadioSize(menu.DeviceDpi);
        Color outline = colors.HighContrast ? (item.Selected ? SystemColors.HighlightText : SystemColors.MenuText)
            : colors.ChoiceOutline(item.Checked);
        Color dot = colors.HighContrast ? outline : colors.CheckedChoiceMark;
        SettingsChoiceAppearance.DrawRadioButton(graphics, left, item.Height, menu.DeviceDpi, outline, dot, item.Checked);
    }
}

internal static class DesktopWindowManager {
    [DllImport("dwmapi.dll")]
    internal static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}

internal sealed class SettingsWindow : Form {
    const int DwmwaCloak = 13;
    readonly TrayColors colors = new TrayColors();
    readonly TableLayoutPanel rows;
    readonly Label status;

    [DllImport("user32.dll")]
    static extern bool RedrawWindow(IntPtr window, IntPtr rect, IntPtr region, uint flags);

    internal SettingsWindow(Icon icon, ModeHotkeys hotkeys) {
        Text = "Armoury Crate Mode Switcher Settings";
        Icon = icon;
        Font = SystemFonts.MenuFont;
        ForeColor = colors.Text;
        BackColor = colors.Background;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.Manual;
        MinimumSize = new Size(SizeFromClientSize(new Size(340, 0)).Width, 0);
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        AutoSize = true;

        rows = new TableLayoutPanel {
            AutoSize = true, Dock = DockStyle.Top, ColumnCount = 1, Padding = new Padding(8)
        };
        status = new Label {
            AutoSize = true, Margin = new Padding(9, 6, 9, 4), Visible = false,
            ForeColor = colors.HighContrast ? colors.Text : colors.Accent
        };
        AddOption("Enable &hotkeys", () => hotkeys.Enabled, hotkeys.SetEnabled);
        AddDesktopMenuOptions();
        AddOption("&Start with Windows", () => WatcherTask.StartsWithWindows, value => WatcherTask.StartsWithWindows = value);
        rows.Controls.Add(status);
        rows.Controls.Add(CreateFooter());
        Controls.Add(rows);
    }

    internal void ShowPrepared() {
        const uint invalidate = 0x0001, erase = 0x0004, allChildren = 0x0080, updateNow = 0x0100;
        // Keep the window out of view while WinForms lays out and paints its controls.
        SetWindowAttribute(DwmwaCloak, 1);
        try {
            Show();
            RedrawWindow(Handle, IntPtr.Zero, IntPtr.Zero, invalidate | erase | allChildren | updateNow);
        } finally {
            SetWindowAttribute(DwmwaCloak, 0);
        }
    }

    Control CreateFooter() {
        var footer = new TableLayoutPanel {
            AutoSize = true, ColumnCount = 3,
            Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0, 5, 0, 0)
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var version = new Label {
            Text = "ACMS v" + Application.ProductVersion, AutoSize = true,
            Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 8, 0)
        };
        var github = new LinkLabel {
            Text = "&GitHub", AccessibleName = "ACMS on GitHub", AutoSize = true,
            Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 12, 0)
        };
        if (!colors.HighContrast) {
            github.LinkColor = colors.Accent;
            github.ActiveLinkColor = colors.Text;
        }
        github.LinkClicked += delegate {
            try {
                // Let the desktop shell open the browser under the signed-in user's token.
                const int desktopWindow = 8, needDispatch = 1;
                dynamic shellWindows = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39")));
                object location = 0, root = null;
                int handle;
                dynamic desktop = shellWindows.FindWindowSW(ref location, ref root, desktopWindow, out handle, needDispatch);
                desktop.Document.Application.ShellExecute("https://github.com/notuxius/armoury-crate-mode-switcher", "", "", "open", 1);
            } catch (Exception error) {
                ShowError(error, "Could not open GitHub.");
            }
        };
        footer.Controls.Add(version, 0, 0);
        footer.Controls.Add(github, 1, 0);
        footer.Controls.Add(CreateCloseButton(), 2, 0);
        return footer;
    }

    Button CreateCloseButton() {
        var close = new Button {
            Text = "&Close", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Anchor = AnchorStyles.Right, MinimumSize = new Size(88, 30),
            Padding = new Padding(12, 2, 12, 2), Margin = Padding.Empty
        };
        close.Click += delegate { Close(); };
        if (colors.HighContrast) return close;

        close.FlatStyle = FlatStyle.Flat;
        // Keep the dark-theme button edge visible when the fill dims.
        close.FlatAppearance.BorderSize = colors.Dark ? 1 : 0;
        close.FlatAppearance.BorderColor = colors.ControlFill;
        close.BackColor = colors.ControlFill;
        close.ForeColor = colors.ControlText;
        close.FlatAppearance.MouseOverBackColor = colors.ControlHover;
        close.FlatAppearance.MouseDownBackColor = colors.ControlPressed;
        EventHandler updateShape = delegate {
            int cut = (int)Math.Round(5 * close.DeviceDpi / 96.0);
            int width = close.Width, height = close.Height;
            using (var outline = new GraphicsPath()) {
                outline.AddPolygon(new[] {
                    new Point(0, 0), new Point(width - cut, 0), new Point(width, cut),
                    new Point(width, height), new Point(cut, height), new Point(0, height - cut)
                });
                close.Region = new Region(outline);
            }
        };
        close.SizeChanged += updateShape;
        updateShape(close, EventArgs.Empty);
        return close;
    }

    void AddDesktopMenuOptions() {
        var placement = new FlowLayoutPanel {
            AccessibleName = "Desktop right-click menu position", AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, Margin = new Padding(24, 0, 0, 3)
        };
        CheckBox menu = AddOption("&Desktop right-click menu", () => ModeMenu.DesktopMenuEnabled, value => {
            ModeMenu.DesktopMenuEnabled = value;
            placement.Visible = value;
        });
        placement.Visible = menu.Checked;
        rows.Controls.Add(placement);

        string saved = null;
        if (menu.Enabled) {
            try { saved = ModeMenu.DesktopMenuPosition; }
            catch (Exception error) { ShowError(error, "Some settings could not be loaded."); }
        }
        placement.Enabled = saved != null;
        RadioButton selected = null;
        var options = new[] {
            new { Label = "&Automatic", Position = "Auto" },
            new { Label = "&Top", Position = "Top" },
            new { Label = "&Bottom", Position = "Bottom" }
        };
        foreach (var choice in options) {
            RadioButton option = colors.HighContrast ? new RadioButton() : new SettingsRadioButton(colors);
            option.Text = choice.Label;
            option.Tag = choice.Position;
            option.AutoSize = true;
            placement.Controls.Add(option);
            option.Checked = Equals(option.Tag, saved);
            if (option.Checked) selected = option;
            option.CheckedChanged += delegate {
                if (!option.Checked || option == selected) return;
                try {
                    ModeMenu.DesktopMenuPosition = (string)option.Tag;
                    selected = option;
                    status.Visible = false;
                } catch (Exception error) {
                    selected.Checked = true;
                    ShowError(error, "Could not save this setting.");
                }
            };
        }
    }

    CheckBox AddOption(string label, Func<bool> read, Action<bool> write) {
        CheckBox option = colors.HighContrast ? new CheckBox() : new SettingsCheckBox(colors);
        option.Text = label;
        option.AutoSize = true;
        option.Dock = DockStyle.Fill;
        option.Margin = colors.HighContrast ? Padding.Empty : new Padding(0, 0, 0, 3);
        option.Padding = new Padding(9, 8, 9, 8);
        try { option.Checked = read(); }
        catch (Exception error) {
            option.Enabled = false;
            ShowError(error, "Some settings could not be loaded.");
        }
        option.Click += delegate {
            try {
                write(option.Checked);
                status.Visible = false;
            } catch (Exception error) {
                option.Checked = !option.Checked;
                ShowError(error, "Could not save this setting.");
            }
        };
        rows.Controls.Add(option);
        return option;
    }

    void ShowError(Exception error, string message) {
        Program.Log(error.ToString(), "watcher-error.txt");
        status.Text = message;
        status.Visible = true;
    }

    protected override void OnLoad(EventArgs e) {
        base.OnLoad(e);
        if (!colors.HighContrast) {
            SetWindowAttribute(20, colors.Dark ? 1 : 0); // DWMWA_USE_IMMERSIVE_DARK_MODE
            SetWindowAttribute(34, ColorTranslator.ToWin32(colors.Border));
            SetWindowAttribute(35, ColorTranslator.ToWin32(colors.Background));
            SetWindowAttribute(36, ColorTranslator.ToWin32(colors.Text));
        }
        Point cursor = Cursor.Position;
        Rectangle area = Screen.FromPoint(cursor).WorkingArea;
        Location = new Point(Math.Max(area.Left, Math.Min(cursor.X - Width, area.Right - Width)),
            Math.Max(area.Top, Math.Min(cursor.Y - Height, area.Bottom - Height)));
    }

    void SetWindowAttribute(int attribute, int value) {
        DesktopWindowManager.DwmSetWindowAttribute(Handle, attribute, ref value, sizeof(int));
    }

    protected override bool ProcessDialogKey(Keys keyData) {
        if (keyData != Keys.Escape) return base.ProcessDialogKey(keyData);
        Close();
        return true;
    }
}

internal sealed class SettingsCheckBox : CheckBox {
    readonly SettingsChoiceAppearance appearance;

    internal SettingsCheckBox(TrayColors colors) {
        appearance = new SettingsChoiceAppearance(this, colors, radio: false);
    }

    public override Size GetPreferredSize(Size proposedSize) { return appearance.GetPreferredSize(); }

    protected override void OnPaint(PaintEventArgs e) {
        appearance.Paint(e.Graphics, Checked, ShowKeyboardCues, Focused && ShowFocusCues);
    }
}

internal sealed class SettingsRadioButton : RadioButton {
    readonly SettingsChoiceAppearance appearance;

    internal SettingsRadioButton(TrayColors colors) {
        appearance = new SettingsChoiceAppearance(this, colors, radio: true);
        Anchor = AnchorStyles.Left | AnchorStyles.Right;
        Margin = new Padding(0, 0, 0, 2);
        Padding = new Padding(5, 4, 8, 4);
    }

    public override Size GetPreferredSize(Size proposedSize) { return appearance.GetPreferredSize(); }

    protected override void OnPaint(PaintEventArgs e) {
        appearance.Paint(e.Graphics, Checked, ShowKeyboardCues, Focused && ShowFocusCues);
    }
}

internal sealed class SettingsChoiceAppearance {
    const int LabelGap = 11;
    const TextFormatFlags LabelFlags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
        TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping;

    readonly ButtonBase button;
    readonly TrayColors colors;
    readonly bool radio;
    bool hovered;

    internal SettingsChoiceAppearance(ButtonBase button, TrayColors colors, bool radio) {
        this.button = button;
        this.colors = colors;
        this.radio = radio;
        button.MouseEnter += delegate { hovered = true; button.Invalidate(); };
        button.MouseLeave += delegate { hovered = false; button.Invalidate(); };
    }

    static int ScalePixel(int value, int dpi) { return (int)Math.Round(value * dpi / 96.0); }
    int ScalePixel(int value) { return ScalePixel(value, button.DeviceDpi); }
    internal static int RadioSize(int dpi) { return ScalePixel(14, dpi); }
    int GlyphSize { get { return radio ? RadioSize(button.DeviceDpi) : ScalePixel(18); } }

    internal Size GetPreferredSize() {
        Size label = TextRenderer.MeasureText(button.Text, button.Font, Size.Empty, LabelFlags);
        return new Size(button.Padding.Horizontal + GlyphSize + ScalePixel(LabelGap) + label.Width,
            button.Padding.Vertical + Math.Max(GlyphSize, label.Height));
    }

    internal void Paint(Graphics graphics, bool isChecked, bool showMnemonic, bool drawFocus) {
        Color background = button.Enabled && hovered ? colors.Hover : button.BackColor;
        using (var brush = new SolidBrush(background)) graphics.FillRectangle(brush, button.ClientRectangle);

        Color outline = colors.ChoiceOutline(isChecked && button.Enabled);
        Color mark = button.Enabled ? colors.CheckedChoiceMark : outline;
        if (radio) {
            DrawRadioButton(graphics, button.Padding.Left, button.Height, button.DeviceDpi, outline, mark, isChecked);
        } else {
            DrawCheckBox(graphics, outline, mark, isChecked);
        }

        int left = button.Padding.Left + GlyphSize + ScalePixel(LabelGap);
        var label = Rectangle.FromLTRB(left, 0, button.Width - button.Padding.Right, button.Height);
        TextRenderer.DrawText(graphics, button.Text, button.Font, label,
            button.Enabled ? button.ForeColor : colors.ControlOutline,
            showMnemonic ? LabelFlags : LabelFlags | TextFormatFlags.HidePrefix);
        if (drawFocus) {
            int inset = ScalePixel(2);
            ControlPaint.DrawFocusRectangle(graphics, Rectangle.Inflate(button.ClientRectangle, -inset, -inset), colors.Text, background);
        }
    }

    internal static void DrawRadioButton(Graphics graphics, int left, int height, int dpi, Color outlineColor, Color dotColor, bool isChecked) {
        int size = RadioSize(dpi);
        float centerX = left + size / 2f, centerY = height / 2f;
        int stroke = ScalePixel(1, dpi);
        float radius = (size - stroke) / 2f;
        float corner = radius - 4f * size / 14f;
        var outline = new[] {
            new PointF(centerX - corner, centerY - radius), new PointF(centerX + corner, centerY - radius),
            new PointF(centerX + radius, centerY - corner), new PointF(centerX + radius, centerY + corner),
            new PointF(centerX + corner, centerY + radius), new PointF(centerX - corner, centerY + radius),
            new PointF(centerX - radius, centerY + corner), new PointF(centerX - radius, centerY - corner)
        };
        SmoothingMode smoothing = graphics.SmoothingMode;
        PixelOffsetMode pixelOffset = graphics.PixelOffsetMode;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        if (isChecked) {
            float diameter = ScalePixel(6, dpi);
            using (var brush = new SolidBrush(dotColor))
                graphics.FillEllipse(brush, centerX - diameter / 2, centerY - diameter / 2, diameter, diameter);
        }
        using (var pen = new Pen(outlineColor, stroke)) graphics.DrawPolygon(pen, outline);
        graphics.PixelOffsetMode = pixelOffset;
        graphics.SmoothingMode = smoothing;
    }

    void DrawCheckBox(Graphics graphics, Color outlineColor, Color markColor, bool isChecked) {
        int size = GlyphSize;
        float x = button.Padding.Left + 0.5f, y = (button.Height - size) / 2 + 0.5f;
        float edge = size - 1, cut = ScalePixel(4);
        var outline = new[] {
            new PointF(x, y), new PointF(x + edge - cut, y), new PointF(x + edge, y + cut),
            new PointF(x + edge, y + edge), new PointF(x + cut, y + edge), new PointF(x, y + edge - cut)
        };
        SmoothingMode smoothing = graphics.SmoothingMode;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        if (isChecked) {
            using (var pen = new Pen(markColor, ScalePixel(2))) {
                pen.StartCap = pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                graphics.DrawLines(pen, new[] { new PointF(x + edge * 0.25f, y + edge * 0.51f),
                    new PointF(x + edge * 0.43f, y + edge * 0.68f), new PointF(x + edge * 0.75f, y + edge * 0.33f) });
            }
        }
        using (var pen = new Pen(outlineColor, ScalePixel(1))) graphics.DrawPolygon(pen, outline);
        graphics.SmoothingMode = smoothing;
    }
}

internal sealed class RegistryModeWatch : IDisposable {
    const uint NotifyLastSet = 0x00000004;
    readonly Func<RegistryKey> openKey;
    readonly Action onChange;
    readonly EventWaitHandle signal = new AutoResetEvent(false);
    RegistryKey key;
    RegisteredWaitHandle wait;

    [DllImport("advapi32.dll")]
    static extern int RegNotifyChangeKeyValue(SafeRegistryHandle key, bool subtree, uint filter,
        SafeWaitHandle signal, bool asynchronous);

    internal RegistryModeWatch(Func<RegistryKey> openKey, Action onChange) {
        this.openKey = openKey;
        this.onChange = onChange;
    }

    internal void EnsureRegistered() {
        if (wait != null) return;
        try {
            if (key == null) key = openKey();
            if (key == null) return;
            int result = RegNotifyChangeKeyValue(key.Handle, false, NotifyLastSet, signal.SafeWaitHandle, true);
            if (result != 0) throw new System.ComponentModel.Win32Exception(result);
            wait = ThreadPool.RegisterWaitForSingleObject(signal, delegate { onChange(); }, null, Timeout.Infinite, true);
        } catch (Exception error) {
            if (key != null) key.Dispose();
            key = null;
            signal.Reset();
            Program.Log(error.ToString(), "watcher-error.txt");
        }
    }

    internal void Rearm() {
        if (wait != null) wait.Unregister(null);
        wait = null;
        EnsureRegistered();
    }

    public void Dispose() {
        if (wait != null) wait.Unregister(null);
        if (key != null) key.Dispose();
        signal.Dispose();
    }
}

// Registered external-program interface implemented by the installed ASUS
// ThrottlePlugin. wParam=2 selects one bit: Silent=2, Performance=4, Turbo=8.
// This queues the service's normal full-profile job and its UWP notifications.
internal static class ArmouryService {
    const string ExternalKey = @"SOFTWARE\ASUS\ARMOURY CRATE Service\ThrottlePlugin\External";
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SendMessageTimeout(IntPtr window, uint message, UIntPtr wp, IntPtr lp, uint flags, uint timeout, out UIntPtr result);
    static IntPtr Endpoint() {
        IntPtr window = FindWindow("UserSessionManagerEventClass", "User Session Helper Window");
        if (window == IntPtr.Zero) throw new InvalidOperationException("Start the Armoury Crate service to change mode");
        uint pid; GetWindowThreadProcessId(window, out pid);
        using (Process owner = Process.GetProcessById((int)pid)) {
            string expected = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"ASUS\Armoury Crate Service\ArmouryCrate.UserSessionHelper.exe");
            if (owner.SessionId != Process.GetCurrentProcess().SessionId ||
                !String.Equals(owner.MainModule.FileName, expected, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Armoury Crate service endpoint could not be verified");
        }
        using (var service = new System.ServiceProcess.ServiceController("ArmouryCrateService"))
            if (service.Status != System.ServiceProcess.ServiceControllerStatus.Running)
                throw new InvalidOperationException("Start the Armoury Crate service to change mode");
        return window;
    }
    static int Value(RegistryKey key, string name) {
        object value = key.GetValue(name);
        if (!(value is int)) throw new InvalidOperationException("Armoury Crate mode information is unavailable");
        return (int)value;
    }
    internal static void Check() {
        Endpoint();
        using (RegistryKey key = OpenModeKey()) {
            if (key == null) throw new InvalidOperationException("Open Armoury Crate once to initialize operating modes");
            Value(key, "SelectedMode"); Value(key, "IsLocked");
            if ((Value(key, "EnabledModes") & (2 | 4 | 8)) == 0)
                throw new InvalidOperationException("Armoury Crate does not expose compatible Silent, Performance or Turbo modes on this computer");
        }
    }
    internal static bool IsAvailable() {
        try { Endpoint(); return true; }
        catch { return false; }
    }
    internal static RegistryKey OpenModeKey() { return Registry.LocalMachine.OpenSubKey(ExternalKey); }
    internal static string CurrentMode() {
        try {
            using (RegistryKey key = OpenModeKey()) {
                if (key == null || Value(key, "IsLocked") != 0) return "";
                int mode = Value(key, "SelectedMode");
                return mode == 2 ? "Silent" : mode == 4 ? "Performance" : mode == 8 ? "Turbo" : "";
            }
        } catch { return ""; }
    }
    internal static bool Select(string mode) {
        using (var gate = new System.Threading.Mutex(false, @"Local\ASUSArmouryModeRequest")) {
            bool owned = false;
            try {
                try { owned = gate.WaitOne(15000); } catch (System.Threading.AbandonedMutexException) { owned = true; }
                if (!owned) throw new InvalidOperationException("Another mode change is still running");
                IntPtr window = Endpoint();
                int mask = mode == "Silent" ? 2 : mode == "Performance" ? 4 : 8;
                using (RegistryKey key = OpenModeKey()) {
                    if (key == null) throw new InvalidOperationException("Open Armoury Crate once to initialize operating modes");
                    if (Value(key, "IsLocked") != 0) throw new InvalidOperationException("Armoury Crate is busy changing profiles");
                    if ((Value(key, "EnabledModes") & mask) == 0) throw new InvalidOperationException("This mode is currently unavailable in Armoury Crate");
                }
                uint message = RegisterWindowMessage("Operating Mode Notification from External Program");
                UIntPtr result;
                if (message == 0 || SendMessageTimeout(window, message, new UIntPtr(2), new IntPtr(mask), 2, 3000, out result) == IntPtr.Zero)
                    throw new InvalidOperationException("Armoury Crate did not receive the mode request");
                // Delivery alone is not acceptance. Confirm the service's own state.
                var watch = Stopwatch.StartNew();
                bool sawPopup = false;
                while (watch.ElapsedMilliseconds < 15000) {
                    if (!sawPopup) sawPopup = NativeAsusOsd.Visible();
                    if (CurrentMode() == mode) return sawPopup;
                    System.Threading.Thread.Sleep(10);
                }
                throw new InvalidOperationException("Armoury Crate did not confirm the requested mode");
            } finally { if (owned) gate.ReleaseMutex(); }
        }
    }
}

// Display-only message verified against this laptop's installed ASUS OSD.
// ASUS owns the window, rendering, icons, placement and dismissal animation.
internal static class NativeAsusOsd {
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr FindWindow(string className, string windowName);
    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SendMessageTimeout(IntPtr window, uint message, UIntPtr wParam, IntPtr lParam, uint flags, uint timeout, out UIntPtr result);

    internal static bool Visible() {
        IntPtr window = FindWindow("CNewOsd", null);
        return window != IntPtr.Zero && IsWindowVisible(window);
    }

    internal static bool Show(string mode) {
        try {
            IntPtr window = FindWindow("CNewOsd", null);
            if (window == IntPtr.Zero) return false;
            uint pid;
            GetWindowThreadProcessId(window, out pid);
            using (Process owner = Process.GetProcessById((int)pid)) {
                if (!String.Equals(owner.ProcessName, "AsusOSD", StringComparison.OrdinalIgnoreCase) ||
                    owner.SessionId != Process.GetCurrentProcess().SessionId) return false;
            }
            // Armoury Crate uses the 200-series THROTTLEGEAR_*6 artwork.
            // 207 selects "Performance"; 200 would show "Balanced".
            // These are display-only IDs, not the driver's 2/0/1 mode values.
            uint value = mode == "Silent" ? 202u : mode == "Turbo" ? 201u : 207u;
            UIntPtr result;
            if (SendMessageTimeout(window, 0x5F7, new UIntPtr((value << 16) | 0xAEu), IntPtr.Zero,
                0x0002, 1500, out result) == IntPtr.Zero || result.ToUInt64() != 1) return false;
            // The ASUS window starts drawing on its next 41 ms animation tick.
            var draw = Stopwatch.StartNew();
            while (!IsWindowVisible(window) && draw.ElapsedMilliseconds < 250) System.Threading.Thread.Sleep(10);
            return IsWindowVisible(window);
        } catch { return false; }
    }
}

internal sealed class ModeToast : Form {
    readonly string label;
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly Stopwatch clock = new Stopwatch();
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams {
        get { CreateParams cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x00000080 | 0x00000020; return cp; }
    }
    internal ModeToast(string message) {
        label = message;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None; ClientSize = new Size(328, 132);
        BackColor = Color.FromArgb(22, 23, 27);
        DoubleBuffered = true;
        Text = "ASUS Mode notification";
        Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(area.Left + (area.Width - Width) / 2, area.Bottom - Height - 56);
        using (GraphicsPath shape = Rounded(new RectangleF(0, 0, Width, Height), 14)) Region = new Region(shape);
        timer.Interval = 30;
        timer.Tick += delegate {
            double ms = clock.Elapsed.TotalMilliseconds;
            const double duration = 3200;
            if (ms >= duration) { Close(); return; }
            Opacity = Math.Min(1, Math.Min(ms / 120, (duration - ms) / 220)) * 0.97;
        };
        Shown += delegate { Opacity = 0; clock.Start(); timer.Start(); };
    }
    static GraphicsPath Rounded(RectangleF r, float radius) {
        GraphicsPath p = new GraphicsPath(); float d = radius * 2;
        p.AddArc(r.X,r.Y,d,d,180,90); p.AddArc(r.Right-d,r.Y,d,d,270,90);
        p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90); p.AddArc(r.X,r.Bottom-d,d,d,90,90); p.CloseFigure(); return p;
    }
    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e); Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (Pen border = new Pen(Color.FromArgb(65, 66, 72)))
        using (GraphicsPath outline = Rounded(new RectangleF(0.5f,0.5f,Width-1,Height-1),14)) g.DrawPath(border,outline);
        using (SolidBrush red = new SolidBrush(Color.FromArgb(237, 38, 70)))
            g.FillPolygon(red, new Point[] {new Point(25,0),new Point(118,0),new Point(110,3),new Point(25,3)});
        using (Font small = new Font("Segoe UI", 8.5f, FontStyle.Bold))
        using (Font title = new Font("Segoe UI", 13, FontStyle.Regular))
        using (SolidBrush muted = new SolidBrush(Color.FromArgb(153, 155, 164)))
        using (SolidBrush white = new SolidBrush(Color.FromArgb(242, 242, 242))) {
            const float x = 24;
            g.DrawString("MODE UNAVAILABLE", small, muted, x, 28);
            g.DrawString(label, title, white, new RectangleF(x, 48, Width-x-16, 58));
        }
    }
    protected override void Dispose(bool disposing) {
        if (disposing) timer.Dispose();
        base.Dispose(disposing);
    }
}
