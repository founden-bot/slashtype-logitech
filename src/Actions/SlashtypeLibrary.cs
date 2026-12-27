namespace Loupedeck.TextSnippetsPlugin
{
    using System;

    /// <summary>Connects a Slashtype library, shows the code to type while it waits, and brings the list up to date once connected.</summary>
    public class ConnectSlashtype : PluginDynamicCommand
    {
        public ConnectSlashtype() : base("Connect Slashtype", "Optional: puts your Slashtype library on your keys. Shows a code to type on slashtype.co.", "Slashtype library") { }

        protected override Boolean OnLoad() { ((TextSnippetsPlugin)this.Plugin).Connection.Changed += this.ActionImageChanged; return true; }
        protected override Boolean OnUnload() { ((TextSnippetsPlugin)this.Plugin).Connection.Changed -= this.ActionImageChanged; return true; }

        protected override void RunCommand(String _)
        {
            var connection = ((TextSnippetsPlugin)this.Plugin).Connection;
            if (connection.Connected) connection.Refresh(true); else connection.Connect();
        }

        protected override String GetCommandDisplayName(String _, PluginImageSize size)
        {
            var connection = (this.Plugin as TextSnippetsPlugin)?.Connection;
            return connection?.Code ?? (connection?.Connected == true ? "Update from Slashtype" : "Connect Slashtype");
        }
    }

    /// <summary>Forgets the library and its key on this computer.</summary>
    public class DisconnectSlashtype : PluginDynamicCommand
    {
        public DisconnectSlashtype() : base("Disconnect Slashtype", "Takes your Slashtype library off your keys and forgets its key on this computer.", "Slashtype library") { }

        protected override void RunCommand(String _) => ((TextSnippetsPlugin)this.Plugin).Connection.Disconnect();
    }
}
