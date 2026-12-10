using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using System.Threading;
using System.Windows.Forms;
using System.Xml.Linq;
using Microsoft.Win32;

internal sealed class Commands
{
    internal readonly Dictionary<string, string> Main = Map(), Sites = Map(), Contacts = Map();
    internal readonly Dictionary<string, Action> Actions = new Dictionary<string, Action>();
    internal static Dictionary<string, string> Map() { return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); }
    static void Launch(string file, string arg = "") {
        Process.Start(new ProcessStartInfo(file, arg) { UseShellExecute = true });
    }
    internal static string ChromePath() {
        foreach (RegistryHive hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
            foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                using (var root = RegistryKey.OpenBaseKey(hive, view))
                using (var key = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe")) {
                    var path = key == null ? null : key.GetValue(null) as string;
                    if (File.Exists(path)) return path;
                }
        foreach (var root in new[] { Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }) {
            var path = Path.Combine(Environment.GetFolderPath(root), @"Google\Chrome\Application\chrome.exe");
            if (File.Exists(path)) return path;
        }
        throw new InvalidOperationException("Install Google Chrome to use browser commands.");
    }
    void Register(string phrase, Action action) { Main.Add(phrase, phrase); Actions.Add(phrase, action); }
    void Alias(string spoken, string action) {
        if (!Main.ContainsKey(spoken)) Main.Add(spoken, action);
    }
    internal Commands(XElement cfg) {
        Register("open Chrome", () => Launch(ChromePath()));
        Register("open WhatsApp", () => Launch("whatsapp://"));
        Register("open calculator", () => Launch("calc.exe"));
        Register("open notepad", () => Launch("notepad.exe"));
        Register("open downloads", () => Launch("explorer.exe", "shell:Downloads"));
        Register("open settings", () => Launch("ms-settings:"));
        Main.Add("open that website on Chrome", "@site");
        Main.Add("open a website", "@site");
        Main.Add("open a chat on WhatsApp", "@chat");
        Main.Add("open that specific chat on WhatsApp", "@chat");
        if (cfg.Name != "jarvis" || cfg.Element("sites") == null || cfg.Element("contacts") == null)
            throw new FormatException("Expected jarvis, sites and contacts elements.");
        foreach (var e in cfg.Element("sites").Elements("site")) {
            string name = Name(e);
            Uri uri;
            if (!Uri.TryCreate((string)e.Attribute("url"), UriKind.Absolute, out uri) ||
                !(uri.Scheme == "https" || uri.Scheme == "http") || uri.Host.Length == 0)
                throw new FormatException("Invalid website URL for " + name);
            string phrase = "open " + name + " on Chrome";
            Register(phrase, () => Launch(ChromePath(), "\"" + uri.AbsoluteUri + "\""));
            Sites.Add(name, phrase);
        }
        foreach (var e in cfg.Element("contacts").Elements("contact")) {
            string name = Name(e), number = (string)e.Attribute("number") ?? "";
            if (!System.Text.RegularExpressions.Regex.IsMatch(number, @"\A[1-9][0-9]{4,14}\z"))
                throw new FormatException("Invalid international phone number for " + name);
            string phrase = "open " + name + " on WhatsApp";
            Register(phrase, () => Launch("whatsapp://send?phone=" + number));
            Contacts.Add(name, phrase);
        }
        foreach (var site in Sites) {
            Alias("open " + site.Key, site.Value);
            Alias("go to " + site.Key, site.Value);
            Alias("open " + site.Key + " in Chrome", site.Value);
        }
        foreach (var contact in Contacts) {
            Alias("open chat with " + contact.Key, contact.Value);
            Alias("open WhatsApp chat with " + contact.Key, contact.Value);
        }
        Alias("open Google Chrome", "open Chrome");
        foreach (var pair in Main.ToArray()) {
            if (!pair.Key.StartsWith("open ", StringComparison.OrdinalIgnoreCase)) continue;
            string target = pair.Key.Substring(5);
            Alias("launch " + target, pair.Value);
            Alias("start " + target, pair.Value);
        }
    }
    static string Name(XElement e) {
        string name = ((string)e.Attribute("name") ?? "").Trim();
        if (name.Length == 0 || name.Equals("cancel", StringComparison.OrdinalIgnoreCase))
            throw new FormatException("Choose a spoken name other than cancel.");
        return name;
    }
}

internal sealed class Assistant : ApplicationContext
{
    readonly Commands cmds;
    readonly SpeechRecognitionEngine mic;
    readonly SpeechSynthesizer voice = new SpeechSynthesizer();
    readonly NotifyIcon tray = new NotifyIcon();
    readonly Control ui = new Control();
    readonly System.Windows.Forms.Timer timeout = new System.Windows.Forms.Timer { Interval = 12000 };
    readonly Dictionary<Dictionary<string,string>, Grammar> replies = new Dictionary<Dictionary<string,string>, Grammar>();
    Grammar idle, active;
    Dictionary<string,string> answers;
    bool busy, paused, stopping;
    static Grammar Build(IEnumerable<string> phrases, RecognizerInfo info) {
        var b = new GrammarBuilder { Culture = info.Culture };
        b.Append(new Choices(phrases.Distinct(StringComparer.OrdinalIgnoreCase).ToArray()));
        return new Grammar(b);
    }
    internal Assistant(Commands commands, string config) {
        cmds = commands;
        var info = SpeechRecognitionEngine.InstalledRecognizers()
            .Where(r => r.Culture.TwoLetterISOLanguageName == "en")
            .OrderByDescending(r => r.Culture.Equals(System.Globalization.CultureInfo.CurrentUICulture)).FirstOrDefault();
        if (info == null) throw new InvalidOperationException("Install an English speech recognition language in Windows Settings.");
        mic = new SpeechRecognitionEngine(info);
        mic.EndSilenceTimeout = TimeSpan.FromMilliseconds(180);
        mic.EndSilenceTimeoutAmbiguous = TimeSpan.FromMilliseconds(500);
        var wake = new GrammarBuilder { Culture = info.Culture };
        wake.Append(new Choices("Jarvis", "hey Jarvis"));
        var request = new GrammarBuilder { Culture = info.Culture };
        request.Append(new Choices("please", "can you"), 0, 1);
        request.Append(new Choices(cmds.Main.Keys.ToArray()));
        wake.Append(request, 0, 1);
        idle = new Grammar(wake);
        mic.LoadGrammar(idle);
        foreach (var choices in new[] { cmds.Main, cmds.Sites, cmds.Contacts }) {
            if (choices.Count == 0) continue;
            var grammar = Build(choices.Keys.Concat(new[] { "cancel" }), info);
            grammar.Enabled = false;
            mic.LoadGrammar(grammar);
            replies.Add(choices, grammar);
        }
        var handle = ui.Handle;
        mic.SpeechRecognized += (s,e) => {
            var r = e.Result;
            ui.BeginInvoke((Action)(() => Hear(r)));
        };
        timeout.Tick += (s,e) => Reset();
        var menu = new ContextMenuStrip();
        var pause = menu.Items.Add("Pause listening");
        pause.Click += (s,e) => {
            paused = !paused;
            if (paused && !stopping) { Reset(); stopping = true; mic.RecognizeAsyncCancel(); }
            else if (!paused && !stopping) mic.RecognizeAsync(RecognizeMode.Multiple);
            pause.Text = paused ? "Resume listening" : "Pause listening";
            tray.Text = paused ? "Jarvis - paused" : "Jarvis - listening";
        };
        mic.RecognizeCompleted += (s,e) => ui.BeginInvoke((Action)(() => {
            stopping = false;
            if (!paused && !exiting && e.Cancelled) mic.RecognizeAsync(RecognizeMode.Multiple);
        }));
        menu.Items.Add("Edit sites and contacts", null, (s,e) => Process.Start("notepad.exe", "\"" + config + "\""));
        menu.Items.Add("Exit", null, (s,e) => ExitThread());
        tray.Icon = SystemIcons.Application; tray.ContextMenuStrip = menu;
        mic.SetInputToDefaultAudioDevice();
        mic.RecognizeAsync(RecognizeMode.Multiple);
        tray.Text = "Jarvis - listening"; tray.Visible = true;
    }
    bool exiting;
    void Reset() {
        timeout.Stop(); answers = null;
        if (active != null) { active.Enabled = false; active = null; }
        idle.Enabled = true;
    }
    void Ask(Dictionary<string,string> choices, string prompt) {
        Reset();
        if (choices.Count == 0) { Say("Add a name in the configuration and restart Jarvis."); return; }
        // Finish audible questions before accepting contact or site aliases from the microphone.
        if (prompt != null) Say(prompt);
        active = replies[choices];
        active.Enabled = true; answers = choices; idle.Enabled = false;
        timeout.Start();
        if (prompt == null) System.Media.SystemSounds.Asterisk.Play();
    }
    void Say(string msg) {
        tray.ShowBalloonTip(2500, "Jarvis", msg, ToolTipIcon.Info);
        voice.Speak(msg);
    }
    void Hear(RecognitionResult r) {
        if (exiting || paused || busy || r.Confidence < 0.58 || r.Grammar != (active ?? idle)) return;
        busy = true;
        try {
            string phrase = r.Text, action;
            if (answers != null) {
                var current = answers; Reset();
                if (!current.TryGetValue(phrase, out action)) return;
            } else {
                if (phrase.StartsWith("hey ", StringComparison.OrdinalIgnoreCase)) phrase = phrase.Substring(4);
                if (phrase.Equals("Jarvis", StringComparison.OrdinalIgnoreCase)) { Ask(cmds.Main, null); return; }
                if (!phrase.StartsWith("Jarvis ", StringComparison.OrdinalIgnoreCase)) return;
                phrase = phrase.Substring(7);
                if (phrase.StartsWith("please ", StringComparison.OrdinalIgnoreCase)) phrase = phrase.Substring(7);
                else if (phrase.StartsWith("can you ", StringComparison.OrdinalIgnoreCase)) phrase = phrase.Substring(8);
                if (!cmds.Main.TryGetValue(phrase, out action)) return;
            }
            if (action == "@site") Ask(cmds.Sites, "Which website?");
            else if (action == "@chat") Ask(cmds.Contacts, "Which contact?");
            else cmds.Actions[action]();
        } catch (Exception ex) { tray.ShowBalloonTip(5000, "Jarvis", ex.Message, ToolTipIcon.Warning); }
        finally { busy = false; }
    }
    protected override void ExitThreadCore() {
        exiting = true; timeout.Dispose(); mic.Dispose(); voice.Dispose(); tray.Visible = false; tray.Dispose(); ui.Dispose();
        base.ExitThreadCore();
    }
}

internal static class Program
{
    [STAThread] static int Main(string[] args) {
        string cfg = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.xml");
        bool check = args.Contains("--check");
        try {
            var commands = new Commands(XElement.Load(cfg));
            if (check) return commands.Main.Count > 0 ? 0 : 1;
            bool first;
            using (var mutex = new Mutex(true, @"Local\JarvisWindowsAssistant", out first)) {
                if (!first) return 0;
                Application.EnableVisualStyles();
                Application.Run(new Assistant(commands, cfg));
            }
            return 0;
        } catch (Exception ex) {
            if (!check) MessageBox.Show(ex.Message, "Jarvis startup", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
