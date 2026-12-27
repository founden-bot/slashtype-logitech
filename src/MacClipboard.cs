namespace Loupedeck.TextSnippetsPlugin
{
    using System;
    using System.Collections.Generic;
    using System.Runtime.InteropServices;
    using System.Text;
    using System.Threading;

    /// <summary>
    /// The Mac's general pasteboard through the Objective-C runtime (a plugin has no AppKit bindings of its own). A
    /// snippet is written for this Mac only, never to Universal Clipboard, and marked concealed and transient, the marks
    /// clipboard managers agree on (nspasteboard.org).
    /// </summary>
    internal sealed class MacClipboard : IClipboard
    {
        private const String Objc = "/usr/lib/libobjc.A.dylib";
        [DllImport(Objc)] private static extern IntPtr objc_getClass(String name);
        [DllImport(Objc)] private static extern IntPtr sel_registerName(String name);
        [DllImport(Objc)] private static extern IntPtr objc_autoreleasePoolPush();
        [DllImport(Objc)] private static extern void objc_autoreleasePoolPop(IntPtr pool);
        [DllImport(Objc, EntryPoint = "objc_msgSend")] private static extern IntPtr Send(IntPtr self, IntPtr sel);
        [DllImport(Objc, EntryPoint = "objc_msgSend")] private static extern IntPtr Send(IntPtr self, IntPtr sel, IntPtr a);
        [DllImport(Objc, EntryPoint = "objc_msgSend")] private static extern IntPtr Send(IntPtr self, IntPtr sel, nuint a);
        [DllImport(Objc, EntryPoint = "objc_msgSend")] private static extern IntPtr Send(IntPtr self, IntPtr sel, Byte[] a, nuint b);
        [DllImport(Objc, EntryPoint = "objc_msgSend")] private static extern nint SendNumber(IntPtr self, IntPtr sel);
        [DllImport(Objc, EntryPoint = "objc_msgSend")] [return: MarshalAs(UnmanagedType.I1)] private static extern Boolean SendBool(IntPtr self, IntPtr sel, IntPtr a, IntPtr b);
        [DllImport(Objc, EntryPoint = "objc_msgSend")] [return: MarshalAs(UnmanagedType.I1)] private static extern Boolean SendBool(IntPtr self, IntPtr sel, IntPtr a);

        private const String PlainText = "public.utf8-plain-text", Concealed = "org.nspasteboard.ConcealedType", Transient = "org.nspasteboard.TransientType";
        private const Int64 MostBytes = 80_000_000;
        private const nuint CurrentHostOnly = 1;

        private static IntPtr Sel(String name) => sel_registerName(name);
        private readonly IntPtr board;
        private List<List<KeyValuePair<String, Byte[]>>> kept;
        private Int64 put = -1;

        public MacClipboard()
        {
            NativeLibrary.Load("/System/Library/Frameworks/AppKit.framework/AppKit");
            this.board = Pooled(() => Send(Send(objc_getClass("NSPasteboard"), Sel("generalPasteboard")), Sel("retain")));
        }

        private static T Pooled<T>(Func<T> work)
        {
            var pool = objc_autoreleasePoolPush();
            try { return work(); } finally { objc_autoreleasePoolPop(pool); }
        }

        private static IntPtr NSString(String text)
        {
            var bytes = Encoding.UTF8.GetBytes(text + "\0");
            return Send(objc_getClass("NSString"), Sel("stringWithUTF8String:"), bytes, 0);
        }

        private static String Managed(IntPtr nsString) => nsString == IntPtr.Zero ? "" : Marshal.PtrToStringUTF8(Send(nsString, Sel("UTF8String"))) ?? "";

        public Int64 Stamp => SendNumber(this.board, Sel("changeCount"));

        public Boolean Ours => this.Stamp == this.put;

        public Boolean? Taken => null;

        /// <summary>
        /// A program may promise data it never hands over, and macOS then keeps the reader waiting for minutes. So the
        /// clipboard is read on a thread of its own, and what was read after a second is what there is.
        /// </summary>
        private static Boolean InTime(Action work, Int32 milliseconds)
        {
            var reader = new Thread(() => { try { work(); } catch (Exception problem) { PluginLog.Warning(problem, "clipboard"); } }) { IsBackground = true, Name = "clipboard reader" };
            reader.Start();
            return reader.Join(milliseconds);
        }

        public String Text()
        {
            var text = "";
            InTime(() => text = Pooled(() => Managed(Send(this.board, Sel("stringForType:"), NSString(PlainText)))), 1500);
            return text;
        }

        public Boolean Keep()
        {
            var all = new List<List<KeyValuePair<String, Byte[]>>>();
            var done = InTime(() => Pooled(() =>
            {
                Int64 bytes = 0;
                var items = Send(this.board, Sel("pasteboardItems"));
                for (nint i = 0, n = items == IntPtr.Zero ? 0 : SendNumber(items, Sel("count")); i < n && bytes < MostBytes; i++)
                {
                    var item = Send(items, Sel("objectAtIndex:"), (nuint)i);
                    var types = Send(item, Sel("types"));
                    var one = new List<KeyValuePair<String, Byte[]>>();
                    lock (all) { all.Add(one); }
                    for (nint t = 0, m = SendNumber(types, Sel("count")); t < m && bytes < MostBytes; t++)
                    {
                        var type = Send(types, Sel("objectAtIndex:"), (nuint)t);
                        var data = Send(item, Sel("dataForType:"), type);
                        if (data == IntPtr.Zero) continue;
                        var copy = new Byte[SendNumber(data, Sel("length"))];
                        if (copy.Length > 0) Marshal.Copy(Send(data, Sel("bytes")), copy, 0, copy.Length);
                        bytes += copy.Length;
                        lock (all) { one.Add(new KeyValuePair<String, Byte[]>(Managed(type), copy)); }
                    }
                }
                return true;
            }), 1000);
            if (!done) PluginLog.Info("the clipboard was kept as far as it could be read in a second");
            lock (all)
            {
                this.kept = new List<List<KeyValuePair<String, Byte[]>>>();
                foreach (var one in all) if (one.Count > 0) this.kept.Add(new List<KeyValuePair<String, Byte[]>>(one));
            }
            return true;
        }

        public Boolean Put(String text) => Pooled(() =>
        {
            Send(this.board, Sel("prepareForNewContentsWithOptions:"), CurrentHostOnly);
            var ok = SendBool(this.board, Sel("setString:forType:"), NSString(text), NSString(PlainText));
            SendBool(this.board, Sel("setString:forType:"), NSString(""), NSString(Concealed));
            SendBool(this.board, Sel("setString:forType:"), NSString(""), NSString(Transient));
            this.put = this.Stamp;
            return ok;
        });

        public void GiveBack()
        {
            var back = this.kept;
            this.kept = null;
            if (back == null) return;
            Pooled(() =>
            {
                Send(this.board, Sel("clearContents"));
                if (back.Count == 0) return true;
                var items = Send(objc_getClass("NSMutableArray"), Sel("array"));
                foreach (var one in back)
                {
                    var item = Send(Send(Send(objc_getClass("NSPasteboardItem"), Sel("alloc")), Sel("init")), Sel("autorelease"));
                    foreach (var part in one)
                    {
                        var data = Send(objc_getClass("NSData"), Sel("dataWithBytes:length:"), part.Value, (nuint)part.Value.Length);
                        SendBool(item, Sel("setData:forType:"), data, NSString(part.Key));
                    }
                    Send(items, Sel("addObject:"), item);
                }
                return SendBool(this.board, Sel("writeObjects:"), items);
            });
        }

        public void Dispose() { }
    }
}
