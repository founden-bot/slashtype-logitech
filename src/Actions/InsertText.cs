namespace Loupedeck.TextSnippetsPlugin
{
    using System;

    /// <summary>A key with a text of its own, written in its settings.</summary>
    public class InsertText : ActionEditorCommand
    {
        private const String NameField = "Name", TextField = "Text";

        public InsertText()
        {
            this.Name = "InsertText";
            this.DisplayName = "Insert a text";
            this.Description = "Puts a text where the cursor is. \\n starts a new line; {date}, {time} and {clipboard} are filled in.";
            this.GroupName = "";
            this.ActionEditor.AddControlEx(new ActionEditorTextbox(TextField, "Text", "\\n starts a new line. {date}, {time}, {day} and {clipboard} are filled in.").SetRequired().SetPlaceholder("Best regards,\\nAnna"));
            this.ActionEditor.AddControlEx(new ActionEditorTextbox(NameField, "Name on the key").SetPlaceholder("Sign-off"));
        }

        protected override Boolean RunCommand(ActionEditorActionParameters parameters)
        {
            if (!parameters.TryGetString(TextField, out var text) || text.Length == 0) return false;
            ((TextSnippetsPlugin)this.Plugin).Typer.Insert(Written(text));
            return true;
        }

        protected override String GetCommandDisplayName(ActionEditorActionParameters parameters)
        {
            if (parameters.TryGetString(NameField, out var name) && !String.IsNullOrWhiteSpace(name)) return name;
            return parameters.TryGetString(TextField, out var text) && !String.IsNullOrWhiteSpace(text) ? Library.NameFor(Written(text)) : this.DisplayName;
        }

        /// <summary>\n and \t as people write them on one line; \\n stays the two characters \n.</summary>
        internal static String Written(String text)
        {
            var written = new System.Text.StringBuilder(text.Length);
            for (var i = 0; i < text.Length; i++)
            {
                var next = text[i] == '\\' && i + 1 < text.Length ? text[i + 1] : '\0';
                if (next == 'n') { written.Append('\n'); i++; }
                else if (next == 't') { written.Append('\t'); i++; }
                else if (next == '\\' && i + 2 < text.Length && (text[i + 2] == 'n' || text[i + 2] == 't')) { written.Append('\\').Append(text[i + 2]); i += 2; }
                else written.Append(text[i]);
            }
            return written.ToString();
        }
    }
}
