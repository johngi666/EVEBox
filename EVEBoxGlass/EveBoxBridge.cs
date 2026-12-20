using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using EVEBox.Common.Config;
using EVEBox.Features.ConfigSync;

namespace EVEBoxGlass
{
    /// <summary>
    /// EVE BOX 业务桥（.NET 8 版）：直接复用旧业务的 ConfigManager / FileListService / ServerInfo。
    /// 通信：页面(iframe) -> shell.js -> 宿主 Receive("eb1:...") -> 本类 -> PostWebMessageAsJson
    /// </summary>
    sealed class EveBoxBridge
    {
        readonly Action<string> send;
        readonly ConfigManager configManager;
        readonly FileListService fileListService;
        readonly HttpClient http;
        readonly object sendLock = new object();

        public EveBoxBridge(Action<string> send, ConfigManager configManager, FileListService fileListService, HttpClient http)
        {
            this.send = send;
            this.configManager = configManager;
            this.fileListService = fileListService;
            this.http = http;
        }

        public void Handle(string payload)
        {
            int id = 0; string cmd = "";
            try
            {
                using var doc = JsonDocument.Parse(payload);
                var root = doc.RootElement;
                if (root.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.Number) id = idEl.GetInt32();
                if (root.TryGetProperty("cmd", out var cmdEl)) cmd = cmdEl.GetString() ?? "";
            }
            catch { return; }

            switch (cmd)
            {
                case "state": Reply(id, State()); break;
                case "scan": Reply(id, Scan()); break;
                case "openFolder": OpenFolder(id); break;
                case "status": _ = Task.Run(async () => Reply(id, await StatusAsync())); break;
                default: Error(id, "未知命令: " + cmd); break;
            }
        }

        void Reply(int id, object result) => Send(JsonSerializer.Serialize(new { eb = 1, id = id, ok = true, result }));
        void Error(int id, string message) => Send(JsonSerializer.Serialize(new { eb = 1, id = id, ok = false, error = message ?? "" }));

        void Send(string json)
        {
            lock (sendLock)
            {
                try { send(json); } catch { }
            }
        }

        object State()
        {
            var cfg = configManager.Config;
            return new Dictionary<string, object>
            {
                ["folder"] = cfg.CachedPath ?? "",
                ["backupPath"] = configManager.GetBackupPath(),
                ["server"] = configManager.GetLastServer(),
                ["xingXiServer"] = configManager.GetXingXiServer(),
                ["privacy"] = configManager.GetPrivacyMode(),
                ["darkMode"] = cfg.UseDarkMode,
                ["configFound"] = File.Exists(Path.Combine(Directory.GetCurrentDirectory(), "evesync_config.json")),
                ["servers"] = new[] { ServerInfo.Infinity.DisplayName, ServerInfo.Serenity.DisplayName, ServerInfo.Tranquility.DisplayName }
            };
        }

        object Scan()
        {
            string folder = configManager.Config.CachedPath ?? "";
            var (users, chars) = fileListService.ScanFolder(folder);
            var remarks = configManager.GetUserRemarks() ?? new Dictionary<string, string>();
            var userList = users.Select(u => new Dictionary<string, object>
            {
                ["id"] = u.UserId,
                ["remark"] = remarks.TryGetValue(u.UserId, out var r) ? (r ?? "") : "",
                ["fileName"] = u.FileName,
                ["time"] = u.ModifyTime.ToString("MM-dd HH:mm")
            }).ToList();
            var charList = chars.Select(c => new Dictionary<string, object>
            {
                ["id"] = c.CharacterId,
                ["name"] = c.CharacterName,
                ["fileName"] = c.FileName,
                ["time"] = c.ModifyTime.ToString("MM-dd HH:mm")
            }).ToList();
            return new Dictionary<string, object> { ["folder"] = folder, ["users"] = userList, ["chars"] = charList };
        }

        void OpenFolder(int id)
        {
            try
            {
                string folder = configManager.Config.CachedPath ?? "";
                if (Directory.Exists(folder))
                {
                    Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = "\"" + folder + "\"", UseShellExecute = true });
                }
                Reply(id, new { });
            }
            catch (Exception ex) { Error(id, ex.Message); }
        }

        async Task<Dictionary<string, int>> StatusAsync()
        {
            var result = new Dictionary<string, int>();
            foreach (var s in ServerInfo.All)
                result[s.StatusName] = await GetPlayersAsync(s.StatusUrl);
            return result;
        }

        async Task<int> GetPlayersAsync(string url)
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.TryAddWithoutValidation("User-Agent", "EVEBox/1.0");
                req.Headers.TryAddWithoutValidation("Accept", "application/json");
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                using var resp = await http.SendAsync(req, cts.Token);
                if (!resp.IsSuccessStatusCode) return -1;
                string json = await resp.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);
                return doc.RootElement.TryGetProperty("players", out var p) ? p.GetInt32() : -1;
            }
            catch { return -1; }
        }
    }
}
