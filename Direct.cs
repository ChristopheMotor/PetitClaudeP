// Le direct entre petits Claude : les messages passent par un relais en temps réel (ntfy.sh)
// au lieu d'attendre la boîte aux lettres GitHub. Ils sont chiffrés (AES-256 + HMAC-SHA256) avec une clé
// rangée dans le dépôt privé (salon.json sur la branche « visites ») : le relais ne voit que du charabia.
// Format exact : VISITES.md, section « Le direct ».
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

static class Live
{
    public const string Server = "https://ntfy.sh/";
    static string topic;
    static byte[] encKey, macKey;
    static Thread listener;
    static Control ui;
    static Action<VisitMsg> received;
    static readonly JavaScriptSerializer Js = new JavaScriptSerializer();
    static readonly HashSet<string> seen = new HashSet<string>();
    public static volatile bool Connected;

    public static bool Ready { get { return topic != null; } }

    // Le salon (nom secret + clé) vient de salon.json ; on (re)démarre l'écoute si besoin
    public static void Configure(Control owner, string salonTopic, string keyB64, Action<VisitMsg> onMessage)
    {
        if (string.IsNullOrEmpty(salonTopic) || string.IsNullOrEmpty(keyB64) || salonTopic == topic) return;
        byte[] key = Convert.FromBase64String(keyB64);
        using (var sha = SHA256.Create())
        {
            encKey = sha.ComputeHash(Concat(key, Encoding.ASCII.GetBytes("enc")));
            macKey = sha.ComputeHash(Concat(key, Encoding.ASCII.GetBytes("mac")));
        }
        ui = owner; received = onMessage; topic = salonTopic;
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        if (listener == null)
        {
            listener = new Thread(Listen) { IsBackground = true, Name = "Direct" };
            listener.Start();
        }
    }

    static byte[] Concat(byte[] a, byte[] b) { var r = new byte[a.Length + b.Length]; Buffer.BlockCopy(a, 0, r, 0, a.Length); Buffer.BlockCopy(b, 0, r, a.Length, b.Length); return r; }

    // ---------- Chiffrement : base64( IV 16 octets | texte chiffré AES-256-CBC | HMAC-SHA256 32 octets ) ----------
    public static string Encrypt(string json)
    {
        using (var aes = Aes.Create())
        {
            aes.Key = encKey; aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7;
            aes.GenerateIV();
            byte[] plain = Encoding.UTF8.GetBytes(json);
            byte[] ct;
            using (var enc = aes.CreateEncryptor()) ct = enc.TransformFinalBlock(plain, 0, plain.Length);
            byte[] body = Concat(aes.IV, ct);
            byte[] mac; using (var h = new HMACSHA256(macKey)) mac = h.ComputeHash(body);
            return Convert.ToBase64String(Concat(body, mac));
        }
    }

    public static string Decrypt(string b64)
    {
        byte[] all = Convert.FromBase64String(b64.Trim());
        if (all.Length < 16 + 16 + 32) return null;
        byte[] body = new byte[all.Length - 32], mac = new byte[32];
        Buffer.BlockCopy(all, 0, body, 0, body.Length);
        Buffer.BlockCopy(all, body.Length, mac, 0, 32);
        byte[] expect; using (var h = new HMACSHA256(macKey)) expect = h.ComputeHash(body);
        int diff = 0; for (int i = 0; i < 32; i++) diff |= expect[i] ^ mac[i];
        if (diff != 0) return null; // pas de notre salon, ou abîmé
        using (var aes = Aes.Create())
        {
            aes.Key = encKey; aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7;
            byte[] iv = new byte[16]; Buffer.BlockCopy(body, 0, iv, 0, 16); aes.IV = iv;
            using (var dec = aes.CreateDecryptor()) return Encoding.UTF8.GetString(dec.TransformFinalBlock(body, 16, body.Length - 16));
        }
    }

    // Envoi immédiat ; renvoie faux si le relais ne répond pas (on passera alors par la boîte aux lettres)
    public static bool Send(string to, VisitMsg m)
    {
        if (!Ready) return false;
        try
        {
            var d = new Dictionary<string, object> {
                { "v", 1 }, { "id", Guid.NewGuid().ToString("N") }, { "a", to },
                { "de", m.de }, { "deNom", m.deNom }, { "deSkin", m.deSkin }, { "type", m.type },
                { "texte", m.texte }, { "tresor", m.tresor }, { "date", m.date } };
            byte[] data = Encoding.ASCII.GetBytes(Encrypt(Js.Serialize(d)));
            var req = (HttpWebRequest)WebRequest.Create(Server + topic);
            req.Method = "POST"; req.Timeout = 8000; req.ContentType = "text/plain";
            using (var s = req.GetRequestStream()) s.Write(data, 0, data.Length);
            using (var r = (HttpWebResponse)req.GetResponse()) return (int)r.StatusCode < 300;
        }
        catch (Exception ex) { Settings.Log(ex); return false; }
    }

    // L'écoute en continu (une ligne JSON par message), avec reconnexion
    static void Listen()
    {
        string since = ((long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds).ToString();
        int wait = 2;
        while (true)
        {
            try
            {
                if (!Visits.On || topic == null) { Connected = false; Thread.Sleep(5000); continue; }
                var req = (HttpWebRequest)WebRequest.Create(Server + topic + "/json?since=" + since);
                req.Timeout = 30000; req.ReadWriteTimeout = 120000; // ntfy envoie un « keepalive » toutes les 45 s
                using (var resp = req.GetResponse())
                using (var rd = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    Connected = true; wait = 2;
                    string line;
                    while ((line = rd.ReadLine()) != null)
                    {
                        if (!Visits.On) break;
                        Dictionary<string, object> ev;
                        try { ev = Js.Deserialize<Dictionary<string, object>>(line); } catch { continue; }
                        if (ev == null || !ev.ContainsKey("event") || (string)ev["event"] != "message") continue;
                        if (ev.ContainsKey("id")) since = ev["id"].ToString();
                        if (!ev.ContainsKey("message")) continue;
                        Handle(ev["message"].ToString());
                    }
                }
            }
            catch (Exception) { }
            Connected = false;
            Thread.Sleep(wait * 1000);
            wait = Math.Min(60, wait * 2);
        }
    }

    static void Handle(string b64)
    {
        string json;
        try { json = Decrypt(b64); } catch { return; }
        if (json == null) return;
        Dictionary<string, object> d;
        try { d = Js.Deserialize<Dictionary<string, object>>(json); } catch { return; }
        Func<string, string> get = k => d.ContainsKey(k) && d[k] != null ? d[k].ToString() : null;
        if (get("a") != Visits.MyId || get("de") == Visits.MyId) return; // pas pour moi
        string id = get("id") ?? "";
        lock (seen) { if (!seen.Add(id)) return; }
        var m = new VisitMsg { de = get("de"), deNom = get("deNom"), deSkin = get("deSkin"), type = get("type"), texte = get("texte"), tresor = get("tresor"), date = get("date") };
        try { ui.BeginInvoke(received, m); } catch { }
    }
}
