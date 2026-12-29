using System;
using System.Security.Cryptography;
using System.Text;
static class Probe {
    static void Main() {
        var rsa = new RSACryptoServiceProvider();
        rsa.KeySize = 4096;
        string pub = rsa.ToXmlString(false), priv = rsa.ToXmlString(true);
        byte[] data = Encoding.UTF8.GetBytes("probe-payload-4096");

        var enc2 = new RSACryptoServiceProvider();
        enc2.FromXmlString(pub);
        Console.WriteLine("UseOsOaepPadding: n/a (4.0 ref asm)");
        byte[] c1 = enc2.Encrypt(data, false);
        // decrypt combos
        foreach (var pad in new bool[] { false, true }) {
            var d = new RSACryptoServiceProvider();
            d.FromXmlString(priv);
            try {
                string s = Encoding.UTF8.GetString(d.Decrypt(c1, pad));
                Console.WriteLine("c1(pkcs1.1 enc) decrypt(pad=" + pad + "): '" + s + "' match=" + (s == "probe-payload-4096"));
            } catch (Exception e) { Console.WriteLine("pad=" + pad + " EX: " + e.GetType().Name); }
        }
        // now via PortalCrypto.RSADecrypt
        try {
            string s = Encoding.UTF8.GetString(PortalCrypto.RSADecrypt(c1, priv));
            Console.WriteLine("PortalCrypto.RSADecrypt: '" + s + "' match=" + (s == "probe-payload-4096"));
        } catch (Exception e) { Console.WriteLine("PortalCrypto EX: " + e.GetType().Name + " " + e.Message); }
    }
}
