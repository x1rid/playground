using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Management.Automation;
using System.Management.Automation.Host;
using System.Management.Automation.Runspaces;
using System.Security;
using System.Text;
using System.Threading;

// One authenticated, persistent Windows PowerShell runspace for the portal's
// interactive console. The runspace lives in Portal.exe and is stopped on
// logout, explicit Stop, portal shutdown, or when its browser stops polling.
internal static class PowerShellConsole
{
    sealed class OutputRecord
    {
        public long Id;
        public string Kind;
        public string Text;
        public string Color;
    }

    sealed class Session
    {
        public readonly object Gate = new object();
        public readonly object PipelineGate = new object();
        public readonly Queue<string> Commands = new Queue<string>();
        public readonly List<OutputRecord> Records = new List<OutputRecord>();
        public readonly string Owner;
        public Runspace Runspace;
        public ConsoleHost Host;
        public PowerShell Active;
        public Thread Worker;
        public string Prompt = "PS C:\\ADMIN> ";
        public string WaitingKind = "";
        public string WaitingPrompt = "";
        public string InputValue = "";
        public bool InputReady;
        public bool Busy;
        public bool Stopping;
        public bool ExitRequested;
        public int ExitCode;
        public long NextId = 1;
        public long LastTouch = DateTime.UtcNow.Ticks;
        public int StoredChars;

        public Session(string owner) { Owner = owner ?? ""; }

        public void Append(string kind, string value, string color)
        {
            if (value == null) return;
            lock (Gate)
            {
                Records.Add(new OutputRecord { Id = NextId++, Kind = kind ?? "out", Text = value, Color = color ?? "" });
                StoredChars += value.Length;
                while (StoredChars > 524288 && Records.Count > 1)
                {
                    StoredChars -= Records[0].Text.Length;
                    Records.RemoveAt(0);
                }
                LastTouch = DateTime.UtcNow.Ticks;
            }
        }

        public string ReadInput(string prompt, string kind)
        {
            lock (Gate)
            {
                if (Stopping) return "";
                WaitingKind = kind;
                WaitingPrompt = prompt ?? "";
                InputReady = false;
                Monitor.PulseAll(Gate);
                while (!InputReady && !Stopping) Monitor.Wait(Gate);
                string value = InputValue;
                InputValue = "";
                WaitingKind = "";
                WaitingPrompt = "";
                InputReady = false;
                LastTouch = DateTime.UtcNow.Ticks;
                return value;
            }
        }
    }

    static readonly object GlobalGate = new object();
    static readonly Dictionary<string, Session> sessions = new Dictionary<string, Session>(StringComparer.Ordinal);
    const string Welcome = "Windows PowerShell\r\nCopyright (C) Microsoft Corporation. All rights reserved.\r\n\r\n";

    public static string Start(string owner)
    {
        string key = owner ?? "";
        lock (GlobalGate)
        {
            Session existing;
            if (sessions.TryGetValue(key, out existing))
            {
                lock (existing.Gate)
                {
                    existing.LastTouch = DateTime.UtcNow.Ticks;
                    return StatusJson(existing, true);
                }
            }

            Session s = new Session(key);
            s.Host = new ConsoleHost(s);
            try
            {
                s.Runspace = RunspaceFactory.CreateRunspace(s.Host);
                s.Runspace.ThreadOptions = PSThreadOptions.ReuseThread;
                s.Runspace.Open();
                try { s.Prompt = "PS " + s.Runspace.SessionStateProxy.Path.CurrentLocation.Path + "> "; } catch { }
                s.Append("system", Welcome, "");
                s.Worker = new Thread(delegate() { WorkerLoop(s); });
                s.Worker.IsBackground = true;
                s.Worker.Name = "Playground PowerShell console " + key;
                s.Worker.Start();
                sessions[key] = s;
                Thread watcher = new Thread(delegate() { WatchSession(s); });
                watcher.IsBackground = true;
                watcher.Name = "Playground PowerShell console timeout " + key;
                watcher.Start();
                return StatusJson(s, true);
            }
            catch (Exception e)
            {
                try { if (s.Runspace != null) s.Runspace.Dispose(); } catch { }
                return "{\"ok\":false,\"error\":" + Json(e.Message) + "}";
            }
        }
    }

    public static string Send(string owner, string text, bool keyInput)
    {
        Session s = GetOwned(owner);
        if (s == null) return "{\"ok\":false,\"error\":\"console_not_started\"}";
        text = text ?? "";
        lock (s.Gate)
        {
            if (s.Stopping) return "{\"ok\":false,\"error\":\"console_stopped\"}";
            if (s.WaitingKind.Length > 0)
            {
                if (keyInput && s.WaitingKind != "key") return "{\"ok\":false,\"error\":\"console_waiting_for_text\"}";
                if (!keyInput && s.WaitingKind == "key") return "{\"ok\":false,\"error\":\"console_waiting_for_key\"}";
                if (s.WaitingKind == "secure") s.Append("input", "••••••••\r\n", "");
                else s.Append("input", text + "\r\n", "");
                s.InputValue = text;
                s.InputReady = true;
                s.LastTouch = DateTime.UtcNow.Ticks;
                Monitor.PulseAll(s.Gate);
                return "{\"ok\":true,\"accepted\":\"input\"}";
            }
            if (keyInput) return "{\"ok\":false,\"error\":\"console_not_waiting_for_key\"}";
            if (s.Commands.Count >= 24) return "{\"ok\":false,\"error\":\"command_queue_full\"}";
            s.Append("command", s.Prompt + text + "\r\n", "");
            s.Commands.Enqueue(text);
            s.Busy = true;
            s.LastTouch = DateTime.UtcNow.Ticks;
            Monitor.PulseAll(s.Gate);
            return "{\"ok\":true,\"accepted\":\"command\"}";
        }
    }

    public static string Poll(string owner, long since)
    {
        Session s = GetOwned(owner);
        if (s == null) return "{\"ok\":false,\"error\":\"console_not_started\"}";
        lock (s.Gate)
        {
            s.LastTouch = DateTime.UtcNow.Ticks;
            bool reset = s.Records.Count > 0 && since < s.Records[0].Id - 1;
            long cursor = reset && s.Records.Count > 0 ? s.Records[0].Id - 1 : since;
            var rows = new List<string>();
            foreach (OutputRecord r in s.Records)
            {
                if (r.Id <= cursor) continue;
                rows.Add("{\"id\":" + r.Id + ",\"kind\":" + Json(r.Kind) + ",\"color\":" + Json(r.Color) + ",\"text\":" + Json(r.Text) + "}");
            }
            return "{\"ok\":true,\"records\":[" + String.Join(",", rows.ToArray()) +
                "],\"next\":" + (s.NextId - 1) + ",\"reset\":" + (reset ? "true" : "false") +
                ",\"busy\":" + (s.Busy ? "true" : "false") + ",\"waiting\":" + Json(s.WaitingKind) +
                ",\"waitingPrompt\":" + Json(s.WaitingPrompt) + ",\"prompt\":" + Json(s.Prompt) + "}";
        }
    }

    public static string Interrupt(string owner)
    {
        Session s = GetOwned(owner);
        if (s == null) return "{\"ok\":false,\"error\":\"console_not_started\"}";
        PowerShell active;
        lock (s.Gate)
        {
            if (s.WaitingKind.Length > 0)
            {
                s.InputValue = "";
                s.InputReady = true;
                s.WaitingKind = "";
                s.WaitingPrompt = "";
                Monitor.PulseAll(s.Gate);
            }
            active = s.Active;
            s.Commands.Clear();
            s.LastTouch = DateTime.UtcNow.Ticks;
        }
        try { if (active != null) active.Stop(); } catch { }
        return "{\"ok\":true}";
    }

    public static string Complete(string owner, string line, int cursor)
    {
        Session s = GetOwned(owner);
        if (s == null) return "{\"ok\":false,\"error\":\"console_not_started\"}";
        lock (s.PipelineGate)
        {
            if (s.Stopping) return "{\"ok\":true,\"matches\":[],\"replacementIndex\":0,\"replacementLength\":0}";
            try
            {
                using (PowerShell ps = PowerShell.Create())
                {
                    ps.Runspace = s.Runspace;
                    Runspace.DefaultRunspace = s.Runspace;
                    CommandCompletion completion = CommandCompletion.CompleteInput(line ?? "", Math.Max(0, cursor), new Hashtable());
                    var matches = new List<string>();
                    foreach (CompletionResult item in completion.CompletionMatches) matches.Add(Json(item.CompletionText));
                    if (matches.Count == 0)
                    {
                        string cmd = (line ?? "").TrimStart();
                        if (cmd.Length > 0 && cmd.IndexOfAny(new[] { ' ', '\t', '|', ';' }) < 0)
                        {
                            using (PowerShell names = PowerShell.Create())
                            {
                                names.Runspace = s.Runspace;
                                names.AddCommand("Get-Command").AddParameter("Name", cmd + "*").AddParameter("ErrorAction", "SilentlyContinue");
                                foreach (PSObject item in names.Invoke())
                                    if (item != null && item.Properties["Name"] != null) matches.Add(Json(Convert.ToString(item.Properties["Name"].Value)));
                            }
                        }
                    }
                    s.LastTouch = DateTime.UtcNow.Ticks;
                    return "{\"ok\":true,\"matches\":[" + String.Join(",", matches.ToArray()) +
                        "],\"replacementIndex\":" + completion.ReplacementIndex + ",\"replacementLength\":" + completion.ReplacementLength + "}";
                }
            }
            catch (Exception e) { return "{\"ok\":false,\"error\":" + Json(e.ToString()) + ",\"matches\":[],\"replacementIndex\":0,\"replacementLength\":0}"; }
        }
    }

    public static string Stop(string owner)
    {
        Session s;
        string key = owner ?? "";
        lock (GlobalGate)
        {
            if (!sessions.TryGetValue(key, out s)) return "{\"ok\":true,\"stopped\":false}";
            sessions.Remove(key);
        }
        DisposeSession(s);
        return "{\"ok\":true,\"stopped\":true}";
    }

    public static void StopForOwner(string owner)
    {
        Session s;
        string key = owner ?? "";
        lock (GlobalGate)
        {
            if (!sessions.TryGetValue(key, out s)) return;
            sessions.Remove(key);
        }
        DisposeSession(s);
    }

    public static void StopAll()
    {
        List<Session> active;
        lock (GlobalGate)
        {
            active = new List<Session>(sessions.Values);
            sessions.Clear();
        }
        foreach (Session s in active) DisposeSession(s);
    }

    static Session GetOwned(string owner)
    {
        lock (GlobalGate)
        {
            Session s;
            return sessions.TryGetValue(owner ?? "", out s) ? s : null;
        }
    }

    static string StatusJson(Session s, bool started)
    {
        lock (s.Gate)
            return "{\"ok\":true,\"started\":" + (started ? "true" : "false") + ",\"prompt\":" + Json(s.Prompt) + "}";
    }

    static void WorkerLoop(Session s)
    {
        while (true)
        {
            string command;
            lock (s.Gate)
            {
                while (s.Commands.Count == 0 && !s.Stopping) Monitor.Wait(s.Gate);
                if (s.Stopping) return;
                command = s.Commands.Dequeue();
                s.Busy = true;
            }
            PowerShell ps = null;
            bool shouldExit = false;
            try
            {
                ps = PowerShell.Create();
                ps.Runspace = s.Runspace;
                lock (s.Gate) s.Active = ps;
                ps.AddScript(command).AddCommand("Out-Default");
                lock (s.PipelineGate) ps.Invoke();
                foreach (ErrorRecord er in ps.Streams.Error) s.Append("error", er.ToString() + "\r\n", "red");
                foreach (WarningRecord wr in ps.Streams.Warning) s.Append("warning", wr.Message + "\r\n", "yellow");
                foreach (VerboseRecord vr in ps.Streams.Verbose) s.Append("verbose", vr.Message + "\r\n", "cyan");
                foreach (DebugRecord dr in ps.Streams.Debug) s.Append("debug", dr.Message + "\r\n", "gray");
                foreach (ProgressRecord pr in ps.Streams.Progress)
                    s.Append("progress", pr.Activity + (String.IsNullOrEmpty(pr.StatusDescription) ? "" : ": " + pr.StatusDescription) + " (" + pr.PercentComplete + "%)\r\n", "cyan");
            }
            catch (PipelineStoppedException) { s.Append("system", "^C\r\n", "yellow"); }
            catch (Exception e) { s.Append("error", e.Message + "\r\n", "red"); }
            finally
            {
                try { if (ps != null) ps.Dispose(); } catch { }
                lock (s.Gate)
                {
                    s.Active = null;
                    try { s.Prompt = "PS " + s.Runspace.SessionStateProxy.Path.CurrentLocation.Path + "> "; } catch { }
                    shouldExit = s.ExitRequested || s.Stopping;
                    s.Busy = s.Commands.Count > 0;
                    s.LastTouch = DateTime.UtcNow.Ticks;
                }
                if (shouldExit)
                {
                    s.Append("system", "PowerShell session ended (exit " + s.ExitCode + ").\r\n", "yellow");
                    lock (s.Gate) { s.Stopping = true; Monitor.PulseAll(s.Gate); }
                    lock (GlobalGate) { Session mapped; if (sessions.TryGetValue(s.Owner, out mapped) && mapped == s) sessions.Remove(s.Owner); }
                    try { s.Runspace.Close(); } catch { }
                    try { s.Runspace.Dispose(); } catch { }
                }
            }
            if (shouldExit) return;
        }
    }

    static void DisposeSession(Session s)
    {
        PowerShell active;
        lock (s.Gate)
        {
            s.Stopping = true;
            s.InputReady = true;
            s.InputValue = "";
            s.Commands.Clear();
            active = s.Active;
            Monitor.PulseAll(s.Gate);
        }
        try { if (active != null) active.Stop(); } catch { }
        try { if (s.Runspace != null) s.Runspace.Close(); } catch { }
        try { if (s.Runspace != null) s.Runspace.Dispose(); } catch { }
    }

    static void WatchSession(Session s)
    {
        while (true)
        {
            Thread.Sleep(30000);
            bool expired;
            lock (GlobalGate)
            {
                Session mapped; if (!sessions.TryGetValue(s.Owner, out mapped) || mapped != s) return;
                lock (s.Gate)
                {
                    if (s.Stopping) return;
                    expired = DateTime.UtcNow.Ticks - s.LastTouch > TimeSpan.FromMinutes(5).Ticks;
                }
                if (!expired) continue;
                sessions.Remove(s.Owner);
            }
            s.Append("system", "Console closed after five minutes without a connected browser.\r\n", "yellow");
            DisposeSession(s);
            return;
        }
    }

    static string Json(string value)
    {
        if (value == null) return "null";
        var b = new StringBuilder(value.Length + 8);
        b.Append('"');
        foreach (char c in value)
        {
            switch (c)
            {
                case '"': b.Append("\\\""); break;
                case '\\': b.Append("\\\\"); break;
                case '\r': b.Append("\\r"); break;
                case '\n': b.Append("\\n"); break;
                case '\t': b.Append("\\t"); break;
                default: if (c < 32) b.Append("\\u").Append(((int)c).ToString("x4")); else b.Append(c); break;
            }
        }
        b.Append('"');
        return b.ToString();
    }

    sealed class ConsoleHost : PSHost
    {
        readonly Session session;
        readonly ConsoleUi ui;
        readonly Guid id = Guid.NewGuid();
        public ConsoleHost(Session s) { session = s; ui = new ConsoleUi(s); }
        public override Guid InstanceId { get { return id; } }
        public override string Name { get { return "Windows PowerShell"; } }
        public override Version Version { get { return new Version(5, 1); } }
        public override PSHostUserInterface UI { get { return ui; } }
        public override CultureInfo CurrentCulture { get { return CultureInfo.CurrentCulture; } }
        public override CultureInfo CurrentUICulture { get { return CultureInfo.CurrentUICulture; } }
        public override void SetShouldExit(int code) { lock (session.Gate) { session.ExitRequested = true; session.ExitCode = code; } }
        public override void EnterNestedPrompt() { throw new NotSupportedException("Nested prompts are not available in the browser console."); }
        public override void ExitNestedPrompt() { }
        public override void NotifyBeginApplication() { }
        public override void NotifyEndApplication() { }
    }

    sealed class ConsoleUi : PSHostUserInterface
    {
        readonly Session session;
        readonly ConsoleRawUi raw;
        public ConsoleUi(Session s) { session = s; raw = new ConsoleRawUi(s); }
        public override PSHostRawUserInterface RawUI { get { return raw; } }
        public override string ReadLine() { return session.ReadInput("", "text"); }
        public override SecureString ReadLineAsSecureString()
        {
            string text = session.ReadInput("", "secure");
            var value = new SecureString();
            foreach (char c in text) value.AppendChar(c);
            value.MakeReadOnly();
            return value;
        }
        public override void Write(string value) { session.Append("out", value, ""); }
        public override void Write(ConsoleColor foregroundColor, ConsoleColor backgroundColor, string value)
        { session.Append("out", value, ColorName(foregroundColor)); }
        public override void WriteLine(string value) { session.Append("out", (value ?? "") + "\r\n", ""); }
        public override void WriteErrorLine(string value) { session.Append("error", (value ?? "") + "\r\n", "red"); }
        public override void WriteDebugLine(string message) { session.Append("debug", "DEBUG: " + message + "\r\n", "gray"); }
        public override void WriteVerboseLine(string message) { session.Append("verbose", "VERBOSE: " + message + "\r\n", "cyan"); }
        public override void WriteWarningLine(string message) { session.Append("warning", "WARNING: " + message + "\r\n", "yellow"); }
        public override void WriteProgress(long sourceId, ProgressRecord record)
        {
            if (record == null) return;
            string line = record.Activity + (String.IsNullOrEmpty(record.StatusDescription) ? "" : " — " + record.StatusDescription);
            if (record.PercentComplete >= 0) line += " " + record.PercentComplete + "%";
            session.Append("progress", line + "\r\n", "cyan");
        }
        public override Dictionary<string, PSObject> Prompt(string caption, string message, Collection<FieldDescription> descriptions)
        {
            WriteLine(caption);
            WriteLine(message);
            var result = new Dictionary<string, PSObject>(StringComparer.OrdinalIgnoreCase);
            if (descriptions == null) return result;
            foreach (FieldDescription field in descriptions)
            {
                string rawValue = session.ReadInput(field.Name + ": ", "text");
                object value = rawValue;
                try
                {
                    if (field.ParameterTypeName == "System.Int32") value = Int32.Parse(rawValue, CultureInfo.CurrentCulture);
                    else if (field.ParameterTypeName == "System.Boolean") value = Boolean.Parse(rawValue);
                    else if (field.ParameterTypeName == "System.Double") value = Double.Parse(rawValue, CultureInfo.CurrentCulture);
                }
                catch { }
                result[field.Name] = PSObject.AsPSObject(value);
            }
            return result;
        }
        public override PSCredential PromptForCredential(string caption, string message, string userName, string targetName)
        { return PromptForCredential(caption, message, userName, targetName, PSCredentialTypes.Default, PSCredentialUIOptions.Default); }
        public override PSCredential PromptForCredential(string caption, string message, string userName, string targetName, PSCredentialTypes allowedTypes, PSCredentialUIOptions options)
        {
            WriteLine(caption);
            WriteLine(message);
            string user = String.IsNullOrEmpty(userName) ? session.ReadInput("User name: ", "text") : userName;
            SecureString pass = ReadLineAsSecureString();
            return new PSCredential(user, pass);
        }
        public override int PromptForChoice(string caption, string message, Collection<ChoiceDescription> choices, int defaultChoice)
        {
            WriteLine(caption);
            WriteLine(message);
            if (choices == null || choices.Count == 0) return defaultChoice;
            for (int i = 0; i < choices.Count; i++) WriteLine("[" + i + "] " + choices[i].Label + " " + choices[i].HelpMessage);
            string answer = session.ReadInput("Choice (default " + defaultChoice + "): ", "text");
            int picked;
            return Int32.TryParse(answer, out picked) && picked >= 0 && picked < choices.Count ? picked : defaultChoice;
        }
        static string ColorName(ConsoleColor c)
        {
            switch (c)
            {
                case ConsoleColor.Red: case ConsoleColor.DarkRed: return "red";
                case ConsoleColor.Yellow: case ConsoleColor.DarkYellow: return "yellow";
                case ConsoleColor.Green: case ConsoleColor.DarkGreen: return "green";
                case ConsoleColor.Cyan: case ConsoleColor.DarkCyan: return "cyan";
                case ConsoleColor.Blue: case ConsoleColor.DarkBlue: return "blue";
                case ConsoleColor.Magenta: case ConsoleColor.DarkMagenta: return "magenta";
                case ConsoleColor.Gray: case ConsoleColor.DarkGray: return "gray";
                default: return "";
            }
        }
    }

    sealed class ConsoleRawUi : PSHostRawUserInterface
    {
        readonly Session session;
        ConsoleColor foreground = ConsoleColor.Gray, background = ConsoleColor.Black;
        string title = "Windows PowerShell";
        public ConsoleRawUi(Session s) { session = s; }
        public override ConsoleColor ForegroundColor { get { return foreground; } set { foreground = value; } }
        public override ConsoleColor BackgroundColor { get { return background; } set { background = value; } }
        public override Coordinates CursorPosition { get { return new Coordinates(0, 0); } set { } }
        public override Coordinates WindowPosition { get { return new Coordinates(0, 0); } set { } }
        public override int CursorSize { get { return 25; } set { } }
        public override Size BufferSize { get { return new Size(120, 300); } set { } }
        public override Size WindowSize { get { return new Size(120, 40); } set { } }
        public override Size MaxWindowSize { get { return new Size(160, 60); } }
        public override Size MaxPhysicalWindowSize { get { return new Size(160, 60); } }
        public override bool KeyAvailable { get { return false; } }
        public override string WindowTitle { get { return title; } set { title = value ?? "Windows PowerShell"; } }
        public override KeyInfo ReadKey(ReadKeyOptions options)
        {
            string text = session.ReadInput("", "key");
            char ch = text.Length > 0 ? text[0] : '\0';
            return new KeyInfo(ch, ch, 0, true);
        }
        public override void FlushInputBuffer() { }
        public override void SetBufferContents(Coordinates origin, BufferCell[,] contents) { session.Append("clear", "", ""); }
        public override void SetBufferContents(Rectangle rectangle, BufferCell fill) { session.Append("clear", "", ""); }
        public override BufferCell[,] GetBufferContents(Rectangle rectangle) { return new BufferCell[0, 0]; }
        public override void ScrollBufferContents(Rectangle source, Coordinates destination, Rectangle clip, BufferCell fill) { }
    }
}
