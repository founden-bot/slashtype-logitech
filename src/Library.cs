namespace Loupedeck.TextSnippetsPlugin
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text;

    /// <summary>One snippet. <see cref="Id"/> is what a key keeps, so the text can change without setting the key again.</summary>
    internal sealed class Snippet
    {
        public String Id;
        public String Name;
        public String Text;
    }

    /// <summary>
    /// The person's snippets: every .txt file of the folder "Text Snippets" in their home folder (the file's name is the
    /// snippet's name, its contents the text), and after those the ones of a connected Slashtype library. The folder is
    /// theirs: it is made only once they save or open something, any editor changes it, and removing the plugin leaves
    /// it where it is. Until then the three ready-made snippets below are offered.
    /// </summary>
    internal sealed class Library
    {
        public const Int32 LongestText = 100_000;
        private const String Own = "own:", Shared = "library:";

        private static readonly (String Name, String Text)[] Ready =
        {
            ("Thank you", "Hi,\n\nThank you for your message. I'll look into it and get back to you today.\n\nBest regards,\n"),
            ("Today's date", "{date:long}"),
            ("Meeting notes", "Meeting notes, {date:long}\n\nWho was there: {cursor}\nDecided:\nNext steps:\n"),
        };

        private readonly Object gate = new Object();
        private List<Snippet> shared = new List<Snippet>();

        /// <summary>Raised when the list may have changed, so that an open folder shows it.</summary>
        public event Action Changed;

        public static String Folder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Text Snippets");

        public List<Snippet> All()
        {
            var all = this.OwnSnippets();
            lock (this.gate) { all.AddRange(this.shared); }
            return all;
        }

        public Snippet Find(String id) => String.IsNullOrEmpty(id) ? null : this.All().FirstOrDefault(s => s.Id == id);

        /// <summary>Replaces what came from the connected library.</summary>
        public void Share(IEnumerable<Snippet> snippets)
        {
            lock (this.gate) { this.shared = snippets.Select(s => new Snippet { Id = Shared + s.Id, Name = s.Name, Text = s.Text }).ToList(); }
            this.Changed?.Invoke();
        }

        private List<Snippet> OwnSnippets()
        {
            try
            {
                if (!Directory.Exists(Folder)) return Ready.Select(r => new Snippet { Id = Own + r.Name, Name = r.Name, Text = r.Text }).ToList();
                return new DirectoryInfo(Folder).EnumerateFiles("*.txt")
                    .Where(f => !f.Name.StartsWith('.') && f.Length > 0 && f.Length <= LongestText * 4L)
                    .OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(f => new { Name = Path.GetFileNameWithoutExtension(f.Name).Trim(), Text = Read(f.FullName) })
                    .Where(f => f.Text.Length > 0)
                    .Select(f => new Snippet { Id = Own + f.Name, Name = f.Name, Text = f.Text }).ToList();
            }
            catch (Exception problem) when (problem is IOException || problem is UnauthorizedAccessException)
            {
                PluginLog.Warning(problem, "the snippets folder could not be read");
                return new List<Snippet>();
            }
        }

        /// <summary>UTF-8, or UTF-16 when the file says so (Notepad writes both), with one kind of line break.</summary>
        private static String Read(String path)
        {
            try { return File.ReadAllText(path, Encoding.UTF8).Replace("\r\n", "\n").Replace('\r', '\n'); }
            catch (Exception problem) when (problem is IOException || problem is UnauthorizedAccessException) { return ""; }
        }

        /// <summary>Makes the folder, with the ready-made snippets as ordinary files, the first time it is needed.</summary>
        public String MakeFolder()
        {
            if (Directory.Exists(Folder)) return Folder;
            Directory.CreateDirectory(Folder);
            foreach (var (name, text) in Ready) File.WriteAllText(Path.Combine(Folder, name + ".txt"), ForThisSystem(text), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(Folder, "How this folder works.md"), ForThisSystem(
                "Every .txt file in this folder is a snippet for your Logitech keys.\n\n" +
                "The file's name is the snippet's name, and what is in the file is the text that goes in.\n" +
                "Add a file, change one or delete one: your keys use what is here the next time you press them.\n\n" +
                "Words that are filled in when the text goes in:\n\n" +
                "{date}  {date:long}  {time}  {datetime}  {day}  today's date, the time or the day\n" +
                "{date +1w}  a week from today (also d for days, M for months)\n" +
                "{clipboard}  what you copied last\n" +
                "{cursor}  where the cursor ends up\n"), new UTF8Encoding(false));
            this.Changed?.Invoke();
            return Folder;
        }

        /// <summary>Saves a text as a new snippet, named after its first words, and gives that name back.</summary>
        public String Save(String text)
        {
            this.MakeFolder();
            var name = NameFor(text);
            var free = name;
            for (var n = 2; File.Exists(Path.Combine(Folder, free + ".txt")); n++) free = $"{name} {n}";
            File.WriteAllText(Path.Combine(Folder, free + ".txt"), ForThisSystem(text.Replace("\r\n", "\n")), new UTF8Encoding(false));
            this.Changed?.Invoke();
            return free;
        }

        private static readonly HashSet<Char> NotInAName = new HashSet<Char>("\\/:*?\"<>|".Concat(Path.GetInvalidFileNameChars()));

        /// <summary>The first words of a text, as a file name every system takes.</summary>
        internal static String NameFor(String text)
        {
            var words = new String(text.Select(c => NotInAName.Contains(c) || Char.IsControl(c) || Char.IsWhiteSpace(c) ? ' ' : c).ToArray())
                .Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var name = "";
            foreach (var word in words)
            {
                if (name.Length > 0 && name.Length + 1 + word.Length > 32) break;
                name = name.Length == 0 ? word : name + " " + word;
            }
            var elements = new System.Globalization.StringInfo(name);
            if (elements.LengthInTextElements > 32) name = elements.SubstringByTextElements(0, 32);
            name = name.Trim(' ', '.', ',', ';', '-');
            return name.Length > 0 ? name : "Snippet";
        }

        private static String ForThisSystem(String text) => OperatingSystem.IsWindows() ? text.Replace("\n", "\r\n") : text;
    }
}
