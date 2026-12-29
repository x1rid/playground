using System;
using System.IO;
using System.Text;

static class TestCrypto
{
    static int fails = 0;
    static void Check(bool cond, string name) { Console.WriteLine((cond ? "PASS  " : "FAIL  ") + name); if (!cond) fails++; }

    static void Main()
    {
        // ---- AES roundtrip with wire semantics (socket carries ASCII b64 of ciphertext) ----
        byte[] key = new byte[32]; byte[] iv = new byte[16];
        var rnd = new Random(42);
        for (int i = 0; i < 32; i++) key[i] = (byte)rnd.Next(256);
        for (int i = 0; i < 16; i++) iv[i] = (byte)rnd.Next(256);

        string plain = "HelloWorld-challenge-42";
        string cipherB64 = PortalCrypto.AESEncrypt(plain, key, iv);
        byte[] wire = Encoding.UTF8.GetBytes(cipherB64);   // exactly what clsTcpListener sends in (1,2)
        string back = PortalCrypto.AESDecrypt(Convert.FromBase64String(Encoding.UTF8.GetString(wire)), key, iv);
        Check(back == plain, "AES roundtrip via b64 wire");

        // ---- RSA: CreateRSAKey -> pub XML parseable -> encrypt(pub)/decrypt(priv) ----
        string[] kp = PortalCrypto.CreateRSAKey();
        Check(kp[0].Contains("<RSAKeyValue>") && kp[0].Contains("Modulus"), "pub xml shape");
        var rsa2 = new System.Security.Cryptography.RSACryptoServiceProvider();
        rsa2.FromXmlString(kp[0]);                          // parse public key from XML only
            byte[] enc = rsa2.Encrypt(Encoding.UTF8.GetBytes("probe-payload"), false); // PKCS#v1.1 padding
        string dec = Encoding.UTF8.GetString(PortalCrypto.RSADecrypt(enc, kp[1]));
        Check(dec == "probe-payload", "RSA pub-encrypt / priv-decrypt");

        // ---- DspFrame build header semantics [cmd][param][int32 len] ----
        byte[] msg = Encoding.UTF8.GetBytes("desktop|start|device,1920,1080");
        byte[] framed = DspFrame.Build(2, 0, msg);
        Check(framed.Length == 6 + msg.Length && framed[0] == 2 && framed[1] == 0
              && BitConverter.ToInt32(framed, 2) == msg.Length, "frame build header");

        // ---- Challenge generation (C2 config: bRandom=1 length=32) ----
        string ch = DspBridge.RandomChallenge(32);
        Check(ch.Length == 32, "challenge length 32 -> " + ch);

        Console.WriteLine(fails == 0 ? "ALL PASS" : fails + " FAILURES");
    }
}
