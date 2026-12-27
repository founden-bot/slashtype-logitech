namespace Loupedeck.TextSnippetsPlugin
{
    using System;
    using System.IO;
    using System.Threading;

    /// <summary>Saves the text selected in any app as a new snippet, and says so on the key for a moment.</summary>
    public class SaveSelection : PluginDynamicCommand
    {
        private String said;
        private Timer back;

        public SaveSelection() : base("Save selected text", "Saves the text you selected, in any app, as a new snippet.", "") { }

        protected override void RunCommand(String _)
        {
            var plugin = (TextSnippetsPlugin)this.Plugin;
            plugin.Typer.ReadSelection(text =>
            {
                if (String.IsNullOrWhiteSpace(text)) { this.Say("Select some text first"); return; }
                if (text.Length > Library.LongestText) { this.Say("That text is too long"); return; }
                try
                {
                    var name = Library.NameFor(text);
                    this.Say("Saved: " + (plugin.Connection.Add(name, text) ? name : plugin.Library.Save(text)));
                }
                catch (Exception problem) when (problem is IOException || problem is UnauthorizedAccessException)
                {
                    PluginLog.Warning(problem, "the snippet could not be saved");
                    this.Say("Could not save it");
                }
            });
        }

        private void Say(String words)
        {
            this.said = words;
            this.ActionImageChanged();
            this.back?.Dispose();
            this.back = new Timer(_ => { this.said = null; this.ActionImageChanged(); }, null, 3000, Timeout.Infinite);
        }

        protected override String GetCommandDisplayName(String _, PluginImageSize size) => this.said ?? "Save selected text";
    }

    /// <summary>Opens the folder the snippets are in, to add, change or delete them with any editor.</summary>
    public class OpenSnippets : PluginDynamicCommand
    {
        public OpenSnippets() : base("Edit my snippets", "Opens the folder with your snippets: each text file in it is one.", "") { }

        protected override void RunCommand(String _)
        {
            try { TextSnippetsPlugin.Open(((TextSnippetsPlugin)this.Plugin).Library.MakeFolder()); }
            catch (Exception problem) when (problem is IOException || problem is UnauthorizedAccessException) { PluginLog.Warning(problem, "the folder could not be made"); }
        }
    }
}
