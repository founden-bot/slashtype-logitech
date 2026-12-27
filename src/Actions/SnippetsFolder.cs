namespace Loupedeck.TextSnippetsPlugin
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    /// <summary>All saved snippets behind one key: it opens a page of them, and a press puts one in.</summary>
    public class SnippetsFolder : PluginDynamicFolder
    {
        public SnippetsFolder()
        {
            this.DisplayName = "My snippets";
            this.Description = "Opens all your saved snippets; press one to put it where the cursor is.";
            this.GroupName = "";
        }

        private TextSnippetsPlugin Own => (TextSnippetsPlugin)this.Plugin;

        public override Boolean Load() { this.Own.Library.Changed += this.ButtonActionNamesChanged; return true; }
        public override Boolean Unload() { this.Own.Library.Changed -= this.ButtonActionNamesChanged; return true; }

        public override Boolean Activate() { this.Own.Connection.Refresh(); return true; }

        public override IEnumerable<String> GetButtonPressActionNames(DeviceType _) => this.Own.Library.All().Select(s => this.CreateCommandName(s.Id)).ToList();

        public override String GetCommandDisplayName(String id, PluginImageSize _) => this.Own.Library.Find(id)?.Name ?? "";

        public override void RunCommand(String id)
        {
            var snippet = this.Own.Library.Find(id);
            if (snippet != null) this.Own.Typer.Insert(snippet.Text);
        }
    }
}
