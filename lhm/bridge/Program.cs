using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using LibreHardwareMonitor.Hardware;

namespace SensorBridge
{
    class Program
    {
        const string OutPath = @"C:\ADMIN\logs\sensors.json";
        const string TempPath = @"C:\ADMIN\logs\sensors.json.tmp";
        const string LogPath = @"C:\ADMIN\logs\sensor-bridge.log";
        static readonly object WriteGate = new object();

        static void Log(string m)
        {
            try
            {
                string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " " + m + "\r\n";
                lock (WriteGate) { File.AppendAllText(LogPath, line, Encoding.UTF8); }
            }
            catch { }
        }

        static string Esc(string s)
        {
            if (s == null) return "";
            var sb = new StringBuilder(s.Length + 8);
            foreach (char c in s)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        static string GroupFor(IHardware h)
        {
            string t = h.HardwareType.ToString();
            switch (t)
            {
                case "Cpu": return "CPU";
                case "GpuNvidia":
                case "GpuAmd":
                case "GpuIntel": return "GPU";
                case "Memory": return "RAM";
                case "Storage": return "Storage";
                case "Battery": return "Battery";
                case "Motherboard": return "Motherboard";
                case "SuperIO": return "SuperIO";
                case "Network": return "Network";
                case "Cooler": return "Cooler";
                default: return t;
            }
        }

        static bool IsMetaTemperature(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            if (n.Contains("resolution")) return true;
            if (n.Contains("limit")) return true;
            if (n.Contains("warning")) return true;
            if (n.Contains("critical")) return true;
            if (n.Contains("distance to tjmax")) return true;
            return false;
        }

        static string UnitFor(SensorType st)
        {
            switch (st)
            {
                case SensorType.Temperature: return "C";
                case SensorType.Fan: return "RPM";
                case SensorType.Power: return "W";
                case SensorType.Clock: return "MHz";
                case SensorType.Load: return "%";
                case SensorType.Voltage: return "V";
                default: return "";
            }
        }

        static bool KeepSensor(ISensor s)
        {
            if (!s.Value.HasValue) return false;
            double v = s.Value.Value;
            if (double.IsNaN(v) || double.IsInfinity(v)) return false;
            switch (s.SensorType)
            {
                case SensorType.Temperature:
                    if (IsMetaTemperature(s.Name)) return false;
                    return v > -40 && v < 200;
                case SensorType.Fan:
                    return v >= 0 && v < 100000;
                case SensorType.Power:
                    return v > -1000 && v < 10000;
                case SensorType.Clock:
                    return v >= 0 && v < 100000;
                case SensorType.Load:
                    return v >= 0 && v <= 100;
                case SensorType.Voltage:
                    return v > -100 && v < 100;
                default:
                    return false;
            }
        }

        static void Walk(IHardware h, List<string> rows, HashSet<string> seen)
        {
            try { h.Update(); } catch { }
            string group = GroupFor(h);
            string hw = (h.Name ?? "").Trim();
            foreach (var s in h.Sensors)
            {
                try
                {
                    if (!KeepSensor(s)) continue;
                    string kind = s.SensorType.ToString().ToLowerInvariant();
                    string name = s.Name ?? kind;
                    if (group == "Storage" || group == "SuperIO" || group == "RAM" || group == "Motherboard")
                    {
                        if (hw.Length > 0) name = hw + " - " + name;
                    }
                    string key = group + "|" + kind + "|" + name;
                    if (!seen.Add(key)) continue;
                    double v = s.Value.Value;
                    string val = v.ToString("0.###", CultureInfo.InvariantCulture);
                    rows.Add("{\"group\":\"" + Esc(group) + "\",\"hardware\":\"" + Esc(hw) + "\",\"name\":\"" + Esc(name) +
                             "\",\"kind\":\"" + Esc(kind) + "\",\"val\":" + val + ",\"unit\":\"" + Esc(UnitFor(s.SensorType)) +
                             "\",\"source\":\"LibreHardwareMonitor\"}");
                }
                catch { }
            }
            try
            {
                foreach (var sub in h.SubHardware) Walk(sub, rows, seen);
            }
            catch { }
        }

        static string TimestampMs()
        {
            return ((long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds)
                .ToString(CultureInfo.InvariantCulture);
        }

        static void WritePayload(List<string> rows, bool elevated, string error)
        {
            var sb = new StringBuilder();
            sb.Append("{\"ts\":").Append(TimestampMs());
            sb.Append(",\"pid\":").Append(System.Diagnostics.Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"elevated\":").Append(elevated ? "true" : "false");
            sb.Append(",\"source\":\"LibreHardwareMonitor\"");
            if (!string.IsNullOrEmpty(error)) sb.Append(",\"error\":\"").Append(Esc(error)).Append('"');
            sb.Append(",\"sensors\":[").Append(string.Join(",", rows.ToArray())).Append("]}");
            byte[] bytes = new UTF8Encoding(false).GetBytes(sb.ToString());
            try
            {
                using (var fs = new FileStream(TempPath, FileMode.Create, FileAccess.Write, FileShare.Read))
                {
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true);
                }
                File.Move(TempPath, OutPath, true);
            }
            catch (Exception e)
            {
                Log("write failed: " + e.Message);
            }
        }

        static void Main(string[] args)
        {
            bool created = false;
            using (var mutex = new Mutex(true, @"Local\PlaygroundSensorBridge", out created))
            {
                if (!created) return;
                bool elevated = false;
                try
                {
                    var wp = new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent());
                    elevated = wp.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
                }
                catch { }
                Log("start pid=" + System.Diagnostics.Process.GetCurrentProcess().Id + " elevated=" + elevated + " session=" + System.Diagnostics.Process.GetCurrentProcess().SessionId);

                Computer c = null;
                while (true)
                {
                    try
                    {
                        if (c == null)
                        {
                            c = new Computer
                            {
                                IsCpuEnabled = true,
                                IsMotherboardEnabled = true,
                                IsStorageEnabled = true,
                                IsMemoryEnabled = true,
                                IsGpuEnabled = true,
                                IsBatteryEnabled = true,
                                IsControllerEnabled = true,
                                IsNetworkEnabled = true,
                                IsPsuEnabled = false,
                                IsPowerMonitorEnabled = false
                            };
                            c.Open();
                            Log("Computer.Open ok");
                        }
                        var rows = new List<string>();
                        var seen = new HashSet<string>(StringComparer.Ordinal);
                        foreach (var h in c.Hardware) Walk(h, rows, seen);
                        WritePayload(rows, elevated, null);
                        Thread.Sleep(2000);
                    }
                    catch (Exception e)
                    {
                        Log("loop error: " + e.Message);
                        try { if (c != null) c.Close(); } catch { }
                        c = null;
                        try { WritePayload(new List<string>(), elevated, e.Message); } catch { }
                        Thread.Sleep(5000);
                    }
                }
            }
        }
    }
}
