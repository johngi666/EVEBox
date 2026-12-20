using EVEBox.Features.ConfigSync;
using System;
using System.IO;
using System.Text.RegularExpressions;

namespace EVEBox.Features.Backup
{
    /// <summary>
    /// 一次备份/还原操作的结果。
    /// 业务层只负责干活并如实汇报，弹不弹窗、弹什么由界面层决定
    /// （这样业务逻辑才能脱离 WinForms 单独测试）。
    /// </summary>
    public readonly struct BeiFenResult
    {
        public bool Success { get; }
        public string Message { get; }
        public string Path { get; }

        private BeiFenResult(bool succeeded, string message, string path)
        {
            Success = succeeded;
            Message = message;
            Path = path;
        }

        public static BeiFenResult Ok(string path, string message = null)
            => new BeiFenResult(true, message, path);

        public static BeiFenResult Fail(string message)
            => new BeiFenResult(false, message, null);
    }

    /// <summary>
    /// 备份/还原的纯业务逻辑：只碰文件系统，不弹任何窗，因此可以单独写单元测试。
    ///
    /// 原先这些判断和文件操作都写在 BeiFenService 里、和弹窗混在一起，
    /// 想测就得先起一个 WinForms 消息循环，实际等于没法测。
    /// BeiFenService 现在退化成「先问一句 → 调这里 → 再提示一句」的薄壳。
    /// </summary>
    public class BackupCore
    {
        /// <summary>
        /// 还原该项之前，是否必须要求用户关闭 EVE 客户端。
        ///
        /// 单个文件备份（某一角色 / 某一账户的 .dat）只覆盖那一个文件，
        /// 用户当前登录的往往是别的角色，那个文件根本没被占用，
        /// 所以不强制关客户端，直接还原即可。
        ///
        /// 整个文件夹备份会覆盖全部配置，仍要求关闭客户端。
        /// </summary>
        public static bool RequiresClientClosed(BackupItem item)
            => item != null && !item.IsFile;

        /// <summary>
        /// 备份整个配置文件夹到 backupBasePath，返回新建的备份目录路径。
        /// </summary>
        /// <param name="currentFolder">当前生效的配置文件夹</param>
        /// <param name="backupAction">真正的目录备份动作（由调用方注入，便于测试）</param>
        /// <param name="backupBasePath">备份根目录</param>
        public BeiFenResult BackupWholeFolder(
            string currentFolder,
            Func<string, string> backupAction,
            string backupBasePath)
        {
            if (string.IsNullOrEmpty(currentFolder) || !Directory.Exists(currentFolder))
                return BeiFenResult.Fail("请先选择有效的EVE配置文件夹");

            if (backupAction == null)
                return BeiFenResult.Fail("内部错误：备份动作未提供");

            try
            {
                string path = backupAction(backupBasePath);
                if (string.IsNullOrEmpty(path))
                    return BeiFenResult.Fail("备份未生成结果");

                return BeiFenResult.Ok(path);
            }
            catch (Exception ex)
            {
                return BeiFenResult.Fail(ex.Message);
            }
        }

        /// <summary>
        /// 备份单个文件到 backupBasePath 下，返回备份文件路径。
        ///
        /// 同一角色 / 账号允许多次备份：文件名 = 原名 + _yyyyMMdd_HHmmss + 原扩展名，
        /// 同一秒内重复备份再追加 _2、_3…，不再覆盖已有备份。
        /// </summary>
        public BeiFenResult BackupSingleFile(string filePath, string backupBasePath, DateTime? beiFenShiJian = null)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                return BeiFenResult.Fail("文件不存在");

            try
            {
                if (!Directory.Exists(backupBasePath))
                    Directory.CreateDirectory(backupBasePath);

                string yuanMing = Path.GetFileName(filePath);
                string mingWuKuoZhan = Path.GetFileNameWithoutExtension(yuanMing);
                string kuoZhan = Path.GetExtension(yuanMing);
                string shiJian = (beiFenShiJian ?? DateTime.Now).ToString("yyyyMMdd_HHmmss");

                string targetPath = Path.Combine(backupBasePath, $"{mingWuKuoZhan}_{shiJian}{kuoZhan}");
                int xuHao = 2;
                while (File.Exists(targetPath))
                {
                    targetPath = Path.Combine(backupBasePath, $"{mingWuKuoZhan}_{shiJian}_{xuHao}{kuoZhan}");
                    xuHao++;
                }

                File.Copy(filePath, targetPath, true);

                // 备份时间以"刚备份"为准，便于在列表里按时间排序
                File.SetLastWriteTime(targetPath, DateTime.Now);

                return BeiFenResult.Ok(targetPath);
            }
            catch (Exception ex)
            {
                return BeiFenResult.Fail(ex.Message);
            }
        }

        /// <summary>
        /// 由备份文件名还原出游戏配置的原文件名。
        /// 新格式 core_char_123_20261216_041500.dat（或带 _2 序号）→ core_char_123.dat；
        /// 旧格式 core_char_123.dat 原样返回；其他文件名也原样返回。
        /// </summary>
        public static string JieXiYuanShiWenJianMing(string beiFenWenJianMing)
        {
            if (string.IsNullOrEmpty(beiFenWenJianMing)) return beiFenWenJianMing;

            string ming = Path.GetFileNameWithoutExtension(beiFenWenJianMing);
            string kuoZhan = Path.GetExtension(beiFenWenJianMing);

            Match m = Regex.Match(ming,
                @"^(core_(?:user|char)_\d+)(?:_\d{8}_\d{6}(?:_\d+)?)?$",
                RegexOptions.IgnoreCase);

            if (m.Success)
                return m.Groups[1].Value + kuoZhan;

            return beiFenWenJianMing;
        }

        /// <summary>
        /// 从备份还原到目标文件夹（覆盖同名内容）。
        /// </summary>
        /// <param name="item">要还原的备份项</param>
        /// <param name="targetFolder">还原目标文件夹</param>
        /// <param name="copyDirectory">目录复制动作（由调用方注入，便于测试）</param>
        public BeiFenResult Restore(BackupItem item, string targetFolder, Action<string, string> copyDirectory)
        {
            if (item == null)
                return BeiFenResult.Fail("没有选择备份项");

            if (string.IsNullOrEmpty(targetFolder) || !Directory.Exists(targetFolder))
                return BeiFenResult.Fail("请先选择目标文件夹");

            try
            {
                if (item.IsFile)
                {
                    // 备份文件名可能带时间戳后缀，还原时必须写回游戏认的原名
                    string yuanMing = JieXiYuanShiWenJianMing(item.Name);
                    File.Copy(item.Path, Path.Combine(targetFolder, yuanMing), true);
                }
                else
                {
                    if (copyDirectory == null)
                        return BeiFenResult.Fail("内部错误：目录复制动作未提供");

                    copyDirectory(item.Path, targetFolder);
                }

                return BeiFenResult.Ok(targetFolder);
            }
            catch (Exception ex)
            {
                return BeiFenResult.Fail(DescribeRestoreFailure(item, ex));
            }
        }

        /// <summary>
        /// 还原失败的提示文案。
        ///
        /// 单文件还原不再要求关闭客户端，但如果目标文件恰好被正在运行的那个
        /// 客户端占用，File.Copy 会抛 IOException / UnauthorizedAccessException，
        /// 直接把这句英文系统异常甩给用户没有意义，这里换成能照着做的中文提示。
        /// 其他情况（含整个文件夹还原）保持原始异常信息。
        /// </summary>
        public static string DescribeRestoreFailure(BackupItem item, Exception ex)
        {
            if (item != null && item.IsFile &&
                (ex is IOException || ex is UnauthorizedAccessException))
            {
                return "文件正被占用，可能该角色的客户端正在运行。\n" +
                       "请先退出对应客户端，或切换到别的角色后再还原。";
            }

            return ex?.Message ?? "未知错误";
        }
    }
}
