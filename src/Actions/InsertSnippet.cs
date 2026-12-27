namespace Loupedeck.TextSnippetsPlugin
{
    using System;
    using System.Linq;

    /// <summary>A key for one snippet of the person's own list. Changing the snippet changes what the key puts in.</summary>
    public class InsertSnippet : ActionEditorCommand
    {
        private const String SnippetField = "Snippet";

        public InsertSnippet()
        {
            this.Name = "InsertSnippet";
            this.DisplayName = "Insert a saved snippet";
            this.Description = "Puts one of your saved snippets where the cursor is.";
            this.GroupName = "";
            this.ActionEditor.AddControlEx(new ActionEditorListbox(SnippetField, "Snippet", "From your Text Snippets folder, or your Slashtype library when it is connected.").SetRequired());
            this.ActionEditor.ListboxItemsRequested += (_, request) =>
            {
                if (request.ControlName != SnippetField) return;
                foreach (var snippet in ((TextSnippetsPlugin)this.Plugin).Library.All()) request.AddItem(snippet.Id, snippet.Name, Start(snippet.Text));
            };
        }

        internal static String Start(String text)
        {
            var line = String.Join(' ', text.Split(new[] { '\n', '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries).Take(12));
            return line.Length <= 80 ? line : line.Substring(0, 80);
        }

        protected override Boolean RunCommand(ActionEditorActionParameters parameters)
        {
            var plugin = (TextSnippetsPlugin)this.Plugin;
            parameters.TryGetString(SnippetField, out var id);
            var snippet = plugin.Library.Find(id);
            if (snippet == null) { PluginLog.Info("the snippet of this key is gone"); return false; }
            plugin.Typer.Insert(snippet.Text);
            plugin.Connection.Refresh();
            return true;
        }

        protected override String GetCommandDisplayName(ActionEditorActionParameters parameters)
        {
            parameters.TryGetString(SnippetField, out var id);
            return (this.Plugin as TextSnippetsPlugin)?.Library?.Find(id)?.Name ?? this.DisplayName;
        }
    }
}
