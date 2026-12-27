namespace Loupedeck.TextSnippetsPlugin
{
    using System;

    /// <summary>
    /// Text Snippets: press a key on a Logitech keypad, dial, mouse or Actions Ring and a saved text goes in where the
    /// cursor is, with today's date or what was just copied filled in. The parts: <see cref="Library"/> (which snippets
    /// there are), <see cref="Typer"/> (puts one in), <see cref="Connection"/> (a Slashtype library, only when the
    /// person connects one) and one file per action in Actions/.
    /// </summary>
    public class TextSnippetsPlugin : Plugin
    {
        public override Boolean UsesApplicationApiOnly => true;
        public override Boolean HasNoApplication => true;

        internal Library Library { get; private set; }
        internal Typer Typer { get; private set; }
        internal Connection Connection { get; private set; }

        public TextSnippetsPlugin() => PluginLog.Init(this.Log);

        public override void Load()
        {
            this.Library = new Library();
            this.Typer = new Typer(this);
            this.Connection = new Connection(this);
            this.Connection.Start();
#if TEST_DOOR
            TestDoor.Open(this);
#endif
        }

        public override void Unload()
        {
            this.Connection?.Dispose();
            this.Typer?.Dispose();
        }

        /// <summary>Opens a web page or a folder in the person's own browser or file manager.</summary>
        internal static void Open(String target)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true });
            }
            catch (Exception problem)
            {
                PluginLog.Warning(problem, "could not open it");
            }
        }
    }

    /// <summary>The plugin has no application of its own; the API asks for this class all the same.</summary>
    public class TextSnippetsApplication : ClientApplication
    {
        protected override String GetProcessName() => "";
        protected override String GetBundleName() => "";
        public override ClientApplicationStatus GetApplicationStatus() => ClientApplicationStatus.Unknown;
    }

    /// <summary>The plugin's log. Never a snippet's text, a name or a key: only what happened.</summary>
    internal static class PluginLog
    {
        private static PluginLogFile file;
        public static void Init(PluginLogFile log) => file = log;
        public static void Info(String text) => file?.Info(text);
        public static void Warning(String text) => file?.Warning(text);
        public static void Warning(Exception problem, String text) => file?.Warning($"{text}: {problem.GetType().Name}");
    }
}
