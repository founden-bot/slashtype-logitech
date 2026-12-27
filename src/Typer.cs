namespace Loupedeck.TextSnippetsPlugin
{
    using System;
    using System.Collections.Concurrent;
    using System.Diagnostics;
    using System.Globalization;
    using System.Threading;

    /// <summary>
    /// Puts a snippet where the cursor is: fills in its date, time or what was copied, lends the clipboard to it, has
    /// Logitech's service press Command-V or Ctrl+V, and gives the person's own clipboard back. A text is pasted rather
    /// than typed key by key, because typed keys are the app's to correct ("teh" becomes "the", quotes turn curly).
    /// One thread does it all, one press after another.
    /// </summary>
    internal sealed class Typer : IDisposable
    {
        /// <summary>How long a snippet stays on the clipboard: once the app has read it, on a Mac (which never says who read it), at most.</summary>
        private const Int32 AfterItIsTaken = 400, WhenNobodySays = 2000, AtMost = 8000;
        private const Int32 MostArrows = 2000;

        private readonly TextSnippetsPlugin plugin;
        private readonly BlockingCollection<Action> jobs = new BlockingCollection<Action>(64);
        private readonly Thread thread;
        private IClipboard clipboard;

        // Whether a snippet is on the clipboard now, since when, and since when the app has it.
        private Boolean lent;
        private Stopwatch since, sinceTaken;

        public Typer(TextSnippetsPlugin plugin)
        {
            this.plugin = plugin;
            this.thread = new Thread(this.Run) { IsBackground = true, Name = "Text Snippets" };
            this.thread.Start();
        }

        public void Insert(String text) => this.Add(() => this.InsertNow(text));

        /// <summary>Copies what is selected in the app in front and hands it over ("" when nothing was); the clipboard stays as it was.</summary>
        public void ReadSelection(Action<String> then) => this.Add(() => then(this.SelectionNow()));

        private void Add(Action job)
        {
            try { if (!this.jobs.TryAdd(job)) PluginLog.Warning("too many presses are waiting"); }
            catch (InvalidOperationException) { } // the plugin is closing
        }

        private void Run()
        {
            try { this.clipboard = OperatingSystem.IsWindows() ? new WindowsClipboard() : new MacClipboard(); }
            catch (Exception problem) { PluginLog.Warning(problem, "no clipboard"); return; }
            while (!this.jobs.IsCompleted)
            {
                try
                {
                    if (this.jobs.TryTake(out var job, this.lent ? 50 : Timeout.Infinite)) job();
                    if (this.lent && this.Finished()) this.GiveBack();
                }
                catch (Exception problem) { PluginLog.Warning(problem, "a snippet did not go in"); }
            }
            if (this.lent) this.GiveBack();
            this.clipboard.Dispose();
        }

        private void InsertNow(String text)
        {
            // What the person copied, not the snippet before this one that is still on the clipboard.
            if (this.lent && Placeholders.NeedsClipboard(text)) { this.Settle(); this.GiveBack(); }
            var copied = Placeholders.NeedsClipboard(text) ? this.clipboard.Text() : "";
            var filled = Placeholders.Fill(text, DateTime.Now, copied, CultureInfo.CurrentCulture);
            if (filled.Text.Length == 0) return;

            if (this.lent) this.Settle(); // the app may still have to read the one before
            if (this.lent && !this.clipboard.Ours) this.lent = false; // the person copied something meanwhile
            if (!this.lent && !this.clipboard.Keep()) { PluginLog.Warning("what is on the clipboard cannot be kept"); return; }
            if (!this.clipboard.Put(filled.Text)) { PluginLog.Warning("the clipboard is in use"); this.clipboard.GiveBack(); this.lent = false; return; }
            this.lent = true;
            this.since = Stopwatch.StartNew();
            this.sinceTaken = null;
            Thread.Sleep(OperatingSystem.IsMacOS() ? 60 : 20); // the pasteboard server hands it on

            this.Press(VirtualKeyCode.KeyV, ModifierKey.ControlOrCommand);
            if (filled.CursorBack > 0 && filled.CursorBack <= MostArrows)
            {
                this.Settle();
                for (var i = 0; i < filled.CursorBack; i++) this.Press(VirtualKeyCode.ArrowLeft, ModifierKey.None);
            }
            PluginLog.Info("a snippet went in");
        }

        /// <summary>Waits until the app has had the time to take the text it was just given.</summary>
        private void Settle()
        {
            var most = this.clipboard.Taken.HasValue ? 3000 : 500;
            while (this.since.ElapsedMilliseconds < most && this.clipboard.Taken != true) Thread.Sleep(15);
            if (this.clipboard.Taken == true) Thread.Sleep(120);
        }

        private String SelectionNow()
        {
            if (this.lent) { this.Settle(); this.GiveBack(); }
            if (!this.clipboard.Keep()) return "";
            var before = this.clipboard.Stamp;
            this.Press(VirtualKeyCode.KeyC, ModifierKey.ControlOrCommand);
            var clock = Stopwatch.StartNew();
            while (this.clipboard.Stamp == before && clock.ElapsedMilliseconds < 1200) Thread.Sleep(20);
            if (this.clipboard.Stamp == before) return ""; // nothing was selected, so nothing was copied
            Thread.Sleep(80); // an app writes its formats one after another
            var text = this.clipboard.Text();
            this.clipboard.GiveBack();
            return text;
        }

        private void Press(VirtualKeyCode key, ModifierKey modifier) => this.plugin.ClientApplication.SendKeyboardShortcut(key, modifier);

        private Boolean Finished()
        {
            if (this.since.ElapsedMilliseconds > AtMost) return true;
            if (!this.clipboard.Taken.HasValue) return this.since.ElapsedMilliseconds > WhenNobodySays;
            if (this.clipboard.Taken == true && this.sinceTaken == null) this.sinceTaken = Stopwatch.StartNew();
            return this.sinceTaken != null && this.sinceTaken.ElapsedMilliseconds > AfterItIsTaken;
        }

        private void GiveBack()
        {
            this.lent = false;
            // Something was copied since, by the person or for them: that is what they want to paste next.
            if (this.clipboard.Ours) this.clipboard.GiveBack();
        }

        public void Dispose()
        {
            this.jobs.CompleteAdding();
            this.thread.Join(2500);
        }
    }
}
