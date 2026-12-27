#if TEST_DOOR
namespace Loupedeck.TextSnippetsPlugin
{
    using System;
    using System.IO;
    using System.Linq;
    using System.Threading;

    /// <summary>
    /// Only in the copy the tests build (-p:TestDoor=true): a file stands in for the key a tester has no hardware for.
    /// Each command file dropped into ~/text-snippets-test/ is run as that action would run it, inside Logitech's own service.
    /// </summary>
    internal static class TestDoor
    {
        /// <summary>Which of this plugin's actions Logitech's service took in: one that fails while it loads is left out without a word.</summary>
        private static System.Collections.Generic.IEnumerable<String> Registered(TextSnippetsPlugin plugin)
        {
            var there = plugin.EnumerateActions().Select(a => a.Name)
                .Concat(plugin.DynamicCommands.GetActions().Select(a => a.GetType().Name))
                .Concat(plugin.ActionEditorCommands.GetActions().Select(a => a.GetType().Name)).ToList();
            PluginLog.Info("actions: " + String.Join(" ", there));
            return new[] { nameof(ConnectSlashtype), nameof(DisconnectSlashtype), nameof(InsertSnippet), nameof(InsertText), nameof(OpenSnippets), nameof(SaveSelection), nameof(SnippetsFolder) }
                .Where(ours => there.Any(name => name.Contains(ours)));
        }

        public static void Open(TextSnippetsPlugin plugin)
        {
            var folder = Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "text-snippets-test")).FullName;
            File.WriteAllLines(Path.Combine(folder, "actions.log"), Registered(plugin));
            File.WriteAllText(Path.Combine(folder, "loaded.log"), DateTime.UtcNow.ToString("O"));
            new Thread(() =>
            {
                while (true)
                {
                    Thread.Sleep(100);
                    foreach (var file in Directory.GetFiles(folder, "*.press"))
                    {
                        String said;
                        try { said = File.ReadAllText(file); File.Delete(file); } catch (IOException) { continue; }
                        var kind = said.Split('|')[0]; var rest = said.Substring(kind.Length).TrimStart('|').TrimEnd('\r', '\n');
                        if (kind == "text") plugin.Typer.Insert(InsertText.Written(rest));
                        if (kind == "snippet") plugin.Typer.Insert(plugin.Library.Find("own:" + rest)?.Text ?? "NOT FOUND");
                        if (kind == "save") plugin.Typer.ReadSelection(text => File.WriteAllText(Path.Combine(folder, "saved.log"), String.IsNullOrWhiteSpace(text) ? "(nothing)" : plugin.Library.Save(text)));
                        if (kind == "folder") plugin.Library.MakeFolder();
                        File.AppendAllText(Path.Combine(folder, "done.log"), kind + "\n");
                    }
                }
            }) { IsBackground = true }.Start();
        }
    }
}
#endif
