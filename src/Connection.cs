namespace Loupedeck.TextSnippetsPlugin
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Net;
    using System.Net.Http;
    using System.Net.Http.Headers;
    using System.Text;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// A Slashtype library on the keys, only for a person who connects one: the plugin sends nothing anywhere until
    /// they press Connect Slashtype. That shows a code, opens slashtype.co, where they sign in and type the code, and
    /// brings back a key of this plugin's own, which can read the library and add to it, never change or delete. The
    /// person can turn that key off on their Slashtype account, and Disconnect Slashtype forgets it here.
    /// </summary>
    internal sealed class Connection
    {
        private const String Site = "https://slashtype.co", KeySetting = "SlashtypeKey";
        private static readonly TimeSpan BetweenReads = TimeSpan.FromMinutes(1);

        private readonly TextSnippetsPlugin plugin;
        private readonly HttpClient http;
        private CancellationTokenSource closing = new CancellationTokenSource();
        private CancellationTokenSource pairing;
        private DateTime lastRead = DateTime.MinValue;

        /// <summary>The code to type on the page, while one is waiting.</summary>
        public String Code { get; private set; }

        /// <summary>Raised when the state shown on the Connect key changed.</summary>
        public event Action Changed;

        public Connection(TextSnippetsPlugin plugin)
        {
            this.plugin = plugin;
            this.http = new HttpClient { BaseAddress = new Uri(Site), Timeout = TimeSpan.FromSeconds(20) };
            this.http.DefaultRequestHeaders.UserAgent.ParseAdd("SlashtypeLogitech/1.0");
            var language = CultureInfo.CurrentUICulture.Name;
            if (language.Length > 0) this.http.DefaultRequestHeaders.AcceptLanguage.TryParseAdd(language);
        }

        private String Key => this.plugin.TryGetPluginSetting(KeySetting, out var key) && !String.IsNullOrEmpty(key) ? key : null;

        public Boolean Connected => this.Key != null;

        public void Start()
        {
            if (this.closing.IsCancellationRequested) this.closing = new CancellationTokenSource(); // switched off and on again
            if (this.Connected) this.Refresh(true);
        }

        /// <summary>Reads the library again, at most once a minute unless asked for by hand.</summary>
        public void Refresh(Boolean now = false)
        {
            if (!this.Connected || (!now && DateTime.UtcNow - this.lastRead < BetweenReads)) return;
            this.lastRead = DateTime.UtcNow;
            this.InBackground(this.Read);
        }

        private void InBackground(Func<CancellationToken, Task> work, CancellationToken? until = null) => Task.Run(async () =>
        {
            try { await work(until ?? this.closing.Token); }
            catch (OperationCanceledException) { }
            catch (Exception problem) when (problem is HttpRequestException || problem is JsonException || problem is KeyNotFoundException || problem is InvalidOperationException)
            {
                PluginLog.Warning(problem, "slashtype.co did not answer as expected");
            }
        });

        private HttpRequestMessage Ask(HttpMethod method, String path, HttpContent body = null)
        {
            var request = new HttpRequestMessage(method, path) { Content = body };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", this.Key);
            return request;
        }

        private async Task Read(CancellationToken until)
        {
            using var answer = await this.http.SendAsync(this.Ask(HttpMethod.Get, "/api/v1/snippets"), until);
            if (answer.StatusCode == HttpStatusCode.Unauthorized) { this.Forget("Your Slashtype library is no longer connected. Press Connect Slashtype to connect it again."); return; }
            answer.EnsureSuccessStatusCode();
            using var body = JsonDocument.Parse(await answer.Content.ReadAsStringAsync(until));
            this.plugin.Library.Share(body.RootElement.GetProperty("snippets").EnumerateArray().Select(s =>
            {
                var keyword = s.GetProperty("keyword").GetString();
                var name = s.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : "";
                return new Snippet { Id = keyword, Name = name.Length > 0 ? name : keyword, Text = s.GetProperty("text").GetString() };
            }).ToList());
            this.Changed?.Invoke();
        }

        /// <summary>Shows a code, opens the page to type it on, and waits for the person, twenty minutes at most.</summary>
        public void Connect()
        {
            this.pairing?.Cancel();
            var mine = this.pairing = CancellationTokenSource.CreateLinkedTokenSource(this.closing.Token);
            mine.CancelAfter(TimeSpan.FromMinutes(20));
            this.InBackground(async until =>
            {
                try
                {
                    String secret, page;
                    var form = new FormUrlEncodedContent(new Dictionary<String, String> { ["app"] = "logitech", ["from"] = "logitech" });
                    using (var answer = await this.http.PostAsync("/api/apps/pair", form, until))
                    {
                        if (!answer.IsSuccessStatusCode) { this.Say(PluginStatus.Warning, "slashtype.co could not start a connection just now. Please try again in a few minutes."); return; }
                        using var body = JsonDocument.Parse(await answer.Content.ReadAsStringAsync(until));
                        this.Code = body.RootElement.GetProperty("code").GetString();
                        secret = body.RootElement.GetProperty("secret").GetString();
                        page = body.RootElement.GetProperty("url").GetString();
                    }
                    if (!page.StartsWith(Site + "/", StringComparison.Ordinal)) return;
                    this.Say(PluginStatus.Warning, $"Your code is {this.Code}. Sign in on the page that opened and type this code there.", page, "Open the page");
                    TextSnippetsPlugin.Open(page);
                    await this.WaitForKey(secret, until);
                }
                finally { if (this.pairing == mine) { this.Code = null; this.Changed?.Invoke(); } }
            }, mine.Token);
        }

        private async Task WaitForKey(String secret, CancellationToken until)
        {
            while (true)
            {
                await Task.Delay(3000, until);
                using var answer = await this.http.PostAsync("/api/apps/pair/poll", new FormUrlEncodedContent(new Dictionary<String, String> { ["secret"] = secret }), until);
                if ((Int32)answer.StatusCode >= 500 || answer.StatusCode == HttpStatusCode.TooManyRequests) continue;
                using var body = JsonDocument.Parse(await answer.Content.ReadAsStringAsync(until));
                var state = body.RootElement.GetProperty("state").GetString();
                if (state == "waiting") continue;
                if (state != "ready") { this.Say(PluginStatus.Warning, "The code has expired. Press Connect Slashtype for a new one."); return; }
                this.plugin.SetPluginSetting(KeySetting, body.RootElement.GetProperty("key").GetString(), false);
                this.Say(PluginStatus.Normal, "Your Slashtype library is connected.");
                this.lastRead = DateTime.UtcNow;
                await this.Read(until);
                return;
            }
        }

        /// <summary>Adds a snippet to the connected library. False when it did not get in; the text is then kept here.</summary>
        public Boolean Add(String name, String text)
        {
            if (!this.Connected) return false;
            try
            {
                var word = new String(name.ToLowerInvariant().TakeWhile(c => c != ' ').Where(Char.IsLetterOrDigit).ToArray());
                for (var n = 1; n < 6; n++)
                {
                    var keyword = "/" + (word.Length > 0 ? word : "snippet") + (n == 1 ? "" : n.ToString(CultureInfo.InvariantCulture));
                    var body = new StringContent(JsonSerializer.Serialize(new { keyword, name, text }), Encoding.UTF8, "application/json");
                    using var answer = this.http.Send(this.Ask(HttpMethod.Post, "/api/v1/snippets", body), this.closing.Token);
                    if (answer.StatusCode == HttpStatusCode.Conflict) continue; // the keyword is taken: the next one
                    if (answer.IsSuccessStatusCode) this.Refresh(true);
                    return answer.IsSuccessStatusCode;
                }
            }
            catch (Exception problem) when (problem is HttpRequestException || problem is OperationCanceledException) { PluginLog.Warning(problem, "could not add to the library"); }
            return false;
        }

        public void Disconnect()
        {
            this.pairing?.Cancel();
            this.Forget(null);
        }

        private void Forget(String why)
        {
            this.plugin.DeletePluginSetting(KeySetting);
            this.plugin.Library.Share(Enumerable.Empty<Snippet>());
            this.Say(why == null ? PluginStatus.Normal : PluginStatus.Warning, why ?? "");
        }

        private void Say(PluginStatus status, String message, String page = null, String title = null)
        {
            if (page == null) this.plugin.OnPluginStatusChanged(status, message);
            else this.plugin.OnPluginStatusChanged(status, message, page, title);
            this.Changed?.Invoke();
        }

        public void Stop() => this.closing.Cancel();
    }
}
