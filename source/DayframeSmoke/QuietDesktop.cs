using System;
using System.ComponentModel;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

// Run all WPF, owned dialogs and native pin tests on a non-input desktop.
// No SwitchDesktop, simulated input, or fallback to the user's active desktop.
internal static class QuietDesktop
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr mode, int flags, uint access, IntPtr security);
    [DllImport("user32.dll")] private static extern IntPtr GetThreadDesktop(uint id);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetUserObjectInformation(IntPtr value, int index, StringBuilder info, int length, out int needed);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32.dll")] private static extern bool GetExitCodeProcess(IntPtr process, out int exitCode);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Startup
    {
        internal int Size;
        internal string? Reserved, Desktop, Title;
        internal int X, Y, Width, Height, Columns, Rows, Fill, Flags;
        internal short Show, ReservedSize;
        internal IntPtr ReservedData, Input, Output, Error;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo { internal IntPtr Process, Thread; internal int Id, ThreadId; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcess(string image, StringBuilder commandLine, IntPtr processSecurity,
        IntPtr threadSecurity, bool inherit, uint flags, IntPtr environment, string? directory, ref Startup startup, out ProcessInfo info);

    // COM creates a hidden window before an STA entry point. Assign the desktop at
    // process creation so every UI thread, dialog and native helper uses it from birth.
    public static int Run(string[] args, Action<string[]> run)
    {
        var current = new StringBuilder(256);
        if (!GetUserObjectInformation(GetThreadDesktop(GetCurrentThreadId()), 2, current, 512, out _))
            throw new InvalidOperationException("Could not identify desktop. Tests stopped.");
        if (current.ToString().StartsWith("DayframeSmoke-", StringComparison.Ordinal) &&
            Guid.TryParseExact(current.ToString()[14..], "N", out _))
        {
            if (args.Length == 0 || args[0] != "--isolated-child")
            {
                // Timer restart children inherit the private desktop and redirected pipes.
                Prepare();
                run(args);
                return 0;
            }
            using var output = new StreamWriter(Path.Combine(Path.GetTempPath(), current + ".log"), false) { AutoFlush = true };
            Console.SetOut(output); Console.SetError(output);
            try { Prepare(); run(args[1..]); return 0; }
            catch (Exception error) { output.WriteLine(error); return 1; }
        }
        if (args.Length > 0 && args[0] == "--isolated-child")
            throw new InvalidOperationException("Child did not start on the isolated desktop. UI cancelled.");
        var name = "DayframeSmoke-" + Guid.NewGuid().ToString("N");
        var desktop = CreateDesktop(name, IntPtr.Zero, IntPtr.Zero, 0, 0x01FF, IntPtr.Zero);
        if (desktop == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
        var log = Path.Combine(Path.GetTempPath(), name + ".log");
        try
        {
            var start = new Startup { Size = Marshal.SizeOf<Startup>(), Desktop = name };
            var image = Environment.ProcessPath!;
            var command = new StringBuilder("\"").Append(image).Append("\" --isolated-child");
            foreach (var arg in args)
            {
                if (arg.Contains('"')) throw new ArgumentException("Unexpected quote in test argument.");
                command.Append(" \"").Append(arg).Append('\\', arg.Length - arg.TrimEnd('\\').Length).Append('"');
            }
            if (!CreateProcess(image, command, IntPtr.Zero, IntPtr.Zero, false, 0x08000000, IntPtr.Zero,
                null, ref start, out var child)) throw new Win32Exception(Marshal.GetLastWin32Error());
            CloseHandle(child.Thread);
            try
            {
                if (WaitForSingleObject(child.Process, 180000) != 0 || !GetExitCodeProcess(child.Process, out var exit))
                    throw new TimeoutException("Isolated suite exceeded three minutes.");
                if (File.Exists(log)) Console.Write(File.ReadAllText(log));
                else throw new InvalidOperationException("Private desktop test did not initialize.");
                return exit;
            }
            finally { CloseHandle(child.Process); }
        }
        finally { CloseDesktop(desktop); if (File.Exists(log)) File.Delete(log); }
    }

    private static void Prepare()
    {
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(Anchor));
        Console.WriteLine("Isolated UI desktop ready. Test windows use the lower-right corner.");
    }

    private static void Anchor(object sender, RoutedEventArgs args)
    {
        if (sender is not Window window || window != args.OriginalSource) return;
        void Place()
        {
            if (window.WindowState != WindowState.Normal) return;
            var area = SystemParameters.WorkArea;
            window.Left = Math.Max(area.Left, area.Right - window.ActualWidth - 16);
            window.Top = Math.Max(area.Top, area.Bottom - window.ActualHeight - 16);
        }
        Place();
        // Window_Loaded may restore a saved location after this class handler.
        window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(Place));
        window.SizeChanged += (_, _) => Place();
    }
}
