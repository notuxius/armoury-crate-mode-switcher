# Run real Win32 show/hide events on a private desktop with stand-in windows.
$ErrorActionPreference = 'Stop'
Add-Type -ReferencedAssemblies System.Windows.Forms,System.Drawing -TypeDefinition @'
using System;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

public static class ModePopupTest {
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr mode, uint flags, uint access, IntPtr security);
    [DllImport("user32.dll", SetLastError = true)] static extern bool SetThreadDesktop(IntPtr desktop);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern int GetWindowRgnBox(IntPtr window, out Rectangle bounds);

    public static void Run(string path) {
        var desktop = CreateDesktop("ACMS-" + Guid.NewGuid().ToString("N"), IntPtr.Zero, IntPtr.Zero, 0, 0x1ff, IntPtr.Zero);
        if (desktop == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
        try {
            Exception failure = null;
            var thread = new Thread((ThreadStart)delegate {
                try {
                    if (!SetThreadDesktop(desktop)) throw new System.ComponentModel.Win32Exception();
                    Check(Assembly.LoadFrom(path).GetType("ModePopupFilter", true));
                } catch (Exception ex) { failure = ex; }
            });
            thread.IsBackground = true;
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            if (!thread.Join(10000)) throw new Exception("Private desktop test timed out.");
            if (failure != null) throw new Exception("Popup test failed.", failure);
        } finally { CloseDesktop(desktop); }
    }

    static void ExpectRegion(IntPtr window, int expected, string reason) {
        Rectangle bounds;
        if (GetWindowRgnBox(window, out bounds) != expected) throw new Exception(reason);
    }

    static void Pump(int ms) {
        var clock = Stopwatch.StartNew();
        do {
            Application.DoEvents();
            Thread.Sleep(2);
        } while (clock.ElapsedMilliseconds < ms);
    }

    static void ExpectHidden(IntPtr window) {
        var clock = Stopwatch.StartNew();
        do {
            Pump(5);
            ExpectRegion(window, 1, "A mode popup was unmasked.");
            if (!IsWindowVisible(window)) return;
        } while (clock.ElapsedMilliseconds < 500);
        throw new Exception("Matched popup was not dismissed.");
    }

    sealed class Display : Form {
        public int Code, Requests;
        protected override void WndProc(ref Message message) {
            if (message.Msg == 0x5F7) {
                Code = message.WParam.ToInt32();
                Requests++;
                return;
            }
            base.WndProc(ref message);
        }
    }

    static void Check(Type type) {
        const BindingFlags timing = BindingFlags.Static | BindingFlags.NonPublic;
        if ((int)type.GetField("MatchMs", timing).GetRawConstantValue() != 450 ||
            (int)type.GetField("HoldMs", timing).GetRawConstantValue() != 150)
            throw new Exception("Expected a 450 ms match interval and a 150 ms indicator hold.");
        using (var filter = (IDisposable)Activator.CreateInstance(type, true))
        using (var popup = new Display { ShowInTaskbar = false })
        using (var other = new Form { ShowInTaskbar = false })
        using (var self = Process.GetCurrentProcess()) {
            const BindingFlags instance = BindingFlags.NonPublic | BindingFlags.Instance;
            var method = type.GetMethod("Update", instance);
            var dismiss = type.GetMethod("Dismiss", instance);
            Action<IntPtr, bool> update = (target, change) => {
                method.Invoke(filter, new object[] { target, (uint)self.Id });
                if (change) dismiss.Invoke(filter, new object[] { false });
            };
            IntPtr window = popup.Handle;
            var request = type.Assembly.GetType("NativeAsusOsd").GetMethod("Request", timing);
            Func<string, bool, bool> send = (name, replace) => (bool)request.Invoke(null, new object[] {
                window, type.Assembly.GetType("Mode").GetField(name, timing).GetValue(null), replace });
            if (!send("Performance", false)) throw new Exception("Home request failed.");
            Application.DoEvents();
            if (popup.Requests != 1 || popup.Code != 0xCF00AE)
                throw new Exception("Performance was not queued immediately.");
            ShowWindow(window, 8);
            if (send("Silent", false)) throw new Exception("Duplicated an existing ASUS popup.");
            if (!send("Turbo", true)) throw new Exception("Could not refresh the previous Home label.");
            Application.DoEvents();
            if (popup.Requests != 2 || popup.Code != 0xC900AE)
                throw new Exception("A rapid Turbo selection was delayed or lost.");
            ShowWindow(window, 0);
            update(window, false);
            ExpectRegion(window, 1, "The idle window needs an empty region before its first frame.");
            ShowWindow(window, 8);
            ExpectRegion(window, 1, "First frame was exposed before the event callback.");
            Pump(50);
            ExpectRegion(window, 1, "The mask was released during the hold.");
            update(window, true);
            ExpectHidden(window);
            ShowWindow(window, 8);
            Pump(250);
            if (!IsWindowVisible(window)) throw new Exception("One switch hid two popups.");
            ExpectRegion(window, 0, "An unrelated indicator was never revealed.");
            ShowWindow(window, 0);
            Pump(50);
            ExpectRegion(window, 1, "Mask did not return when the indicator closed.");
            dismiss.Invoke(filter, new object[] { true });
            ShowWindow(window, 8);
            ExpectHidden(window);
            ShowWindow(window, 8);
            ExpectHidden(window);
            update(window, true);
            type.GetMethod("AllowMode", instance).Invoke(filter, null);
            ShowWindow(window, 8);
            Pump(250);
            if (!IsWindowVisible(window)) throw new Exception("A previous hide suppressed the next Home selection.");
            ExpectRegion(window, 0, "A previous hide kept the next Home selection masked.");
            ShowWindow(window, 0);
            Pump(50);
            update(window, true);
            ShowWindow(other.Handle, 8);
            Pump(30);
            if (!IsWindowVisible(other.Handle)) throw new Exception("Wrong window hidden.");
            ExpectRegion(other.Handle, 0, "Wrong window masked.");
            ShowWindow(window, 8);
            ExpectHidden(window);
            update(window, true);
            // A delayed ASUS popup still matches beyond the former 350 ms limit.
            Pump(380);
            ShowWindow(window, 8);
            ExpectHidden(window);
            update(window, true);
            Pump(525);
            ShowWindow(window, 8);
            Pump(250);
            if (!IsWindowVisible(window)) throw new Exception("Stale confirmation hid a later popup.");
            ExpectRegion(window, 0, "Stale confirmation kept the mask.");
            update(IntPtr.Zero, false);
            ShowWindow(window, 0);
            update(window, false);
            ShowWindow(window, 8);
            Pump(30);
            update(IntPtr.Zero, false);
            ExpectRegion(window, 0, "Disabling during the hold must immediately reveal the popup.");
            ShowWindow(window, 0);
            Pump(200);
            ExpectRegion(window, 0, "The disabled filter rearmed itself.");
            popup.Region = new Region(new Rectangle(1, 2, 16, 20));
            update(window, false);
            ExpectRegion(window, 2, "An existing custom window region was replaced.");
            update(IntPtr.Zero, false);
            ExpectRegion(window, 2, "Detaching removed a custom window region.");
            popup.Region = null;
            update(window, false);
            ExpectRegion(window, 1, "Filter did not reattach.");
            filter.Dispose();
            ExpectRegion(window, 0, "Exiting left an empty region behind.");
        }
    }
}
'@
[ModePopupTest]::Run((Resolve-Path (Join-Path $PSScriptRoot '..\..\AsusMode.exe')).Path)
Write-Output 'Immediate Home requests, rapid updates, duplicate prevention, masking, late keys, expiry and cleanup passed on a private desktop.'
