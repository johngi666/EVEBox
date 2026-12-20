using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

// EVE BOX PoC 业务桥：只读访问 evesync_config.json、扫描配置目录、查询三服在线人数。
// 通信：应用页(iframe) -> shell.js -> 宿主 Receive("eb1:...") -> 本类 -> PostWebMessageAsJson
sealed class EveBoxBridge {
    readonly JavaScriptSerializer json = new JavaScriptSerializer();
    readonly Action<string> send;
    readonly string configDir;

    public EveBoxBridge(Action<string> send) {
        this.send = send;
        string env = Environment.GetEnvironmentVariable("EVEBOX_CONFIG_DIR");
        if (!string.IsNullOrEmpty(env) && Directory.Exists(env)) configDir = env;
        else configDir = Path.GetDirectoryName(typeof(EveBoxBridge).Assembly.Location);
    }

    public void Handle(string payload) {
        int id = 0; string cmd = "";
        try {
            var req = new JavaScriptSerializer().DeserializeObject(payload) as Dictionary<string, object>;
            if (req == null) return;
            if (req.ContainsKey("id")) id = Convert.ToInt32(req["id"]);
            if (req.ContainsKey("cmd")) cmd = Convert.ToString(req["cmd"]);
        } catch { return; }

        switch (cmd) {
            case "state":
                Reply(id, true, GetState(), null); break;
            case "scan":
                Reply(id, true, GetScan(), null); break;
            case "openFolder":
                try {
                    string f = GetFolder();
                    if (Directory.Exists(f)) Process.Start("explorer.exe", "\"" + f + "\"");
                    Reply(id, true, new Dictionary<string, object>(), null);
                } catch (Exception ex) { Reply(id, false, null, ex.Message); }
                break;
            case "status":
                Task.Run(delegate {
                    try { Reply(id, true, GetStatus(), null); }
                    catch (Exception ex) { Reply(id, false, null, ex.Message); }
                });
                break;
            default:
                Reply(id, false, null, "未知命令: " + cmd); break;
        }
    }

    void Reply(int id, bool ok, object result, string error) {
        var o = new Dictionary<string, object>();
        o["eb"] = 1; o["id"] = id; o["ok"] = ok;
        if (ok) o["result"] = result; else o["error"] = error ?? "";
        send(json.Serialize(o));
    }

    string FindConfig() {
        string p = Path.Combine(configDir, "evesync_config.json");
        if (File.Exists(p)) return p;
        p = Path.Combine(Directory.GetCurrentDirectory(), "evesync_config.json");
        if (File.Exists(p)) return p;
        return null;
    }

    Dictionary<string, object> ReadConfig() {
        string path = FindConfig();
        if (path == null) return new Dictionary<string, object>();
        try {
            string text = File.ReadAllText(path, Encoding.UTF8);
            var d = json.DeserializeObject(text) as Dictionary<string, object>;
            return d ?? new Dictionary<string, object>();
        } catch { return new Dictionary<string, object>(); }
    }

    static string GetStr(Dictionary<string, object> c, string key) {
        object v;
        if (c != null && c.TryGetValue(key, out v) && v != null) return Convert.ToString(v);
        return "";
    }

    static bool GetBool(Dictionary<string, object> c, string key) {
        object v;
        if (c != null && c.TryGetValue(key, out v) && v is bool) return (bool)v;
        return false;
    }

    static Dictionary<string, string> GetDict(Dictionary<string, object> c, string key) {
        var r = new Dictionary<string, string>();
        object v;
        if (c != null && c.TryGetValue(key, out v)) {
            var d = v as Dictionary<string, object>;
            if (d != null) {
                foreach (var kv in d) r[kv.Key] = kv.Value == null ? "" : Convert.ToString(kv.Value);
            }
        }
        return r;
    }

    string GetFolder() {
        return GetStr(ReadConfig(), "CachedPath");
    }

    Dictionary<string, object> GetState() {
        var c = ReadConfig();
        var st = new Dictionary<string, object>();
        st["folder"] = GetStr(c, "CachedPath");
        st["backupPath"] = GetStr(c, "BackupPath");
        st["server"] = GetStr(c, "LastServer");
        st["xingXiServer"] = GetStr(c, "XingXiServer");
        st["privacy"] = GetBool(c, "UsePrivacyMode");
        st["darkMode"] = GetBool(c, "UseDarkMode");
        st["configFound"] = FindConfig() != null;
        var servers = new List<string>();
        servers.Add("曙光服 (Infinity)");
        servers.Add("晨曦服 (Serenity)");
        servers.Add("国际服 (Tranquility)");
        st["servers"] = servers;
        return st;
    }

    Dictionary<string, object> GetScan() {
        string folder = GetFolder();
        var c = ReadConfig();
        var remarks = GetDict(c, "UserRemarks");
        var names = GetDict(c, "CharacterNames");
        var users = new List<object>();
        var chars = new List<object>();
        string[] files;
        try {
            files = Directory.Exists(folder)
                ? Directory.GetFiles(folder).OrderByDescending(delegate(string f) { return File.GetLastWriteTime(f); }).ToArray()
                : new string[0];
        } catch { files = new string[0]; }

        foreach (string file in files) {
            string fileName = Path.GetFileName(file);
            Match mu = Regex.Match(fileName, @"^core_user_(\d+)\.dat$");
            if (mu.Success) {
                string uid = mu.Groups[1].Value;
                string remark;
                if (!remarks.TryGetValue(uid, out remark)) remark = "";
                var o = new Dictionary<string, object>();
                o["id"] = uid;
                o["remark"] = remark;
                o["fileName"] = fileName;
                o["time"] = File.GetLastWriteTime(file).ToString("MM-dd HH:mm");
                users.Add(o);
                continue;
            }
            Match mc = Regex.Match(fileName, @"^core_char_(\d+)\.dat$");
            if (mc.Success) {
                string cid = mc.Groups[1].Value;
                string name;
                if (!names.TryGetValue(cid, out name) || string.IsNullOrEmpty(name)) name = cid;
                var o = new Dictionary<string, object>();
                o["id"] = cid;
                o["name"] = name;
                o["fileName"] = fileName;
                o["time"] = File.GetLastWriteTime(file).ToString("MM-dd HH:mm");
                chars.Add(o);
            }
        }
        var res = new Dictionary<string, object>();
        res["folder"] = folder;
        res["users"] = users;
        res["chars"] = chars;
        return res;
    }

    Dictionary<string, object> GetStatus() {
        var res = new Dictionary<string, object>();
        res["曙光服"] = GetPlayers("https://ali-esi.evepc.163.com/latest/status/?datasource=infinity");
        res["晨曦服"] = GetPlayers("https://ali-esi.evepc.163.com/latest/status/?datasource=serenity");
        res["国际服"] = GetPlayers("https://esi.evetech.net/latest/status/");
        return res;
    }

    static int GetPlayers(string url) {
        try {
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = 6000; req.ReadWriteTimeout = 6000;
            req.UserAgent = "EVEBox/1.0";
            req.Accept = "application/json";
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) {
                var d = new JavaScriptSerializer().DeserializeObject(sr.ReadToEnd()) as Dictionary<string, object>;
                object pl;
                if (d != null && d.TryGetValue("players", out pl)) return Convert.ToInt32(pl);
            }
        } catch { }
        return -1;
    }
}
