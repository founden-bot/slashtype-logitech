namespace Loupedeck.TextSnippetsPlugin
{
    using System;

    /// <summary>
    /// The system's clipboard, as <see cref="Typer"/> needs it: lent to a snippet for a moment, then given back with
    /// everything the person had copied. Every call comes from the Typer's one thread.
    /// </summary>
    internal interface IClipboard : IDisposable
    {
        /// <summary>What the person has copied, as text ("" when it is no text).</summary>
        String Text();

        /// <summary>Remembers all that is on the clipboard now. False when it cannot be kept; then nothing is lent.</summary>
        Boolean Keep();

        /// <summary>Puts a text on it, marked so that clipboard histories and other devices leave it alone.</summary>
        Boolean Put(String text);

        /// <summary>A number that changes whenever anybody writes to the clipboard.</summary>
        Int64 Stamp { get; }

        /// <summary>Whether what <see cref="Put"/> wrote is still what is on it: false once anybody copied something.</summary>
        Boolean Ours { get; }

        /// <summary>Whether the app has read the text: null where the system does not say (the Mac).</summary>
        Boolean? Taken { get; }

        /// <summary>Puts back what <see cref="Keep"/> remembered.</summary>
        void GiveBack();
    }
}
