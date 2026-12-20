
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
        public const string Version = "v6.21";

        /// <summary>
        /// 更新内容（每行用 \n 换行）
        /// </summary>
        public const string ReleaseNotes =
            "   - 全新界面：采用 Desktop Glass 风格毛玻璃透明窗口（.NET 8 + WebView2），透出真实桌面背景\n" +
            "   - 全局毛玻璃：外观面板新增「卡片不透明度」滑块（0~100%，默认 35%），透光 / 背景模糊 / 主题均可调，主题偏好会记住\n" +
            "   - 全部功能迁移到新界面：配置同步（备份 / 同步 / 快捷覆盖 / 切换服务器 / 用户备注）、备份管理、配置方案管理、聊天记录、模板导入、星系间距查询、使用说明、操作日志、更新\n" +
            "   - 备份管理保留 v6.20 的备注列、同一文件多次备份、秒级时间显示\n" +
            "   - 新毛玻璃 EB 图标；侧栏底部集中放置隐私模式 / 夜间模式 / 舰船标签；移除「舰载扫描」入口\n" +
            "   - 表格与使用说明居中排版；使用说明操作步骤改为真正的两栏对齐\n" +
            "   - 保留旧版业务逻辑与 evesync_config.json 配置，旧版 EVE BOX.exe 仍可使用";

        /// <summary>
        /// 主程序标准文件名（与 csproj 的 AssemblyName 保持一致）
        /// </summary>
        public const string ExeFileName = "EVE BOX.exe";

        /// <summary>
        /// 更新日期
        /// </summary>
        public const string ReleaseDate = "2026年12月20日";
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
