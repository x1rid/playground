using System;
using System.Threading;
using System.Reflection;
using System.IO;

class PowerShellConsoleSmoke
{
    static int Main()
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e)
        {
            if (!e.Name.StartsWith("System.Management.Automation,", StringComparison.OrdinalIgnoreCase)) return null;
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                "Microsoft.NET\\assembly\\GAC_MSIL\\System.Management.Automation");
            if (!Directory.Exists(root)) return null;
            foreach (string dir in Directory.GetDirectories(root))
            {
                string p = Path.Combine(dir, "System.Management.Automation.dll");
                if (File.Exists(p)) return Assembly.LoadFrom(p);
            }
            return null;
        };

        string owner = "phase8-smoke";
        string start = PowerShellConsole.Start(owner);
        Check("start", start.Contains("\"ok\":true"));
        string welcome = WaitFor(owner, "Windows PowerShell", 10000);
        Check("welcome", welcome.Contains("Windows PowerShell"));

        PowerShellConsole.Send(owner, "$global:ConsoleSmokeState = 42", false);
        PowerShellConsole.Send(owner, "Write-Output $global:ConsoleSmokeState", false);
        string state = WaitFor(owner, "42", 10000);
        Check("persistent runspace output", state.Contains("42"));
        PowerShellConsole.Poll(owner, 0);

        string completion = PowerShellConsole.Complete(owner, "Get-Proce", 9);
        Check("PowerShell tab completion", completion.Contains("Get-Process"));

        PowerShellConsole.Send(owner, "Get-Process | Select-Object -First 2", false);
        string formatted = WaitFor(owner, "ProcessName", 10000);
        Check("formatted object output", formatted.Contains("ProcessName"));

        PowerShellConsole.Send(owner, "Write-Error 'console-smoke-error'", false);
        string error = WaitFor(owner, "console-smoke-error", 10000);
        Check("error stream output", error.Contains("console-smoke-error"));

        PowerShellConsole.Send(owner, "Read-Host -Prompt 'Smoke input'", false);
        string waiting = WaitFor(owner, "\"waiting\":\"text\"", 10000);
        Check("Read-Host prompt", waiting.Contains("waiting"));
        PowerShellConsole.Send(owner, "smoke-answer", false);
        string input = WaitFor(owner, "smoke-answer", 10000);
        Check("Read-Host response", input.Contains("smoke-answer"));

        PowerShellConsole.Send(owner, "Clear-Host", false);
        string clear = WaitFor(owner, "clear", 10000);
        Check("Clear-Host output event", clear.Contains("\"kind\":\"clear\""));

        string stop = PowerShellConsole.Stop(owner);
        Check("explicit stop", stop.Contains("\"stopped\":true"));
        Console.WriteLine("PowerShellConsole smoke complete.");
        return 0;
    }

    static string WaitFor(string owner, string token, int timeout)
    {
        long since = 0;
        int elapsed = 0;
        string all = "";
        while (elapsed < timeout)
        {
            string json = PowerShellConsole.Poll(owner, since);
            all += json;
            int at = json.IndexOf("\"next\":", StringComparison.Ordinal);
            if (at >= 0)
            {
                at += 7;
                int end = at;
                while (end < json.Length && Char.IsDigit(json[end])) end++;
                Int64.TryParse(json.Substring(at, end - at), out since);
            }
            if (all.Contains(token)) return all;
            Thread.Sleep(50); elapsed += 50;
        }
        return all;
    }

    static void Check(string name, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        if (!ok) Environment.ExitCode = 1;
    }
}
