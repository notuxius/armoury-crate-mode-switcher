using System;
using System.Collections.Generic;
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
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

internal sealed class Mode {
    internal readonly string Name;
    internal readonly int Mask;
    internal readonly uint OsdId;

    Mode(string name, int mask, uint osdId) {
        Name = name;
        Mask = mask;
        OsdId = osdId;
    }

    internal static readonly Mode Windows = new Mode("Windows", 1, 204);
    internal static readonly Mode Silent = new Mode("Silent", 2, 202);
    internal static readonly Mode Performance = new Mode("Performance", 4, 207);
    internal static readonly Mode Turbo = new Mode("Turbo", 8, 201);
    internal static readonly Mode Manual = new Mode("Manual", 16, 203);
    // Tablet is a posture indicator. Its bit is local to the tray preferences.
    internal static readonly Mode Tablet = new Mode("Tablet", 32, 0);
    internal string Label { get { return this == Tablet ? "Tablet/Vertical" : Name; } }

    // Keep request indices stable across the tray, installed launchers and hotkeys.
    internal static readonly Mode[] All = { Silent, Performance, Turbo, Windows, Manual, Tablet };
    internal static readonly Mode[] Shortcuts = Array.FindAll(All, mode => mode != Tablet);
    internal static readonly Mode[] DesktopMenu = { Silent, Performance, Turbo };
}

internal static class Program {
    internal const string StateKey = @"Software\ASUSModeShortcuts";

    [STAThread]
    static int Main(string[] args) {
        long received = Stopwatch.GetTimestamp();
        bool start = args.Length == 0 || (args.Length == 1 && args[0] == "--start");
        try {
            // The normal menu path only signals an already-running helper.
            int shortcut = args.Length == 2 ? Array.FindIndex(Mode.DesktopMenu, item => item.Name == args[1]) : -1;
            if (shortcut >= 0 && args[0] == "--request") {
                if (ModeRequests.TrySend(shortcut, received)) return 0;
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
            if (shortcut < 0) return 2;
            Mode mode = Mode.DesktopMenu[shortcut];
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

    internal static void ApplyMode(Mode mode, long received, SwitchTooltips tooltips = null) {
        long started = Stopwatch.GetTimestamp();
        if (mode == Mode.Turbo && SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline)
            throw new InvalidOperationException("Connect AC power for Turbo mode");
        bool changed;
        bool hidePopup = tooltips != null && tooltips.HideAsusPopup;
        bool servicePopup = ArmouryService.Select(mode, hidePopup, out changed);
        long confirmed = Stopwatch.GetTimestamp();
        bool skipPopup = hidePopup || (changed && !servicePopup && tooltips != null && tooltips.PreferWindows);
        bool nativeShown = !skipPopup && (servicePopup || NativeAsusOsd.Show(mode));
        long feedback = Stopwatch.GetTimestamp();
        string popupStatus = hidePopup ? "skipped (Hide ASUS mode popup)" : skipPopup ? "skipped (Windows notification)" :
            nativeShown ? "observed" : "unavailable";
        Log("Armoury Crate service confirmed " + mode.Name + "; ASUS native OSD " + popupStatus
            + "; DispatchMs=" + Milliseconds(received, started) + "; ConfirmMs=" + Milliseconds(started, confirmed)
            + "; OsdMs=" + Milliseconds(confirmed, feedback));
        try {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(StateKey)) {
                key.SetValue("LastAppliedMode", mode.Name);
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
            Mode current = serviceAvailable ? ArmouryService.ReadState().Selected : null;
            string mode = current == null ? "" : current.Name;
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
        foreach (Mode shortcut in Mode.DesktopMenu) {
            string mode = shortcut.Name;
            using (RegistryKey entry = commands.OpenSubKey("ASUSModeShortcuts." + mode, true)) {
                if (entry == null || (string)entry.GetValue("ASUSModeShortcuts", "") != "1") continue;
                // This reflects Armoury Crate service state, not raw firmware telemetry.
                string label = mode == selected ? mode + "  \u25CF" : mode;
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

// The current user and SYSTEM can submit a fixed mode index. The newest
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

// A message-only window registers the hotkeys without taking focus.
internal sealed class ModeHotkeys : NativeWindow, IDisposable {
    const string EnabledValue = "HotkeysEnabled";
    const uint Modifiers = 0x4007; // MOD_NOREPEAT | MOD_CONTROL | MOD_ALT | MOD_SHIFT
    static readonly char[] Keys = Array.ConvertAll(Mode.Shortcuts, mode => mode.Name[0]);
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
            if (!registered[i]) registered[i] = RegisterHotKey(Handle, i + 1, Modifiers, Keys[i]);
    }
    internal bool NeedsRetry { get { return Enabled && Array.IndexOf(registered, false) >= 0; } }
    internal string ShortcutLabel(int index) {
        return registered[index] ? "Ctrl+Alt+Shift+" + Keys[index] : "";
    }
    internal string Status {
        get {
            if (!Enabled) return "disabled";
            var status = new string[Keys.Length];
            for (int i = 0; i < Keys.Length; i++) status[i] = Keys[i] + "=" + registered[i];
            return String.Join(", ", status);
        }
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
            // Only the singleton watcher can recover a mask left by a forced exit.
            ModePopupFilter.RestorePreviousMask();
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
                if (!disposed && mode >= 0 && mode < Mode.Shortcuts.Length)
                    Program.ApplyMode(Mode.Shortcuts[mode], received, tray == null ? null : tray.Tooltips);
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
            tray.Update(serviceAvailable);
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

[Flags]
internal enum TooltipOption { Enabled = 1, Sensor = 2, ModeChanges = 4, OnlyIfOsdOff = 8, HideAsusPopup = 16 }

internal sealed class SwitchTooltips {
    const string Preference = "Tooltips";
    const TooltipOption Defaults = TooltipOption.Enabled | TooltipOption.Sensor | TooltipOption.OnlyIfOsdOff;
    readonly string config;
    volatile TooltipOption options;
    Mode lastMode;

    internal SwitchTooltips(RegistryKey key, string config) {
        this.config = config;
        int? saved = key == null ? null : key.GetValue(Preference) as int?;
        options = saved.HasValue ? (TooltipOption)saved.Value : Defaults;
    }

    internal bool Has(TooltipOption option) { return (options & option) == option; }

    internal void Set(RegistryKey key, TooltipOption option, bool enabled) {
        TooltipOption next = enabled ? options | option : options & ~option;
        key.SetValue(Preference, (int)next, RegistryValueKind.DWord);
        options = next;
    }

    // Read the current user's scenario preference on demand. A missing or
    // unrecognized value is not evidence that the user turned off HyperFan OSD.
    bool OsdDisabled() {
        try {
            using (var file = File.Open(config, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) {
                if (file.Length > 65536) return false;
                using (var reader = new StreamReader(file)) {
                    var json = new System.Web.Script.Serialization.JavaScriptSerializer();
                    var values = json.DeserializeObject(reader.ReadToEnd()) as Dictionary<string, object>;
                    object value;
                    return values != null && values.TryGetValue("isShowOperatingModeOSD", out value) && Equals(value, false);
                }
            }
        } catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
        catch (FormatException) { return false; }
    }

    internal bool HideAsusPopup {
        get { return Has(TooltipOption.Enabled | TooltipOption.ModeChanges | TooltipOption.HideAsusPopup); }
    }

    internal bool PreferWindows {
        get {
            return HideAsusPopup ||
                (Has(TooltipOption.Enabled | TooltipOption.ModeChanges | TooltipOption.OnlyIfOsdOff) && OsdDisabled());
        }
    }

    internal string ModeMessage(bool available, Mode current) {
        // A lock can briefly hide the selected mode during a switch.
        if (!available || current == Mode.Tablet) {
            lastMode = null;
            return null;
        }
        if (current == null) return null;
        Mode previous = lastMode;
        lastMode = current;
        if (previous == null || previous == current || !Has(TooltipOption.Enabled | TooltipOption.ModeChanges)) return null;
        if (Has(TooltipOption.OnlyIfOsdOff) && !PreferWindows) return null;
        return "Switched to " + current.Label + " mode.";
    }

    internal string SensorMessage(bool? requested, bool? current) {
        if (!requested.HasValue || current != requested || !Has(TooltipOption.Enabled | TooltipOption.Sensor)) return null;
        return requested.Value ? "Proximity sensor turned on." : "Proximity sensor turned off.";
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
    internal readonly SwitchTooltips Tooltips;
    readonly ModePopupFilter popupFilter = new ModePopupFilter();
    readonly ContextMenuStrip modeMenu = CreateMenu();
    readonly ContextMenuStrip actionMenu = CreateMenu(tintImages: true);
    readonly NativeWindow menuOwner = new NativeWindow();
    readonly Icon[,] modeIcons = new Icon[Mode.All.Length, 2];
    readonly Image[,] menuImages = new Image[Mode.All.Length, 2];
    readonly ToolStripItem emptyMenu;
    readonly Bitmap launchImage, sensorImage, settingsImage, exitImage;
    readonly ToolStripItem sensor;
    ProximitySensor sensorTarget;
    Task sensorWork;
    bool sensorOn, openingActions;
    readonly Icon appIcon;
    readonly Font menuFont;
    readonly ModeHotkeys hotkeys;
    readonly MouseHook observeMouse;
    SettingsWindow settings;
    Rectangle trayIconBounds;
    MouseButtons openMenuButton, dismissPress;
    IntPtr taskbar, mouseHook;
    ModeState state;
    bool serviceAvailable;
    int hiddenModes;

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
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(Program.StateKey)) {
                if (key != null) hiddenModes = key.GetValue("HiddenTrayModes") as int? ?? 0;
                Tooltips = new SwitchTooltips(key, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    @"Packages\B9ECED6F.ArmouryCrate_qmba6cd70vzyy\LocalState\ScenarioProfile\Config\CacheConfig.json"));
            }
            menuFont = SystemFonts.MenuFont;
            modeMenu.Font = actionMenu.Font = menuFont;
            string executable = typeof(ModeTray).Assembly.Location;
            string iconFolder = Path.Combine(Path.GetDirectoryName(executable), "icons");
            appIcon = Icon.ExtractAssociatedIcon(executable) ?? (Icon)SystemIcons.Application.Clone();
            Size iconSize = SystemInformation.SmallIconSize;
            int menuIconSize = modeMenu.ImageScalingSize.Height;
            var menuSize = new Size(menuIconSize, menuIconSize);
            for (int i = 0; i < Mode.All.Length; i++) {
                int index = i;
                string mode = Mode.All[i].Name;
                for (int theme = 0; theme < 2; theme++) {
                    string path = Path.Combine(iconFolder, mode + (theme == 0 ? "-light-asus6.ico" : "-dark-asus6.ico"));
                    Icon themedIcon = LoadModeIcon(path, iconSize);
                    if (themedIcon == null) path = Path.Combine(iconFolder, mode + "-menu-asus6.ico");
                    using (Icon icon = themedIcon ?? LoadModeIcon(path, iconSize)) {
                        if (icon == null) continue;
                        using (Icon large = LoadModeIcon(path, menuSize))
                            menuImages[i, theme] = (large ?? icon).ToBitmap();
                        modeIcons[i, theme] = (themedIcon == null ? CreateOriginalTrayIcon(icon) : CreateTrayIcon(path, iconSize))
                            ?? (Icon)icon.Clone();
                    }
                }
                modeMenu.Items.Add(Mode.All[i].Label, null, delegate {
                    if ((state.Enabled & Mode.All[index].Mask) != 0) requestMode(index);
                });
            }
            emptyMenu = modeMenu.Items.Add("No modes available", null, delegate { modeMenu.BeginInvoke((Action)OpenSettings); });
            launchImage = new Bitmap(menuIconSize, menuIconSize);
            sensorImage = new Bitmap(menuIconSize, menuIconSize);
            settingsImage = new Bitmap(menuIconSize, menuIconSize);
            exitImage = new Bitmap(menuIconSize, menuIconSize);
            int stroke = SettingsChoiceAppearance.StrokeAtDpi(actionMenu.DeviceDpi);
            DrawActionImage(launchImage, TrayAction.Launch, stroke);
            DrawActionImage(sensorImage, TrayAction.Sensor, stroke);
            DrawActionImage(settingsImage, TrayAction.Settings, stroke);
            DrawActionImage(exitImage, TrayAction.Exit, stroke);
            // Open windows once the tray popup has released its menu focus.
            actionMenu.Items.Add("Launch Armoury Crate", launchImage, delegate { actionMenu.BeginInvoke((Action)LaunchArmouryCrate); });
            sensor = actionMenu.Items.Add("Proximity sensor", sensorImage, delegate { sensorWork = UpdateSensor(!sensorOn); });
            sensor.Available = sensor.Enabled = false;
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

    enum TrayAction { Launch, Sensor, Settings, Exit }

    static readonly PointF[] SettingsHexagon = {
        new PointF(8f, 1.7f), new PointF(13.5f, 4.8f), new PointF(13.5f, 11.2f),
        new PointF(8f, 14.3f), new PointF(2.5f, 11.2f), new PointF(2.5f, 4.8f)
    };

    static void DrawSettingsSymbol(Graphics graphics, Pen pen) {
        graphics.DrawPolygon(pen, SettingsHexagon);
        graphics.DrawEllipse(pen, 5.7f, 5.7f, 4.6f, 4.6f);
    }

    internal static Icon CreateSettingsIcon(Icon appIcon, TrayColors colors) {
        using (Bitmap frame = appIcon.ToBitmap()) {
            using (Graphics graphics = Graphics.FromImage(frame))
            using (var fill = new SolidBrush(colors.Background))
            using (var border = new Pen(fill, 2.9f) { LineJoin = LineJoin.Round })
            using (var ink = new Pen(colors.Text, 1.75f) { LineJoin = LineJoin.Round }) {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                // Inset the bottom point so the outline survives scaling to the title bar.
                graphics.TranslateTransform(frame.Width * 0.48f, frame.Height * 0.47f);
                graphics.ScaleTransform(frame.Width * 0.52f / 16, frame.Height * 0.52f / 16);
                graphics.FillPolygon(fill, SettingsHexagon);
                graphics.DrawPolygon(border, SettingsHexagon);
                DrawSettingsSymbol(graphics, ink);
            }
            return CopyAndDestroyIcon(frame.GetHicon());
        }
    }

    static void DrawActionImage(Bitmap image, TrayAction action, int stroke) {
        float scale = image.Width / 16f;
        // Center straight strokes on pixels for odd widths and between pixels for even widths.
        float offset = stroke % 2 == 0 ? 0.5f : 0f;
        Func<float, float> snap = v => ((float)Math.Floor(v * scale - offset + 0.5f) + offset) / scale;
        Func<float, float, PointF> point = (x, y) => new PointF(snap(x), snap(y));
        using (Graphics graphics = Graphics.FromImage(image)) {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.ScaleTransform(scale, scale);
            using (var pen = new Pen(Color.Black, stroke / scale) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round }) {
                if (action == TrayAction.Launch) {
                    graphics.DrawLines(pen, new[] {
                        point(7, 3), point(2, 3), point(2, 14), point(13, 14), point(13, 9)
                    });
                    graphics.DrawLine(pen, point(7, 9), point(14, 2));
                    graphics.DrawLines(pen, new[] { point(9, 2), point(14, 2), point(14, 7) });
                } else if (action == TrayAction.Sensor) {
                    graphics.FillEllipse(Brushes.Black, 6.5f, 6.5f, 3, 3);
                    foreach (int angle in new[] { -45, 135 }) {
                        graphics.DrawArc(pen, 4, 4, 8, 8, angle, 90);
                        graphics.DrawArc(pen, 1, 1, 14, 14, angle, 90);
                    }
                } else if (action == TrayAction.Settings) {
                    DrawSettingsSymbol(graphics, pen);
                } else {
                    graphics.DrawLines(pen, new[] {
                        point(8.5f, 4.5f), point(8.5f, 2.5f), point(2.5f, 2.5f),
                        point(2.5f, 13.5f), point(8.5f, 13.5f), point(8.5f, 11.5f)
                    });
                    graphics.DrawLine(pen, point(5.5f, 8), point(14, 8));
                    graphics.DrawLines(pen, new[] { point(11, 5), point(14, 8), point(11, 11) });
                }
            }
        }
    }

    static ContextMenuStrip CreateMenu(bool tintImages = false) {
        var menu = new ContextMenuStrip { ShowImageMargin = true };
        double scale = menu.DeviceDpi / 96.0;
        int iconSize = (int)Math.Round(20 * scale);
        // WinForms keeps fixed side margins. Reserve the extra space for scaled insets.
        int extraWidth = (int)Math.Round(32 * Math.Max(0, scale - 1));
        menu.ImageScalingSize = new Size(iconSize + extraWidth, iconSize);
        menu.HandleCreated += delegate {
            const int windowCornerPreference = 33; // DWMWA_WINDOW_CORNER_PREFERENCE
            int roundSmall = 3; // DWMWCP_ROUNDSMALL
            DesktopWindowManager.DwmSetWindowAttribute(menu.Handle, windowCornerPreference, ref roundSmall, sizeof(int));
        };
        menu.Layout += delegate {
            // WinForms measures shorter rows when the picker has no artwork.
            int height = (int)Math.Round(SettingsChoiceAppearance.RowHeight * menu.DeviceDpi / 96.0);
            foreach (ToolStripItem item in menu.Items) {
                if (!(item is ToolStripMenuItem)) continue;
                int content = item.GetPreferredSize(Size.Empty).Height - item.Padding.Vertical;
                int padding = Math.Max(0, height - content);
                if (item.Padding.Vertical != padding)
                    item.Padding = new Padding(0, padding / 2, 0, padding - padding / 2);
            }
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

    // Activate the same packaged app as Start, independently of its installed version and location.
    [ComImport, Guid("2E941141-7F97-4756-BA1D-9DECDE894A3D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IApplicationActivationManager {
        void ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string appId, IntPtr arguments, uint options, out uint processId);
    }

    void LaunchArmouryCrate() {
        const string appId = "B9ECED6F.ArmouryCrate_qmba6cd70vzyy!App";
        try {
            var manager = (IApplicationActivationManager)Activator.CreateInstance(
                Type.GetTypeFromCLSID(new Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")));
            uint processId;
            const uint noErrorUI = 2; // AO_NOERRORUI: report failures through the tray.
            manager.ActivateApplication(appId, IntPtr.Zero, noErrorUI, out processId);
        } catch (Exception error) {
            Program.Log(error.ToString(), "watcher-error.txt");
            notification.ShowBalloonTip(4000, "Could not launch Armoury Crate",
                "Check that the Armoury Crate app is installed and opens from Start.", ToolTipIcon.Warning);
        }
    }

    internal Task PrepareSensor() {
        if (sensorWork == null || sensorWork.IsCompleted) sensorWork = UpdateSensor(null);
        return sensorWork;
    }

    async Task UpdateSensor(bool? requested) {
        sensor.Enabled = false;
        bool? current = null;
        try {
            if (!requested.HasValue) sensorTarget = ProximitySensor.Find();
            if (sensorTarget != null) current = await Task.Run(() => sensorTarget.ReadOrSet(requested));
            if (sensor.IsDisposed) return;
            ShowSensor(current);
        } catch (Exception error) {
            if (sensor.IsDisposed) return;
            ShowSensor(null);
            Program.Log(error.ToString(), "watcher-error.txt");
        }
        if (requested.HasValue && current != requested)
            notification.ShowBalloonTip(4000, "Could not confirm proximity sensor change",
                "Check the monitor connection and DDC/CI setting.", ToolTipIcon.Warning);
        else ShowTooltip(Tooltips.SensorMessage(requested, current));
    }

    void ShowTooltip(string message) {
        if (message != null)
            notification.ShowBalloonTip(4000, "Armoury Crate Mode Switcher", message, ToolTipIcon.None);
    }

    void ShowSensor(bool? current) {
        sensorOn = current == true;
        sensor.Text = !current.HasValue ? "Proximity sensor" :
            sensorOn ? "Turn off proximity sensor" : sensorTarget.OnAction;
        sensor.Available = sensor.Enabled = current.HasValue;
        if (settings != null && !settings.IsDisposed) settings.UpdateSensor(current.HasValue ? sensorTarget : null);
    }

    void OpenSettings() {
        if (settings != null && !settings.IsDisposed) {
            settings.Activate();
            return;
        }
        settings = new SettingsWindow(appIcon, hotkeys, this);
        settings.UpdateModes(state.Supported);
        if (sensor.Enabled && sensorTarget.IsActive()) settings.UpdateSensor(sensorTarget);
        else PrepareSensor();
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

    void PrepareModeMenu() {
        modeMenu.ShowCheckMargin = !emptyMenu.Available && HasNilesoftShell();
        Size imageSize = actionMenu.ImageScalingSize;
        // WinForms reserves 22 pixels for the radio column. The renderer uses 24 scaled pixels.
        if (modeMenu.ShowCheckMargin) imageSize.Width += (int)Math.Round(24 * modeMenu.DeviceDpi / 96.0) - 22;
        modeMenu.ImageScalingSize = imageSize;
        UpdateModeSelection(TrayColors.UsesDarkTheme("SystemUsesLightTheme") ? 1 : 0);
    }

    async void ToggleMenu(object sender, MouseEventArgs click) {
        if (click.Button != MouseButtons.Left && click.Button != MouseButtons.Right) return;
        if (openingActions) {
            openingActions = false;
            if (click.Button == MouseButtons.Right) return;
        }
        ContextMenuStrip menu = click.Button == MouseButtons.Left ? modeMenu : actionMenu;
        bool hide = click.Button == dismissPress;
        dismissPress = MouseButtons.None;
        if (hide || menu.Visible) {
            if (menu.Visible) menu.Close();
            StopTrackingIfIdle();
            return;
        }
        (menu == modeMenu ? actionMenu : modeMenu).Close();
        Point location = Cursor.Position;
        // Show positions the popup using its size before the Opening event.
        if (menu == modeMenu) {
            PrepareModeMenu();
        } else {
            // Resolve visibility before showing the popup so Settings never moves under the pointer.
            openingActions = true;
            await PrepareSensor();
            if (!openingActions || menu.IsDisposed) return;
            openingActions = false;
        }
        Rectangle bounds = GetTrayIconBounds();
        // Give the popup a foreground owner so the menu loop sees Escape and outside clicks.
        if (menuOwner.Handle == IntPtr.Zero) menuOwner.CreateHandle(new CreateParams());
        SetForegroundWindow(menuOwner.Handle);
        menu.Show(location, ToolStripDropDownDirection.AboveLeft);
        if (!menu.Visible) return;
        openMenuButton = click.Button;
        trayIconBounds = bounds;
        if (mouseHook == IntPtr.Zero && !bounds.IsEmpty)
            mouseHook = SetWindowsHookEx(LowLevelMouseHook, observeMouse, GetModuleHandle(null), 0);
    }

    internal void Update(bool available) {
        serviceAvailable = available;
        state = available ? ArmouryService.ReadState() : new ModeState();
        string message = Tooltips.ModeMessage(available, state.Selected);
        UpdatePopupFilter(message != null);
        int theme = TrayColors.UsesDarkTheme("SystemUsesLightTheme") ? 1 : 0;
        int selected = Array.IndexOf(Mode.All, state.Selected);
        notification.Icon = selected >= 0 ? modeIcons[selected, theme] ?? appIcon : appIcon;
        string status = serviceAvailable ? "No supported mode selected" : "Service unavailable";
        if (selected >= 0) status = state.Selected.Label;
        notification.Text = "ACMS: " + status;
        UpdateModeSelection(theme);
        if (settings != null && !settings.IsDisposed) settings.UpdateModes(state.Supported);

        // Re-register even if the elevated watcher missed Explorer's restart broadcast.
        IntPtr currentTaskbar = FindWindow("Shell_TrayWnd", null);
        if (currentTaskbar != taskbar) {
            notification.Visible = false;
            notification.Visible = currentTaskbar != IntPtr.Zero;
            taskbar = currentTaskbar;
        }
        ShowTooltip(message);
    }

    internal void UpdatePopupFilter(bool modeChanged) {
        uint pid = 0;
        IntPtr window = serviceAvailable && Tooltips.HideAsusPopup ? NativeAsusOsd.VerifiedWindow(out pid) : IntPtr.Zero;
        popupFilter.Update(window, pid, modeChanged);
    }

    internal bool IsShown(Mode mode) { return (hiddenModes & mode.Mask) == 0; }

    internal void SetShown(Mode mode, bool shown) {
        int value = shown ? hiddenModes & ~mode.Mask : hiddenModes | mode.Mask;
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(Program.StateKey))
            key.SetValue("HiddenTrayModes", value, RegistryValueKind.DWord);
        hiddenModes = value;
        UpdateModeSelection(TrayColors.UsesDarkTheme("SystemUsesLightTheme") ? 1 : 0);
    }

    void UpdateModeSelection(int theme) {
        int visible = state.PickerModes & ~hiddenModes;
        for (int i = 0; i < Mode.All.Length; i++) {
            Mode mode = Mode.All[i];
            var item = (ToolStripMenuItem)modeMenu.Items[i];
            item.Enabled = (state.Enabled & mode.Mask) != 0;
            item.Available = (visible & mode.Mask) != 0;
            item.Image = menuImages[i, theme];
            item.Checked = state.Selected == mode;
            // WinForms measures text and shortcuts even on unavailable rows.
            string label = item.Checked && !modeMenu.ShowCheckMargin ? mode.Label + "  \u2713" : mode.Label;
            item.Text = item.Available ? label : "";
            item.ShortcutKeyDisplayString = item.Available && hotkeys != null && i < Mode.Shortcuts.Length
                ? hotkeys.ShortcutLabel(i) : "";
        }
        emptyMenu.Available = visible == 0;
        emptyMenu.Enabled = state.PickerModes != 0;
        emptyMenu.Text = !emptyMenu.Available ? "" : emptyMenu.Enabled ? "Choose modes in Settings..." :
            serviceAvailable ? "No modes available" : "Service unavailable";
    }

    public void Dispose() {
        StopTracking();
        popupFilter.Dispose();
        notification.Dispose();
        modeMenu.Dispose();
        actionMenu.Dispose();
        if (launchImage != null) launchImage.Dispose();
        if (sensorImage != null) sensorImage.Dispose();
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
    internal readonly Color ControlHover, ControlPressed, ControlOutline;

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
        ControlHover = Dark ? Color.FromArgb(76, 76, 76) : Color.FromArgb(223, 223, 223);
        ControlPressed = Dark ? Color.FromArgb(86, 86, 86) : Color.FromArgb(211, 211, 211);
        ControlOutline = Dark ? Color.FromArgb(150, 150, 150) : Color.FromArgb(112, 112, 112);
    }

    internal Color ChoiceColor(bool enabled) {
        return enabled ? Text : ControlOutline;
    }
}

internal sealed class TrayMenuRenderer : ToolStripSystemRenderer {
    readonly TrayColors colors;
    readonly bool tintImages;

    internal TrayMenuRenderer(TrayColors colors, bool tintImages) {
        this.colors = colors;
        this.tintImages = tintImages;
    }

    static int IconLeft(ToolStripDropDownMenu menu) {
        return (int)Math.Round((menu.ShowCheckMargin ? 38 : 14) * menu.DeviceDpi / 96.0);
    }

    protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e) {
        if (e.Image == null) return;
        var menu = (ToolStripDropDownMenu)e.Item.Owner;
        Rectangle bounds = e.ImageRectangle;
        bounds.Width = bounds.Height;
        bounds.X = IconLeft(menu);
        if (e.Item.RightToLeft == RightToLeft.Yes) bounds.X = e.Item.Width - bounds.Right;
        if (!tintImages) {
            e.Graphics.DrawImage(e.Image, bounds);
            return;
        }

        Color ink = colors.HighContrast && e.Item.Selected ? SystemColors.HighlightText : colors.Text;
        var tint = new ColorMatrix { Matrix40 = ink.R / 255f, Matrix41 = ink.G / 255f, Matrix42 = ink.B / 255f };
        using (var attributes = new ImageAttributes()) {
            attributes.SetColorMatrix(tint);
            e.Graphics.DrawImage(e.Image, bounds, 0, 0, e.Image.Width, e.Image.Height, GraphicsUnit.Pixel, attributes);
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
        } else if (e.Item.Enabled && e.Item.Selected) {
            int dpi = e.ToolStrip.DeviceDpi;
            int inset = (int)Math.Round(5 * dpi / 96.0);
            var row = new Rectangle(inset, 0, e.Item.Width + 1 - 2 * inset, e.Item.Height);
            SettingsChoiceAppearance.DrawHover(e.Graphics, row, dpi, colors.Hover);
        }

        var menu = e.Item.Owner as ToolStripDropDownMenu;
        var item = e.Item as ToolStripMenuItem;
        if (menu != null && menu.ShowCheckMargin && item != null) DrawRadioButton(e.Graphics, menu, item);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) {
        // The item background pass draws the radio for both checked and unchecked rows.
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) {
        // Center both text columns in the padded row and reclaim the unused submenu arrow space.
        var menu = (ToolStripDropDownMenu)e.Item.Owner;
        int start = IconLeft(menu) + menu.ImageScalingSize.Height + (int)Math.Round(6 * menu.DeviceDpi / 96.0);
        int end = (int)Math.Round(12 * menu.DeviceDpi / 96.0);
        int left = e.Item.RightToLeft == RightToLeft.Yes ? end : start;
        e.TextRectangle = new Rectangle(left, 0, e.Item.Width - start - end, e.Item.Height);
        if (!colors.HighContrast && !e.Item.Enabled) {
            // The system renderer forces GrayText even on our dark menu.
            TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, e.TextRectangle, colors.ControlOutline, e.TextFormat);
            return;
        }
        if (!colors.HighContrast && e.Text != e.Item.Text)
            e.TextColor = colors.Dark ? Color.FromArgb(190, 190, 190) : Color.FromArgb(92, 92, 92);
        base.OnRenderItemText(e);
    }

    void DrawRadioButton(Graphics graphics, ToolStripDropDownMenu menu, ToolStripMenuItem item) {
        int left = (int)Math.Round(14 * menu.DeviceDpi / 96.0);
        if (item.RightToLeft == RightToLeft.Yes)
            left = item.Width - left - SettingsChoiceAppearance.SizeAtDpi(menu.DeviceDpi);
        Color ink = colors.HighContrast ? (item.Selected ? SystemColors.HighlightText : SystemColors.MenuText)
            : colors.ChoiceColor(item.Enabled);
        SettingsChoiceAppearance.DrawRadioButton(graphics, left, item.Height, menu.DeviceDpi, ink, item.Checked);
    }
}

internal static class DesktopWindowManager {
    [DllImport("dwmapi.dll")]
    internal static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}

internal sealed class SettingsWindow : Form {
    const int DwmwaCloak = 13;
    const int Inset = 8;
    const int TextInset = Inset - 3; // WinForms labels already inset their text.
    const int SectionGap = 12;
    static readonly Padding ChoicePadding = new Padding(Inset, 7, Inset, 7);
    static readonly Padding HintMargin = new Padding(TextInset, 4, 0, 4);
    readonly TrayColors colors = new TrayColors();
    readonly TableLayoutPanel rows;
    readonly Label status;
    readonly ModeTray tray;
    readonly TableLayoutPanel modeOptions;
    readonly FlowLayoutPanel sensorOptions;
    string[] sensorChoices;
    int supportedModes = -1;

    [DllImport("user32.dll")]
    static extern bool RedrawWindow(IntPtr window, IntPtr rect, IntPtr region, uint flags);

    internal SettingsWindow(Icon icon, ModeHotkeys hotkeys, ModeTray tray) {
        this.tray = tray;
        Text = "Armoury Crate Mode Switcher Settings";
        if (icon != null) {
            Icon settingsIcon = ModeTray.CreateSettingsIcon(icon, colors);
            Icon = settingsIcon ?? icon;
            if (settingsIcon != null) Disposed += delegate { settingsIcon.Dispose(); };
        }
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
            AutoSize = true, Dock = DockStyle.Top, ColumnCount = 1,
            Padding = new Padding(Inset, 10, Inset, 16)
        };
        status = new Label {
            AutoSize = true, Margin = HintMargin, Visible = false,
            ForeColor = colors.HighContrast ? colors.Text : colors.Accent
        };
        rows.Controls.Add(CreateHeading("General", first: true));
        AddOption("Enable &hotkeys", () => hotkeys.Enabled, hotkeys.SetEnabled);
        AddDesktopMenuOptions();
        AddOption("&Start with Windows", () => WatcherTask.StartsWithWindows, value => WatcherTask.StartsWithWindows = value);
        rows.Controls.Add(CreateHeading("Left-click menu"));
        modeOptions = new TableLayoutPanel {
            AccessibleName = "Left-click menu", ColumnCount = 2, AutoSize = true,
            Dock = DockStyle.Fill, Margin = Padding.Empty
        };
        modeOptions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        modeOptions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        rows.Controls.Add(modeOptions);
        sensorOptions = new FlowLayoutPanel {
            AutoSize = true, Visible = false, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, Margin = Padding.Empty
        };
        rows.Controls.Add(sensorOptions);
        AddTooltipOptions();
        rows.Controls.Add(status);
        rows.Controls.Add(CreateFooter());
        Controls.Add(rows);
    }

    Label CreateHeading(string text, bool first = false) {
        return new Label {
            Text = text, AutoSize = true, Margin = new Padding(TextInset, first ? 4 : SectionGap, 0, 4),
            ForeColor = colors.HighContrast ? colors.Text : colors.Accent
        };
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
            Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(TextInset, SectionGap, Inset, 0)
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
        close.FlatAppearance.BorderSize = 0;
        close.BackColor = colors.Hover;
        close.ForeColor = colors.Text;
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
            WrapContents = false, Margin = new Padding(SettingsChoiceAppearance.LabelOffset, 0, 0, 0)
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
        AddRadioOptions(placement, new[] { "&Automatic", "&Top", "&Bottom" },
            new[] { "Auto", "Top", "Bottom" }, saved, value => ModeMenu.DesktopMenuPosition = value);
    }

    CheckBox AddTooltipOption(string label, TooltipOption option, int depth) {
        CheckBox box = AddOption(label, () => tray.Tooltips.Has(option), value => {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(Program.StateKey))
                tray.Tooltips.Set(key, option, value);
            tray.UpdatePopupFilter(false);
        });
        box.Margin = new Padding(depth * SettingsChoiceAppearance.LabelOffset, 0, 0, 0);
        return box;
    }

    void AddTooltipOptions() {
        rows.Controls.Add(CreateHeading("Windows notifications"));
        var enabled = AddTooltipOption("Show toolt&ips", TooltipOption.Enabled, 0);
        var sensor = AddTooltipOption("Pro&ximity sensor changes", TooltipOption.Sensor, 1);
        var modes = AddTooltipOption("Operating &mode changes", TooltipOption.ModeChanges, 1);
        var hide = AddTooltipOption("Hide ASUS mode &popup", TooltipOption.HideAsusPopup, 2);
        hide.AccessibleDescription = "Use Windows notifications for mode changes, including Fn+F5. Other ASUS indicators wait about 150 ms.";
        var onlyIfOff = AddTooltipOption("Only when Hyper&Fan OSD is off", TooltipOption.OnlyIfOsdOff, 2);
        onlyIfOff.AccessibleDescription = "Uses HyperFan OSD in Armoury Crate under Assistant, Scenario Profiles.";
        EventHandler update = delegate {
            rows.SuspendLayout();
            sensor.Visible = modes.Visible = enabled.Checked;
            hide.Visible = enabled.Checked && modes.Checked;
            onlyIfOff.Visible = enabled.Checked && modes.Checked && !hide.Checked;
            rows.ResumeLayout(true);
        };
        enabled.CheckedChanged += update;
        modes.CheckedChanged += update;
        hide.CheckedChanged += update;
        update(null, EventArgs.Empty);
    }

    internal void UpdateSensor(ProximitySensor target) {
        string[] choices = target == null ? null : target.Choices;
        if (sensorChoices == choices) return;
        sensorOptions.Visible = false;
        while (sensorOptions.Controls.Count != 0) sensorOptions.Controls[0].Dispose();
        sensorChoices = choices;
        if (choices == null) return;
        string title = target.Neo ? "Proximity sensor distance" : "Proximity sensor sensitivity";
        sensorOptions.Controls.Add(CreateHeading(title));
        var levels = new FlowLayoutPanel {
            AccessibleName = title, AutoSize = true, WrapContents = false, Margin = Padding.Empty
        };
        sensorOptions.Controls.Add(levels);
        string saved = null;
        try { saved = target.Selection; }
        catch (Exception error) { ShowError(error, "Could not load the sensor setting."); }
        AddRadioOptions(levels, choices, choices, saved, value => target.Selection = value);
        sensorOptions.Controls.Add(new Label {
            Text = "Applies next time you turn the sensor on.", AutoSize = true, Margin = HintMargin
        });
        sensorOptions.Visible = true;
    }

    void AddRadioOptions(FlowLayoutPanel panel, string[] labels, string[] values, string saved, Action<string> save) {
        panel.Enabled = saved != null;
        RadioButton selected = null;
        for (int i = 0; i < labels.Length; i++) {
            RadioButton option = colors.HighContrast ? new RadioButton() : new SettingsRadioButton(colors);
            option.Text = labels[i];
            option.Tag = values[i];
            option.AutoSize = true;
            option.Padding = ChoicePadding;
            option.Margin = i > 0 && panel.FlowDirection == FlowDirection.LeftToRight
                ? new Padding(12, 0, 0, 0) : Padding.Empty;
            panel.Controls.Add(option);
            option.Checked = Equals(option.Tag, saved);
            if (option.Checked) selected = option;
            option.CheckedChanged += delegate {
                if (!option.Checked || option == selected) return;
                try {
                    save((string)option.Tag);
                    selected = option;
                    status.Visible = false;
                } catch (Exception error) {
                    selected.Checked = true;
                    ShowError(error, "Could not save this setting.");
                }
            };
        }
    }

    internal void UpdateModes(int supported) {
        if (supportedModes == supported) return;
        supportedModes = supported;
        modeOptions.SuspendLayout();
        while (modeOptions.Controls.Count != 0) modeOptions.Controls[0].Dispose();
        foreach (Mode mode in Mode.All) {
            if ((supported & mode.Mask) == 0) continue;
            string label = mode == Mode.Tablet ? mode.Label + " (auto)" : mode.Label;
            AddOption(label, () => tray.IsShown(mode), value => tray.SetShown(mode, value), modeOptions);
        }
        var hint = new Label {
            Text = supported == 0 ? "No supported modes detected" : "Unavailable profiles appear grayed out.",
            AutoSize = true, Margin = HintMargin
        };
        modeOptions.Controls.Add(hint, 0, (modeOptions.Controls.Count + 1) / 2);
        modeOptions.SetColumnSpan(hint, 2);
        modeOptions.ResumeLayout();
    }

    CheckBox AddOption(string label, Func<bool> read, Action<bool> write, TableLayoutPanel parent = null) {
        CheckBox option = colors.HighContrast ? new CheckBox() : new SettingsCheckBox(colors);
        option.Text = label;
        option.AutoSize = true;
        option.Dock = DockStyle.Fill;
        option.Margin = Padding.Empty;
        option.Padding = ChoicePadding;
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
        (parent ?? rows).Controls.Add(option);
        return option;
    }

    void ShowError(Exception error, string message) {
        Program.Log(error.ToString(), "watcher-error.txt");
        status.Text = message;
        status.Visible = true;
    }

    protected override void WndProc(ref Message message) {
        base.WndProc(ref message);
        if (message.Msg == 0x007E && Visible) { // WM_DISPLAYCHANGE
            UpdateSensor(null);
            tray.PrepareSensor();
        }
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
        AutoScroll = true;
        MaximumSize = area.Size;
        Location = new Point(Math.Max(area.Left, Math.Min(cursor.X - Width, area.Right - Width)),
            Math.Max(area.Top, Math.Min(cursor.Y - Height, area.Bottom - Height)));
        // Expanding an option near the taskbar must keep the footer reachable.
        SizeChanged += delegate {
            Rectangle work = Screen.FromControl(this).WorkingArea;
            if (Bottom > work.Bottom) Top = Math.Max(work.Top, work.Bottom - Height);
        };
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
    }

    public override Size GetPreferredSize(Size proposedSize) { return appearance.GetPreferredSize(); }

    protected override void OnPaint(PaintEventArgs e) {
        appearance.Paint(e.Graphics, Checked, ShowKeyboardCues, Focused && ShowFocusCues);
    }
}

internal sealed class SettingsChoiceAppearance {
    internal const int RowHeight = 32;
    const int ChoiceSize = 16;
    const int LabelGap = 10;
    internal const int LabelOffset = ChoiceSize + LabelGap;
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
    internal static int SizeAtDpi(int dpi) { return ScalePixel(ChoiceSize, dpi); }
    internal static int StrokeAtDpi(int dpi) { return ScalePixel(1, dpi); }
    int GlyphSize { get { return SizeAtDpi(button.DeviceDpi); } }

    internal Size GetPreferredSize() {
        Size label = TextRenderer.MeasureText(button.Text, button.Font, Size.Empty, LabelFlags);
        return new Size(button.Padding.Horizontal + GlyphSize + ScalePixel(LabelGap) + label.Width,
            Math.Max(ScalePixel(RowHeight), button.Padding.Vertical + Math.Max(GlyphSize, label.Height)));
    }

    internal static void DrawHover(Graphics graphics, Rectangle row, int dpi, Color color) {
        int height = Math.Min(row.Height, ScalePixel(28, dpi));
        int top = row.Top + (row.Height - height) / 2, bottom = top + height;
        int cut = ScalePixel(6, dpi);
        var state = graphics.Save();
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var brush = new SolidBrush(color))
            graphics.FillPolygon(brush, new[] {
                new Point(row.Left, top), new Point(row.Right - cut, top), new Point(row.Right, top + cut),
                new Point(row.Right, bottom), new Point(row.Left + cut, bottom), new Point(row.Left, bottom - cut)
            });
        graphics.Restore(state);
    }

    internal void Paint(Graphics graphics, bool isChecked, bool showMnemonic, bool drawFocus) {
        bool highlight = button.Enabled && hovered;
        using (var brush = new SolidBrush(button.BackColor)) graphics.FillRectangle(brush, button.ClientRectangle);
        if (highlight) DrawHover(graphics, button.ClientRectangle, button.DeviceDpi, colors.Hover);

        Color ink = colors.ChoiceColor(button.Enabled);
        if (radio) {
            DrawRadioButton(graphics, button.Padding.Left, button.Height, button.DeviceDpi, ink, isChecked);
        } else {
            DrawCheckBox(graphics, ink, isChecked);
        }

        int left = button.Padding.Left + GlyphSize + ScalePixel(LabelGap);
        var label = Rectangle.FromLTRB(left, 0, button.Width - button.Padding.Right, button.Height);
        TextRenderer.DrawText(graphics, button.Text, button.Font, label,
            button.Enabled ? button.ForeColor : colors.ControlOutline,
            showMnemonic ? LabelFlags : LabelFlags | TextFormatFlags.HidePrefix);
        if (drawFocus) {
            int inset = ScalePixel(2);
            ControlPaint.DrawFocusRectangle(graphics, Rectangle.Inflate(button.ClientRectangle, -inset, -inset),
                colors.Text, highlight ? colors.Hover : button.BackColor);
        }
    }

    internal static void DrawRadioButton(Graphics graphics, int left, int height, int dpi, Color ink, bool isChecked) {
        int size = SizeAtDpi(dpi);
        int stroke = StrokeAtDpi(dpi);
        float centerX = left + size / 2f, centerY = (height - size) / 2 + size / 2f;
        float radius = (size - stroke) / 2f;
        float corner = radius - size * 5f / 18f;
        var outline = new[] {
            new PointF(centerX - corner, centerY - radius), new PointF(centerX + corner, centerY - radius),
            new PointF(centerX + radius, centerY - corner), new PointF(centerX + radius, centerY + corner),
            new PointF(centerX + corner, centerY + radius), new PointF(centerX - corner, centerY + radius),
            new PointF(centerX - radius, centerY + corner), new PointF(centerX - radius, centerY - corner)
        };
        GraphicsState state = graphics.Save();
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        if (isChecked) {
            float diameter = ScalePixel(7, dpi);
            using (var brush = new SolidBrush(ink))
                graphics.FillEllipse(brush, centerX - diameter / 2, centerY - diameter / 2, diameter, diameter);
        }
        using (var pen = new Pen(ink, stroke)) graphics.DrawPolygon(pen, outline);
        graphics.Restore(state);
    }

    void DrawCheckBox(Graphics graphics, Color ink, bool isChecked) {
        int size = GlyphSize, stroke = StrokeAtDpi(button.DeviceDpi);
        float x = button.Padding.Left + stroke / 2f, y = (button.Height - size) / 2 + stroke / 2f;
        float edge = size - stroke, cut = ScalePixel(4);
        var outline = new[] {
            new PointF(x, y), new PointF(x + edge - cut, y), new PointF(x + edge, y + cut),
            new PointF(x + edge, y + edge), new PointF(x + cut, y + edge), new PointF(x, y + edge - cut)
        };
        GraphicsState state = graphics.Save();
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var pen = new Pen(ink, stroke)) {
            graphics.DrawPolygon(pen, outline);
            if (isChecked) {
                pen.StartCap = pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                graphics.DrawLines(pen, new[] { new PointF(x + edge * 0.25f, y + edge * 0.51f),
                    new PointF(x + edge * 0.43f, y + edge * 0.68f), new PointF(x + edge * 0.75f, y + edge * 0.33f) });
            }
        }
        graphics.Restore(state);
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

internal struct ModeState {
    internal readonly int Supported, PickerModes, Enabled;
    internal readonly Mode Selected;

    internal ModeState(int display, int enabled, int selected, bool locked, bool supportsTablet, bool inTabletMode) {
        int profiles = display & (Mode.Windows.Mask | Mode.Silent.Mask | Mode.Performance.Mask | Mode.Turbo.Mask | Mode.Manual.Mask);
        Supported = profiles | (supportsTablet ? Mode.Tablet.Mask : 0);
        // ASUS can display a profile before it accepts requests for it.
        PickerModes = inTabletMode ? Mode.Tablet.Mask : locked ? 0 : profiles;
        Enabled = locked || inTabletMode ? 0 : enabled & profiles;
        Selected = null;
        if (supportsTablet && inTabletMode) Selected = Mode.Tablet;
        else if (!locked && (selected & profiles) != 0)
            Selected = Array.Find(Mode.All, mode => mode.Mask == selected);
    }
}

// The external-program interface accepts one of five profile bits with wParam=2.
// This queues the service's normal full-profile job and its UWP notifications.
internal static class ArmouryService {
    const string ExternalKey = @"SOFTWARE\ASUS\ARMOURY CRATE Service\ThrottlePlugin\External";
    static readonly bool flowDevice = IsFlowDevice();
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);

    static bool IsFlowDevice() {
        try {
            using (RegistryKey bios = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS")) {
                if (bios == null) return false;
                foreach (string field in new[] { "SystemFamily", "SystemProductName" }) {
                    string name = bios.GetValue(field) as string;
                    if (name != null && name.StartsWith("ROG Flow ", StringComparison.OrdinalIgnoreCase)) return true;
                }
            }
        } catch (Exception error) { Program.Log(error.ToString(), "watcher-error.txt"); }
        return false;
    }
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
            if ((ReadState(key).Supported & ~Mode.Tablet.Mask) == 0)
                throw new InvalidOperationException("Armoury Crate does not expose compatible operating modes on this computer");
        }
    }
    internal static bool IsAvailable() {
        try { Endpoint(); return true; }
        catch { return false; }
    }
    internal static RegistryKey OpenModeKey() { return Registry.LocalMachine.OpenSubKey(ExternalKey); }
    internal static ModeState ReadState() {
        try {
            using (RegistryKey key = OpenModeKey())
                if (key != null) return ReadState(key);
        } catch { }
        return new ModeState();
    }

    internal static ModeState ReadState(RegistryKey key) {
        int enabled = Value(key, "EnabledModes");
        int display = key.GetValue("DisplayModes") as int? ?? enabled;
        bool locked = Value(key, "IsLocked") != 0;
        // Some service versions expose only a lock during automatic Flow posture changes.
        const int convertibleSlateMode = 0x2003;
        bool pad = Equals(key.GetValue("IsPadMode"), 1) || Equals(key.GetValue("IsVertical"), 1);
        bool supportsTablet = (key.GetValue("SupportPadMode") as int? ?? (flowDevice || pad ? 1 : 0)) == 1;
        if (supportsTablet && locked && key.GetValue("IsPadMode") == null && GetSystemMetrics(convertibleSlateMode) == 0)
            pad = true;
        return new ModeState(display, enabled, Value(key, "SelectedMode"), locked, supportsTablet, supportsTablet && pad);
    }

    internal static bool Select(Mode mode, bool hidePopup, out bool changed) {
        using (var gate = new System.Threading.Mutex(false, @"Local\ASUSArmouryModeRequest")) {
            bool owned = false;
            try {
                try { owned = gate.WaitOne(15000); } catch (System.Threading.AbandonedMutexException) { owned = true; }
                if (!owned) throw new InvalidOperationException("Another mode change is still running");
                IntPtr window = Endpoint();
                using (RegistryKey key = OpenModeKey()) {
                    if (key == null) throw new InvalidOperationException("Open Armoury Crate once to initialize operating modes");
                    if (Value(key, "IsLocked") != 0) throw new InvalidOperationException("Armoury Crate is busy changing profiles");
                    ModeState state = ReadState(key);
                    if ((state.Enabled & mode.Mask) == 0) throw new InvalidOperationException("This mode is currently unavailable in Armoury Crate");
                    changed = state.Selected != mode;
                    // A repeat produces no mode change for the notification watcher to match.
                    if (hidePopup && !changed) return false;
                }
                uint message = RegisterWindowMessage("Operating Mode Notification from External Program");
                UIntPtr result;
                if (message == 0 || SendMessageTimeout(window, message, new UIntPtr(2), new IntPtr(mode.Mask), 2, 3000, out result) == IntPtr.Zero)
                    throw new InvalidOperationException("Armoury Crate did not receive the mode request");
                // Delivery alone is not acceptance. Confirm the service's own state.
                var watch = Stopwatch.StartNew();
                bool sawPopup = false;
                while (watch.ElapsedMilliseconds < 15000) {
                    if (!hidePopup && !sawPopup) sawPopup = NativeAsusOsd.Visible();
                    if (ReadState().Selected == mode) return sawPopup;
                    System.Threading.Thread.Sleep(10);
                }
                throw new InvalidOperationException("Armoury Crate did not confirm the requested mode");
            } finally { if (owned) gate.ReleaseMutex(); }
        }
    }
}

// ASUS reuses one layered window. Keep it clipped while idle, so even a
// popup that arrives before the service confirms a mode has no first frame.
internal sealed class ModePopupFilter : IDisposable {
    const uint ObjectShow = 0x8002, ObjectHide = 0x8003;
    const int HoldMs = 150;
    const int MatchMs = 450;
    const string MaskProperty = "ACMS.ModePopup.EmptyRegion";
    delegate void WinEventProc(IntPtr hook, uint kind, IntPtr window, int obj, int child, uint thread, int time);
    [DllImport("user32.dll")]
    static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, WinEventProc callback, uint pid, uint thread, uint flags);
    [DllImport("user32.dll")]
    static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")]
    static extern bool ShowWindowAsync(IntPtr window, int command);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool SetProp(IntPtr window, string name, IntPtr value);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr GetProp(IntPtr window, string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr RemoveProp(IntPtr window, string name);
    [DllImport("user32.dll")]
    static extern int GetWindowRgnBox(IntPtr window, out Rectangle bounds);
    [DllImport("user32.dll")]
    static extern bool SetWindowRgn(IntPtr window, IntPtr region, bool redraw);
    [DllImport("gdi32.dll")]
    static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")]
    static extern bool DeleteObject(IntPtr obj);

    readonly WinEventProc onVisibility;
    readonly System.Windows.Forms.Timer reveal = new System.Windows.Forms.Timer { Interval = HoldMs };
    readonly Stopwatch sinceChange = new Stopwatch();
    readonly Stopwatch sinceShow = new Stopwatch();
    IntPtr hook, window;

    internal ModePopupFilter() {
        onVisibility = OnVisibility;
        reveal.Tick += delegate {
            reveal.Stop();
            if (NativeAsusOsd.IsWindowVisible(window)) Unmask(window);
        };
    }

    internal static void RestorePreviousMask() {
        uint pid;
        Unmask(NativeAsusOsd.VerifiedWindow(out pid));
    }

    void Mask() {
        Rectangle bounds;
        // Never replace a region supplied by ASUS or another application.
        if (GetWindowRgnBox(window, out bounds) != 0) return;
        IntPtr empty = CreateRectRgn(0, 0, 0, 0);
        if (empty == IntPtr.Zero) return;
        if (SetProp(window, MaskProperty, new IntPtr(1))) {
            // On success Windows owns the region until it is replaced.
            if (SetWindowRgn(window, empty, true)) return;
            RemoveProp(window, MaskProperty);
        }
        DeleteObject(empty);
        Program.Log("Could not mask the ASUS popup before display.", "watcher-error.txt");
    }

    static void Unmask(IntPtr target) {
        if (target == IntPtr.Zero || GetProp(target, MaskProperty) == IntPtr.Zero) return;
        Rectangle bounds;
        if (GetWindowRgnBox(target, out bounds) == 1 && !SetWindowRgn(target, IntPtr.Zero, true)) {
            Program.Log("Could not restore the ASUS popup window.", "watcher-error.txt");
            return;
        }
        RemoveProp(target, MaskProperty);
    }

    internal void Update(IntPtr target, uint pid, bool modeChanged) {
        if (window != target) {
            Detach();
            if (target == IntPtr.Zero || pid == 0) return;
            // Out-of-context callbacks run on the tray's message loop.
            hook = SetWinEventHook(ObjectShow, ObjectHide, IntPtr.Zero, onVisibility, pid, 0, 0);
            if (hook == IntPtr.Zero) {
                Unmask(target);
                Program.Log("Could not watch the ASUS popup window.", "watcher-error.txt");
                return;
            }
            window = target;
            if (NativeAsusOsd.IsWindowVisible(window)) Unmask(window);
            else Mask();
        }
        if (modeChanged && window != IntPtr.Zero) {
            sinceChange.Restart();
            HideIfMatched();
        }
    }

    void OnVisibility(IntPtr source, uint kind, IntPtr target, int obj, int child, uint thread, int time) {
        if (source != hook || target != window || obj != 0 || child != 0) return;
        reveal.Stop();
        if (kind == ObjectHide) {
            sinceShow.Reset();
            Mask();
            return;
        }
        sinceShow.Restart();
        reveal.Start();
        HideIfMatched();
    }

    void HideIfMatched() {
        if (!sinceChange.IsRunning || sinceChange.ElapsedMilliseconds > MatchMs ||
            !sinceShow.IsRunning || sinceShow.ElapsedMilliseconds > MatchMs) return;
        sinceShow.Reset();
        if (!NativeAsusOsd.IsWindowVisible(window)) return;
        sinceChange.Reset();
        reveal.Stop();
        if (!ShowWindowAsync(window, 0)) // SW_HIDE, without changing future popup settings.
            Program.Log("Could not dismiss the ASUS popup.", "watcher-error.txt");
    }

    void Detach() {
        reveal.Stop();
        if (hook != IntPtr.Zero) UnhookWinEvent(hook);
        Unmask(window);
        hook = window = IntPtr.Zero;
        sinceChange.Reset();
        sinceShow.Reset();
    }

    public void Dispose() {
        Detach();
        reveal.Dispose();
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
    internal static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SendMessageTimeout(IntPtr window, uint message, UIntPtr wParam, IntPtr lParam, uint flags, uint timeout, out UIntPtr result);

    internal static bool Visible() {
        IntPtr window = FindWindow("CNewOsd", null);
        return window != IntPtr.Zero && IsWindowVisible(window);
    }

    internal static IntPtr VerifiedWindow(out uint pid) {
        pid = 0;
        try {
            IntPtr window = FindWindow("CNewOsd", null);
            if (window == IntPtr.Zero || GetWindowThreadProcessId(window, out pid) == 0) return IntPtr.Zero;
            using (Process owner = Process.GetProcessById((int)pid))
            using (Process self = Process.GetCurrentProcess()) {
                if (String.Equals(owner.ProcessName, "AsusOSD", StringComparison.OrdinalIgnoreCase) &&
                    owner.SessionId == self.SessionId) return window;
            }
        } catch (ArgumentException) { }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
        return IntPtr.Zero;
    }

    internal static bool Show(Mode mode) {
        try {
            uint pid;
            IntPtr window = VerifiedWindow(out pid);
            if (window == IntPtr.Zero) return false;
            // Armoury Crate uses the 200-series THROTTLEGEAR_*6 artwork.
            // 207 selects "Performance"; 200 would show "Balanced".
            // These are display-only IDs, not the driver's 2/0/1 mode values.
            uint value = mode.OsdId;
            if (value == 0) return false;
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
