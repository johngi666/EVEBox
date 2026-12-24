
namespace EVEBox.App
{
    /// <summary>
    /// 应用版本信息和更新配置
    /// </summary>
    public static class AppInfo
    {
        /// <summary>
        /// 当前版本号（发布时修改此处即可）
        /// </summary>
        public const string Version = "v6.21.1";

        /// <summary>
        /// 更新内容（每行用 \n 换行）
        /// </summary>
        public const string ReleaseNotes =
            "   - 修复：角色名缓存缺失时自动联网查询 ESI 并写回 evesync_config.json\n" +
            "   - 角色名按配置文件夹所属服务器（曙光 / 晨曦 / 国际服）的数据源查询，避免同一角色 ID 串服查到别的角色名\n" +
            "   - 角色配置文件表头新增「强制刷新角色名」按钮：忽略缓存重新查询，查询失败的角色保留原缓存名\n" +
            "   - 修正切换服务器失败时仍改写 LastServer 的问题；自动校正 LastServer 与实际配置文件夹不一致\n" +
            "   - 配置同步页移除顶部「配置同步」标题卡片\n" +
            "   - 方案管理隐藏「文件夹」列，不再显示完整路径\n" +
            "   - 还原确认框中的长路径自动换行，不再超出卡片\n" +
            "   - 外观设置去掉引擎状态文字\n" +
            "   - 其余功能与 v6.21 相同";

        /// <summary>
        /// 主程序标准文件名（与 csproj 的 AssemblyName 保持一致）
        /// </summary>
        public const string ExeFileName = "EVE BOX.exe";

        /// <summary>
        /// 更新日期
        /// </summary>
        public const string ReleaseDate = "2026年12月25日";
        /// <summary>
        /// 项目主页（Gitee）
        /// </summary>
        public const string GiteeUrl = "https://gitee.com/minisangel/EVEBox";

        /// <summary>
        /// 项目主页（GitHub）
        /// </summary>
        public const string GithubUrl = "https://github.com/johngi666/EVEBox";

        /// <summary>
        /// 远端版本检查地址列表（按顺序尝试，哪个能访问用哪个）
        /// 每组末尾那条旧名 EVESyncTool 是仓库改名期间留的备用，确认稳定后可删。
        /// </summary>
        public static readonly string[] UpdateCheckUrls =
        {
            // 1. gitee.com（国内最稳定，主源）
            "https://gitee.com/minisangel/EVEBox/raw/main/version.json",
            "https://gitee.com/minisangel/EVESyncTool/raw/main/version.json",
            // 2. cdn.jsdelivr.net（GitHub 的 CDN 镜像，国内通常可达）
            "https://cdn.jsdelivr.net/gh/johngi666/EVEBox@main/version.json",
            // 3. GitHub 原始文件与主站路径（国内不稳定）
            "https://raw.githubusercontent.com/johngi666/EVEBox/main/version.json",
            "https://github.com/johngi666/EVEBox/raw/main/version.json"
        };

        /// <summary>
        /// 发布页面 URL
        /// </summary>
        public const string ReleasesUrl = GithubUrl + "/releases/latest";
    }
}
