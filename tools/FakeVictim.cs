// FakeVictim.cs -- synthetic DSP victim for Phase 1 acceptance testing.
// Mimics winClient48 wire behavior against Portal's DspBridge (:5001):
//   step0 pub key -> knock -> (1,1) RSA(key|iv) -> decrypt (1,2) challenge
//   -> (1,3) UTF8(b64(AES(b64(RSA(challenge))))) -> confirm + desktop|init
//   -> monitor-list reply -> "desktop|start|device,W,H" -> PNG frames @1 fps.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

static class FakeVictim
{
    static NetworkStream S;
    static byte[] AesKey, AesIv;

    static byte[] ReadFull(int n)
    {
        var b = new byte[n]; int off = 0;
        while (off < n) { int r = S.Read(b, off, n - off); if (r <= 0) throw new Exception("EOF at " + off + "/" + n); off += r; }
        return b;
    }

    static void ReadFrame(out byte cmd, out byte param, out byte[] msg)
    {
        var h = ReadFull(6);
        cmd = h[0]; param = h[1];
        int dlen = BitConverter.ToInt32(h, 2);
        if (dlen < 0 || dlen > 67108864) throw new Exception("bad len " + dlen);
        msg = dlen > 0 ? ReadFull(dlen) : new byte[0];
    }

    static void Send(byte cmd, byte param, byte[] msg)
    {
        var f = DspFrame.Build(cmd, param, msg);
        S.Write(f, 0, f.Length);
        Console.WriteLine("[fv] -> (" + cmd + "," + param + ") len=" + (msg == null ? 0 : msg.Length));
    }

    static void EncSend(byte cmd, byte param, string text)
    { Send(cmd, param, Encoding.UTF8.GetBytes(PortalCrypto.AESEncrypt(text, AesKey, AesIv))); }

    static string DecText(byte[] msg)
    { return PortalCrypto.AESDecrypt(Convert.FromBase64String(Encoding.UTF8.GetString(msg)), AesKey, AesIv); }

    static TcpClient C;

    static void Drain()
    {
        try { while (C.Available > 0) { byte c, p; byte[] m; ReadFrame(out c, out p, out m); Console.WriteLine("[fv] <- (" + c + "," + p + ") len=" + m.Length + " [ignored]"); } } catch { }
    }

    static void Main(string[] args)
    {
        string host = args.Length > 0 ? args[0] : "127.0.0.1";
        int port = args.Length > 1 ? int.Parse(args[1]) : 5001;
        C = new TcpClient();
        C.Connect(host, port);
        S = C.GetStream();
        Console.WriteLine("[fv] connected " + host + ":" + port);

        // step 0: server publishes RSA public key -- (1,0) UTF8(b64(pubXml))
        byte cmd, param; byte[] msg;
        ReadFrame(out cmd, out param, out msg);
        string pubXml = Encoding.UTF8.GetString(Convert.FromBase64String(Encoding.UTF8.GetString(msg)));
        Console.WriteLine("[fv] <- (" + cmd + "," + param + ") pubkey xml len=" + pubXml.Length);

        // knock (fidelity with real client), then key exchange (1,1) RSA("keyB64|ivB64")
        Send(1, 0, Encoding.UTF8.GetBytes("Hello"));
        AesKey = new byte[32]; AesIv = new byte[16];
        var rnd = new Random(); rnd.NextBytes(AesKey); rnd.NextBytes(AesIv);
        string kv = Convert.ToBase64String(AesKey) + "|" + Convert.ToBase64String(AesIv);
        var rsa = new RSACryptoServiceProvider(); rsa.KeySize = 4096; rsa.FromXmlString(pubXml);
        Send(1, 1, rsa.Encrypt(Encoding.UTF8.GetBytes(kv), false));

        // challenge (1,2): UTF8(b64(AES(challenge))) -> decrypt to get plaintext
        ReadFrame(out cmd, out param, out msg);
        string challenge = PortalCrypto.AESDecrypt(Convert.FromBase64String(Encoding.UTF8.GetString(msg)), AesKey, AesIv);
        Console.WriteLine("[fv] <- (" + cmd + "," + param + ") challenge=" + challenge);

        // response (1,3): UTF8(b64(AES(b64(RSA(challenge)))))
        var rsa2 = new RSACryptoServiceProvider(); rsa2.KeySize = 4096; rsa2.FromXmlString(pubXml);
        string rcB64 = Convert.ToBase64String(rsa2.Encrypt(Encoding.UTF8.GetBytes(challenge), false));
        Send(1, 3, Encoding.UTF8.GetBytes(PortalCrypto.AESEncrypt(rcB64, AesKey, AesIv)));

        // confirmations: (1,4,"1"), (2,1,date-stamp), then "desktop|init" command
        for (int i = 0; i < 3; i++) ReadFrame(out cmd, out param, out msg);
        Console.WriteLine("[fv] handshake complete");

        // answer monitor list -> server replies EncSend(2,0,"desktop|start|device,W,H")
        EncSend(2, 0, "desktop|init|" + "\\.\\DISPLAY1,0,0,1920,1080+\\.\\DISPLAY2,0,0,1920,1080");
        ReadFrame(out cmd, out param, out msg);
        Console.WriteLine("[fv] <- start cmd: " + DecText(msg));

        // info packet (SendInfo shape): info|id|user|admin|os||cpu|monitors|webcams|b64title|screenshotB64
        string titleB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes("FakeVictim window"));
        EncSend(2, 0, "info|fake-01|" + Environment.UserDomainName + "\\" + Environment.UserName + "|True|Microsoft Windows 10 Pro||FakeCPU x64|2|0|" + titleB64 + "|");

        // frame loop: one distinct PNG per second
        int fi = 0;
        while (fi < 90)
        {
            byte[] png;
            using (var bmp = new Bitmap(320, 180))
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.FromArgb(20, 24, 32));
                for (int x = 0; x < 5; x++)
                    for (int y = 0; y < 3; y++)
                        g.FillRectangle(Brushes.SeaGreen, x * 64 + (fi % 8), y * 56 + ((fi / 2) % 8), 40, 30);
                g.FillRectangle(Brushes.Orange, 10, 10, 8 + fi * 4, 24);
                using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); png = ms.ToArray(); }
            }
            EncSend(2, 0, "desktop|start|" + Convert.ToBase64String(png) + "|" + DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss.fff"));
            Console.WriteLine("[fv] frame " + fi + " sent (" + png.Length + " bytes png)");
            Drain();
            Thread.Sleep(1000);
            fi++;
        }
    }
}
