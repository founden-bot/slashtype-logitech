namespace Loupedeck.TextSnippetsPlugin
{
    using System;
    using System.Collections.Concurrent;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Runtime.InteropServices;
    using System.Text;
    using System.Threading;

    /// <summary>
    /// Windows' clipboard, the way Slashtype for Windows lends it (its src/Clipboard.cs): the snippet is a promise that
    /// Windows asks this window to keep only when an app reads it, so the app is known to have it before the clipboard
    /// goes back. Clipboard history (Win+V), cloud clipboard and clipboard managers are told to leave it alone. It all
    /// runs on one thread with a window of its own, which always answers: the clipboard's owner must.
    /// </summary>
    internal sealed class WindowsClipboard : IClipboard
    {
        private delegate IntPtr WindowProc(IntPtr window, UInt32 message, IntPtr w, IntPtr l);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WindowClass
        {
            public Int32 Size; public UInt32 Style; public IntPtr Proc; public Int32 ClassExtra, WindowExtra; public IntPtr Instance, Icon, Cursor, Background;
            public String Menu, Name; public IntPtr SmallIcon;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Message { public IntPtr Window; public UInt32 Kind; public IntPtr W, L; public UInt32 Time; public Int32 X, Y; public UInt32 Private; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern UInt16 RegisterClassExW(ref WindowClass windowClass);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr CreateWindowExW(UInt32 exStyle, String className, String name, UInt32 style, Int32 x, Int32 y, Int32 w, Int32 h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
        [DllImport("user32.dll")] private static extern IntPtr DefWindowProcW(IntPtr window, UInt32 message, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] private static extern Int32 GetMessageW(out Message message, IntPtr window, UInt32 min, UInt32 max);
        [DllImport("user32.dll")] private static extern IntPtr DispatchMessageW(ref Message message);
        [DllImport("user32.dll")] private static extern Boolean PostMessageW(IntPtr window, UInt32 message, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] private static extern void PostQuitMessage(Int32 code);
        [DllImport("user32.dll")] private static extern Boolean DestroyWindow(IntPtr window);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandleW(String name);
        [DllImport("user32.dll")] private static extern Boolean OpenClipboard(IntPtr window);
        [DllImport("user32.dll")] private static extern Boolean CloseClipboard();
        [DllImport("user32.dll")] private static extern Boolean EmptyClipboard();
        [DllImport("user32.dll")] private static extern IntPtr GetClipboardOwner();
        [DllImport("user32.dll")] private static extern IntPtr GetOpenClipboardWindow();
        [DllImport("user32.dll")] private static extern UInt32 GetClipboardSequenceNumber();
        [DllImport("user32.dll")] private static extern IntPtr GetClipboardData(UInt32 format);
        [DllImport("user32.dll")] private static extern IntPtr SetClipboardData(UInt32 format, IntPtr data);
        [DllImport("user32.dll")] private static extern UInt32 EnumClipboardFormats(UInt32 format);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern UInt32 RegisterClipboardFormatW(String name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern Int32 GetClipboardFormatNameW(UInt32 format, StringBuilder name, Int32 size);
        [DllImport("user32.dll")] private static extern UInt32 GetWindowThreadProcessId(IntPtr window, out UInt32 process);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalAlloc(UInt32 flags, UIntPtr bytes);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalFree(IntPtr handle);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr handle);
        [DllImport("kernel32.dll")] private static extern Boolean GlobalUnlock(IntPtr handle);
        [DllImport("kernel32.dll")] private static extern UIntPtr GlobalSize(IntPtr handle);

        private const UInt32 RenderFormat = 0x0305, RenderAll = 0x0306, Destroyed = 0x0002, Work = 0x8000, Quit = 0x8001, UnicodeText = 13, Moveable = 2;
        private static readonly IntPtr MessageOnly = new IntPtr(-3);

        /// <summary>Programs that copy whatever lands on the clipboard: their read is not the app's.</summary>
        private static readonly String[] Watchers = { "rdpclip", "ditto", "copyq", "textinputhost", "vmtoolsd", "vboxtray", "clipboardfusion", "clipclip", "clipdiary", "powertoys", "phraseexpress", "parsecd", "teamviewer", "anydesk", "svchost", "slashtype" };

        private readonly UInt32 exclude = RegisterClipboardFormatW("ExcludeClipboardContentFromMonitorProcessing");
        private readonly UInt32 history = RegisterClipboardFormatW("CanIncludeInClipboardHistory");
        private readonly UInt32 cloud = RegisterClipboardFormatW("CanUploadToCloudClipboard");
        private readonly UInt32 ignore = RegisterClipboardFormatW("Clipboard Viewer Ignore");

        private readonly ConcurrentQueue<Action> queue = new ConcurrentQueue<Action>();
        private readonly WindowProc proc; // kept here, or the runtime frees what Windows still calls
        private IntPtr window;
        private String lent;
        private volatile Boolean taken;
        private List<KeyValuePair<UInt32, Byte[]>> kept;

        public WindowsClipboard()
        {
            this.proc = this.Answer;
            var ready = new ManualResetEventSlim();
            new Thread(() => this.Run(ready)) { IsBackground = true, Name = "Text Snippets clipboard" }.Start();
            ready.Wait();
        }

        private void Run(ManualResetEventSlim ready)
        {
            var name = "TextSnippetsClipboard" + Guid.NewGuid().ToString("N");
            var kind = new WindowClass { Size = Marshal.SizeOf<WindowClass>(), Proc = Marshal.GetFunctionPointerForDelegate(this.proc), Instance = GetModuleHandleW(null), Name = name };
            RegisterClassExW(ref kind);
            this.window = CreateWindowExW(0, name, name, 0, 0, 0, 0, 0, MessageOnly, IntPtr.Zero, kind.Instance, IntPtr.Zero);
            if (this.window == IntPtr.Zero) PluginLog.Warning($"no window for the clipboard ({Marshal.GetLastWin32Error()})");
            ready.Set();
            while (GetMessageW(out var message, IntPtr.Zero, 0, 0) > 0) DispatchMessageW(ref message);
        }

        private IntPtr Answer(IntPtr window, UInt32 message, IntPtr w, IntPtr l)
        {
            try
            {
                switch (message)
                {
                    case Work: while (this.queue.TryDequeue(out var work)) work(); return IntPtr.Zero;
                    case RenderFormat: this.Render((UInt32)w.ToInt64()); return IntPtr.Zero;
                    case RenderAll:
                        if (OpenClipboard(window)) { if (GetClipboardOwner() == window) this.Render(UnicodeText); CloseClipboard(); }
                        return IntPtr.Zero;
                    case Quit: DestroyWindow(window); return IntPtr.Zero;
                    case Destroyed: PostQuitMessage(0); return IntPtr.Zero;
                }
            }
            catch (Exception problem) { PluginLog.Warning(problem, "clipboard"); return IntPtr.Zero; }
            return DefWindowProcW(window, message, w, l);
        }

        /// <summary>Runs work on the clipboard's thread and waits for it, but never longer than told.</summary>
        private Boolean On(Action work, Int32 milliseconds)
        {
            var done = new ManualResetEventSlim();
            var late = 0;
            this.queue.Enqueue(() =>
            {
                if (Interlocked.Exchange(ref late, 1) == 0) try { work(); } finally { done.Set(); }
            });
            PostMessageW(this.window, Work, IntPtr.Zero, IntPtr.Zero);
            if (done.Wait(milliseconds)) return true;
            if (Interlocked.Exchange(ref late, 1) == 0) return false; // it had not begun, and now never will
            return done.Wait(3000);
        }

        public Int64 Stamp => GetClipboardSequenceNumber();

        /// <summary>By its owner, not its number: the number also changes when an app reads a promised text.</summary>
        public Boolean Ours => GetClipboardOwner() == this.window;

        public Boolean? Taken => this.taken;

        public String Text()
        {
            var text = "";
            this.On(() =>
            {
                if (!this.TryOpen()) return;
                try { var data = GetClipboardData(UnicodeText); if (data != IntPtr.Zero) text = Encoding.Unicode.GetString(Copy(data)).Split('\0')[0]; }
                finally { CloseClipboard(); }
            }, 2000);
            return text.Replace("\r\n", "\n");
        }

        public Boolean Keep()
        {
            var ok = false;
            this.On(() =>
            {
                if (!this.TryOpen()) return;
                try { ok = this.KeepAll(); } finally { CloseClipboard(); }
            }, 2000);
            return ok;
        }

        public Boolean Put(String text)
        {
            var ok = false;
            this.taken = false;
            this.On(() =>
            {
                if (!this.TryOpen()) return;
                try
                {
                    EmptyClipboard();
                    this.lent = text.Replace("\r\n", "\n").Replace("\n", "\r\n");
                    SetClipboardData(UnicodeText, IntPtr.Zero);
                    this.MarkPrivate();
                    ok = true;
                }
                finally { CloseClipboard(); }
            }, 2000);
            return ok;
        }

        public void GiveBack()
        {
            var back = this.kept;
            this.kept = null;
            if (back == null) return;
            this.On(() =>
            {
                for (var i = 0; i < 6 && !this.TryOpen(); i++) if (i == 5) return;
                try
                {
                    EmptyClipboard();
                    this.lent = null;
                    foreach (var part in back) Set(part.Key, part.Value);
                    if (back.Count > 0) this.MarkPrivate(); // it is in the history already, from when it was copied
                }
                finally { CloseClipboard(); }
            }, 3000);
        }

        public void Dispose() => PostMessageW(this.window, Quit, IntPtr.Zero, IntPtr.Zero);

        private void Render(UInt32 format)
        {
            if (format != UnicodeText || this.lent == null) return;
            var reader = GetOpenClipboardWindow();
            Set(UnicodeText, Encoding.Unicode.GetBytes(this.lent + "\0"));
            UInt32 process = 0;
            if (reader != IntPtr.Zero) GetWindowThreadProcessId(reader, out process);
            var name = "";
            try { if (process != 0) name = Process.GetProcessById((Int32)process).ProcessName.ToLowerInvariant(); }
            catch (Exception problem) when (problem is ArgumentException || problem is InvalidOperationException || problem is System.ComponentModel.Win32Exception) { }
            foreach (var watcher in Watchers) if (name.StartsWith(watcher, StringComparison.Ordinal)) return;
            this.taken = true;
        }

        private Boolean TryOpen()
        {
            for (var i = 0; i < 20; i++) { if (OpenClipboard(this.window)) return true; Thread.Sleep(15); }
            return false;
        }

        private void MarkPrivate()
        {
            var no = BitConverter.GetBytes(0);
            Set(this.exclude, no); Set(this.ignore, no); Set(this.history, no); Set(this.cloud, no);
        }

        private static void Set(UInt32 format, Byte[] bytes)
        {
            var handle = GlobalAlloc(Moveable, (UIntPtr)(UInt32)Math.Max(1, bytes.Length));
            if (handle == IntPtr.Zero) return;
            Marshal.Copy(bytes, 0, GlobalLock(handle), bytes.Length);
            GlobalUnlock(handle);
            if (SetClipboardData(format, handle) == IntPtr.Zero) GlobalFree(handle);
        }

        private static Byte[] Copy(IntPtr handle)
        {
            var size = (Int64)GlobalSize(handle).ToUInt64();
            var at = GlobalLock(handle);
            if (at == IntPtr.Zero || size <= 0) return new Byte[0];
            try { var bytes = new Byte[size]; Marshal.Copy(at, bytes, 0, bytes.Length); return bytes; }
            finally { GlobalUnlock(handle); }
        }

        private static readonly HashSet<UInt32> NotMemory = new HashSet<UInt32> { 2, 3, 9, 14, 0x80, 0x82, 0x83, 0x8E };
        private static readonly HashSet<String> OleOnly = new HashSet<String>(StringComparer.OrdinalIgnoreCase)
        { "DataObject", "Ole Private Data", "Object Descriptor", "Link Source", "Link Source Descriptor", "Embed Source", "Embedded Object", "OwnerLink", "ObjectLink", "Native" };

        /// <summary>Every format that can be given back. False when what is there cannot be kept at all.</summary>
        private Boolean KeepAll()
        {
            var all = new List<KeyValuePair<UInt32, Byte[]>>();
            Int64 bytes = 0; Boolean any = false, picture = false;
            var clock = Stopwatch.StartNew();
            for (var f = EnumClipboardFormats(0); f != 0; f = EnumClipboardFormats(f))
            {
                any = true;
                if (NotMemory.Contains(f) || f == 1 || f == 7 || (f >= 0x200 && f <= 0x3FF)) continue; // no memory, or made by Windows from another one
                if (f == 8 || f == 17) { if (picture) continue; picture = true; }
                if (f >= 0xC000)
                {
                    var name = new StringBuilder(128); GetClipboardFormatNameW(f, name, 128);
                    if (OleOnly.Contains(name.ToString()) || f == this.exclude || f == this.ignore || f == this.history || f == this.cloud) continue;
                }
                if (clock.ElapsedMilliseconds > 700 || bytes > 80_000_000) break;
                var data = GetClipboardData(f);
                if (data == IntPtr.Zero) continue;
                var copy = Copy(data);
                if (copy.Length == 0) continue;
                bytes += copy.Length;
                all.Add(new KeyValuePair<UInt32, Byte[]>(f, copy));
            }
            if (any && all.Count == 0) return false;
            this.kept = all;
            return true;
        }
    }
}
