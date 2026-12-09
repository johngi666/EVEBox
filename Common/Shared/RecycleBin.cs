using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.VisualBasic.FileIO;

namespace EVEBox.Common.Shared
{
    /// <summary>
    /// 删除文件的统一出口。
    ///
    /// 项目规则：删除文件必须走回收站，禁止永久删除（见交接文档「操作规则」第 1 条）。
    /// 用户数据（备份等）尤其不能直接抹掉，误删要能捞回来。
    ///
    /// 注意：仅用于「用户数据 / 用户可见的文件」。
    /// 程序自己的临时文件（下载残留、解包中间体）不属于此列，仍用 File.Delete 立即清理，
    /// 否则回收站会被临时垃圾塞满。
    /// </summary>
    public static class RecycleBin
    {
        /// <summary>
        /// 把文件或目录送进回收站（目录连同内容一起）。
        /// 目标不存在时按「无需删除」处理，直接返回成功。
        /// </summary>
        /// <param name="path">文件或目录的完整路径</param>
        /// <param name="error">失败原因；成功时为 null</param>
        /// <returns>是否已成功送进回收站</returns>
        public static bool ShanChu(string path, out string error)
        {
            error = null;

            if (string.IsNullOrWhiteSpace(path))
            {
                error = "路径为空";
                return false;
            }

            try
            {
                if (Directory.Exists(path))
                {
                    FileSystem.DeleteDirectory(
                        path,
                        UIOption.OnlyErrorDialogs,
                        RecycleOption.SendToRecycleBin);
                }
                else if (File.Exists(path))
                {
                    FileSystem.DeleteFile(
                        path,
                        UIOption.OnlyErrorDialogs,
                        RecycleOption.SendToRecycleBin);
                }
                else
                {
                    // 本来就不存在，视为已完成
                    return true;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }

            // 回收站不可用（被组策略禁用、卷未启用回收站等）时系统会静默跳过，
            // 这里以「目标是否真的消失」作为最终判据，避免误报成功。
            if (Directory.Exists(path) || File.Exists(path))
            {
                error = "未能移入回收站（可能该磁盘的回收站已禁用）";
                return false;
            }

            return true;
        }

        /// <summary>
        /// 把文件或目录送进回收站；失败时返回 false 并给出原因，同时记录一条日志。
        /// </summary>
        public static bool ShanChu(string path, out string error, Action<string, string> log)
        {
            bool succeeded = ShanChu(path, out error);
            if (!succeeded)
            {
                log?.Invoke("删除", error);
            }
            return succeeded;
        }

        #region 批量删除

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd;
            public uint wFunc;
            public string pFrom;
            public string pTo;
            public ushort fFlags;
            [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            public string lpszProgressTitle;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int SHFileOperation(ref SHFILEOPSTRUCT lpFileOp);

        private const uint FO_DELETE = 0x0003;

        // 允许撤销（进回收站）+ 不弹确认 + 不显示进度界面 + 不弹错误界面 + 不确认建目录
        private const ushort FOF_ALLOWUNDO = 0x0040;
        private const ushort FOF_NOCONFIRMATION = 0x0010;
        private const ushort FOF_SILENT = 0x0004;
        private const ushort FOF_NOERRORUI = 0x0400;
        private const ushort FOF_NOCONFIRMMKDIR = 0x0200;

        /// <summary>
        /// 批量送回收站：用**一次** SHFileOperation 处理一整批，而不是逐个调用。
        ///
        /// 为什么要批量：逐个调用时每个文件都要走一遍 shell 的 COM 编组，
        /// 实测清理几千个日志文件会卡住几十秒到几分钟（界面完全无响应）。
        /// 合成一次调用后同样的量级只需几秒。
        ///
        /// 只返回整体成败（系统不给逐文件结果）。需要逐文件原因时，
        /// 调用方应把失败的这一批拆开逐个重试（ChatLogCleanupCore 就这么做）。
        /// </summary>
        /// <param name="paths">一批文件或目录的完整路径</param>
        /// <param name="error">整体失败原因；成功时为 null</param>
        public static bool ShanChuPiLiang(IReadOnlyList<string> paths, out string error)
        {
            error = null;

            if (paths == null || paths.Count == 0) return true;

            // pFrom 要求「每个路径以 \0 结尾，整串再以一个 \0 收尾」，即双 NUL
            var sb = new StringBuilder();
            int jiShu = 0;
            foreach (string p in paths)
            {
                if (string.IsNullOrWhiteSpace(p)) continue;
                if (!File.Exists(p) && !Directory.Exists(p)) continue;   // 已经不在了就不提交
                sb.Append(p).Append('\0');
                jiShu++;
            }

            if (jiShu == 0) return true;

            sb.Append('\0');

            var op = new SHFILEOPSTRUCT
            {
                wFunc = FO_DELETE,
                pFrom = sb.ToString(),
                fFlags = (ushort)(FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT |
                                  FOF_NOERRORUI | FOF_NOCONFIRMMKDIR)
            };

            try
            {
                int hr = SHFileOperation(ref op);

                if (hr != 0)
                {
                    error = $"批量删除返回错误码 0x{hr:X}";
                    return false;
                }

                if (op.fAnyOperationsAborted)
                {
                    error = "批量删除被中止";
                    return false;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }

            return true;
        }

        #endregion
    }
}
