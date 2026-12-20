using EVEBox.Features.ConfigScheme;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;



namespace EVEBox.Common.Config
{
    /// <summary>
    /// 统一配置管理（所有配置汇总到一个文件，带防抖写入）
    /// </summary>
    public class ConfigManager
    {
        private const string ConfigFile = "evesync_config.json";
        private YingYongPeiZhi _config;
        private System.Timers.Timer _debounceTimer;
        private bool _pendingSave = false;
        private readonly object _saveLock = new object();

        public YingYongPeiZhi Config => _config;

        public ConfigManager()
        {
            Load();
            _debounceTimer = new System.Timers.Timer(500);
            _debounceTimer.AutoReset = false;
            _debounceTimer.Elapsed += (s, e) => FlushSave();

            // 默认备份路径：桌面/EVE配置备份
            // （首次运行写入 json 的 BackupPath 字段，用户可直接改该行切换备份位置）
            if (string.IsNullOrEmpty(_config.BackupPath))
            {
                _config.BackupPath = GetBackupPath();
                Save();
            }
        }

        /// <summary>
        /// 加载配置
        /// </summary>
        public void Load()
        {
            try
            {
                if (File.Exists(ConfigFile))
                {
                    string json = File.ReadAllText(ConfigFile);
                    _config = JsonSerializer.Deserialize<YingYongPeiZhi>(json) ?? new YingYongPeiZhi();

                    // 如果 CharacterNames 有数据，同步到 JiaoSeHuanCunManager
                    if (_config.CharacterNames != null && _config.CharacterNames.Count > 0)
                    {
                        CharacterCacheManager.LoadFromDictionary(_config.CharacterNames);
                    }
                }
                else
                {
                    _config = new YingYongPeiZhi();
                }
            }
            catch (Exception)
            {
                _config = new YingYongPeiZhi();
            }
        }

        /// <summary>
        /// 保存配置（防抖：连续调用时只写一次磁盘）
        /// </summary>
        public void Save()
        {
            lock (_saveLock)
            {
                _pendingSave = true;
            }
            _debounceTimer.Stop();
            _debounceTimer.Start();
        }

        /// <summary>
        /// 立即写入磁盘（跳过防抖）
        /// </summary>
        public void FlushSave()
        {
            lock (_saveLock)
            {
                if (!_pendingSave) return;
                _pendingSave = false;
            }

            try
            {
                var charNames = CharacterCacheManager.GetAllCachedNames();
                _config.CharacterNames = charNames ?? new Dictionary<string, string>();

                string json = JsonSerializer.Serialize(_config, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(ConfigFile, json);
            }
            catch (Exception) { }
        }

        /// <summary>
        /// 获取缓存的路径
        /// </summary>
        public string GetCachedPath()
        {
            try
            {
                if (!string.IsNullOrEmpty(_config.CachedPath) && Directory.Exists(_config.CachedPath))
                    return _config.CachedPath;
            }
            catch
            {
                // 缓存路径不可用（盘符不存在、权限不足等）按"没有缓存"处理，走后续查找流程
            }
            return null;
        }

        /// <summary>
        /// 保存路径缓存
        /// </summary>
        public void SaveCachedPath(string folder)
        {
            _config.CachedPath = folder;
            Save();
        }

        /// <summary>
        /// 获取最后使用的服务器
        /// </summary>
        public string GetLastServer()
        {
            return _config.LastServer ?? "曙光服 (Infinity)";
        }

        /// <summary>
        /// 保存最后使用的服务器
        /// </summary>
        public void SaveLastServer(string server)
        {
            _config.LastServer = server;
            Save();
        }

        /// <summary>
        /// 获取星系间距查询最后使用的服务器
        /// </summary>
        public string GetXingXiServer()
        {
            return _config.XingXiServer ?? "曙光服";
        }

        /// <summary>
        /// 保存星系间距查询最后使用的服务器
        /// </summary>
        public void SaveXingXiServer(string server)
        {
            _config.XingXiServer = server;
            Save();
        }

        /// <summary>
        /// 获取所有用户备注
        /// </summary>
        public Dictionary<string, string> GetUserRemarks()
        {
            return _config.UserRemarks ?? new Dictionary<string, string>();
        }

        /// <summary>
        /// 保存单个用户备注
        /// </summary>
        public void SaveUserRemark(string userId, string remark)
        {
            if (_config.UserRemarks == null)
                _config.UserRemarks = new Dictionary<string, string>();

            if (string.IsNullOrWhiteSpace(remark))
            {
                // 如果备注为空，删除该条目
                if (_config.UserRemarks.ContainsKey(userId))
                    _config.UserRemarks.Remove(userId);
            }
            else
            {
                _config.UserRemarks[userId] = remark;
            }
            Save();
        }

        /// <summary>
        /// 获取用户备注显示名（有备注显示备注，无备注显示数字ID）
        /// </summary>
        public string GetUserDisplayName(string userId)
        {
            var remarks = GetUserRemarks();
            if (remarks != null && remarks.TryGetValue(userId, out string remark) && !string.IsNullOrWhiteSpace(remark))
                return remark;
            return userId;
        }

        /// <summary>
        /// 获取备份备注（键 = 备份文件名或备份文件夹名）
        /// </summary>
        public Dictionary<string, string> GetBackupRemarks()
        {
            return _config.BackupRemarks ?? new Dictionary<string, string>();
        }

        /// <summary>
        /// 获取单条备份备注；没有时返回空字符串
        /// </summary>
        public string GetBackupRemark(string backupName)
        {
            if (string.IsNullOrEmpty(backupName)) return "";
            var remarks = GetBackupRemarks();
            return remarks.TryGetValue(backupName, out string remark) ? (remark ?? "") : "";
        }

        /// <summary>
        /// 保存单条备份备注；内容为空则删除该条目
        /// </summary>
        public void SaveBackupRemark(string backupName, string remark)
        {
            if (string.IsNullOrEmpty(backupName)) return;

            if (_config.BackupRemarks == null)
                _config.BackupRemarks = new Dictionary<string, string>();

            if (string.IsNullOrWhiteSpace(remark))
            {
                if (_config.BackupRemarks.ContainsKey(backupName))
                    _config.BackupRemarks.Remove(backupName);
            }
            else
            {
                _config.BackupRemarks[backupName] = remark.Trim();
            }
            Save();
        }

        /// <summary>
        /// 删除单条备份备注（备份被删除时调用）
        /// </summary>
        public void RemoveBackupRemark(string backupName)
        {
            if (string.IsNullOrEmpty(backupName)) return;
            if (_config.BackupRemarks != null && _config.BackupRemarks.ContainsKey(backupName))
            {
                _config.BackupRemarks.Remove(backupName);
                Save();
            }
        }

        /// <summary>
        /// 清空所有备份备注（删除全部备份时调用）
        /// </summary>
        public void ClearBackupRemarks()
        {
            if (_config.BackupRemarks == null) return;
            if (_config.BackupRemarks.Count == 0) return;
            _config.BackupRemarks.Clear();
            Save();
        }

        /// <summary>
        /// 获取备份路径（默认桌面/EVE配置备份）
        /// 配置了 BackupPath 就用配置的（目录不存在时备份时会自动创建）
        /// </summary>
        public string GetBackupPath()
        {
            if (!string.IsNullOrEmpty(_config.BackupPath))
                return _config.BackupPath;

            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            return Path.Combine(desktop, "EVE配置备份");
        }

        /// <summary>
        /// 保存备份路径
        /// </summary>
        public void SaveBackupPath(string path)
        {
            _config.BackupPath = path;
            Save();
        }

        /// <summary>
        /// 读取隐私模式开关（持久化在 evesync_config.json 的 UsePrivacyMode）
        /// </summary>
        public bool GetPrivacyMode() => _config.UsePrivacyMode;

        /// <summary>
        /// 保存隐私模式开关
        /// </summary>
        public void SavePrivacyMode(bool enabled)
        {
            _config.UsePrivacyMode = enabled;
            Save();
        }

        /// <summary>
        /// 获取用户备注显示名（带原ID后缀，用于同步对话框）
        /// </summary>
        public string GetUserDisplayNameWithId(string userId)
        {
            var remarks = GetUserRemarks();
            if (remarks != null && remarks.TryGetValue(userId, out string remark) && !string.IsNullOrWhiteSpace(remark))
                return $"{remark} ({userId})";
            return userId;
        }
    }

    /// <summary>
    /// 应用配置数据模型
    /// </summary>
    public class YingYongPeiZhi
    {
        public string LastServer { get; set; } = "曙光服 (Infinity)";
        public string XingXiServer { get; set; } = "曙光服";
        public string CachedPath { get; set; }
        public string BackupPath { get; set; }
        public bool UseDarkMode { get; set; } = false;

        /// <summary>
        /// 隐私模式：开启后隐藏配置同步界面、遮蔽用户/角色ID与备注、角色名。
        /// 状态会记住，下次启动保持上次选择。
        /// </summary>
        public bool UsePrivacyMode { get; set; } = false;
        public Dictionary<string, string> CharacterNames { get; set; } = new Dictionary<string, string>();
        public List<Scheme> ConfigSchemes { get; set; } = new List<Scheme>();

        /// <summary>
        /// 用户备注字典 Key: 用户数字ID, Value: 备注文字
        /// </summary>
        public Dictionary<string, string> UserRemarks { get; set; } = new Dictionary<string, string>();

        /// <summary>
        /// 备份备注字典 Key: 备份文件名或备份文件夹名, Value: 备注文字
        /// </summary>
        public Dictionary<string, string> BackupRemarks { get; set; } = new Dictionary<string, string>();
    }
}