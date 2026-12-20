using EVEBox.Features.Backup;
using EVEBox.Common.ServerStatus;
using EVEBox.Features.Update;
using EVEBox.Common.Shared;
using EVEBox.Features.ShipTags;
using EVEBox.App;
using EVEBox.Common.Config;
using EVEBox.Features.ConfigScheme;
using EVEBox.Features.ConfigSync;
using EVEBox.OtherTools;
using EVEBox.OtherTools.ChatLog;
using EVEBox.OtherTools.TemplateImport;
using EVEBox.OtherTools.ConfigSchemeImport;
using EVEBox.OtherTools.SystemDistance;
using EVEBox.OtherTools.PlantingTemplate;
using EVEBox.OtherTools.FittingPlan;
using EVEBox.OtherTools.OverviewTemplate;
using EVEBox.Features.Logging;
using EVEBox.Common.FolderLocator;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;



namespace EVEBox.App
{
    public partial class MainForm : Form
    {
        private readonly ConfigManager _configManager;
        private readonly LogService _logService;
        private readonly ConfigFolderService _folderService;
        private readonly FileListRefreshService _fileListRefreshService;
        private readonly FileListService _fileListService;
        private readonly BackupService _backupService;
        private readonly SyncService _syncService;
        private readonly GridHandler _dataGridViewHandler;
        private readonly ServerStatusManager _serverStatusManager;
        private readonly UpdateDownloader _updateDownloader;
        private readonly UpdateService _updateService;

        private readonly LeftPanelBuilder _leftPanel;
        private readonly RightPanelBuilder _rightPanel;
        private readonly TitleBarBuilder _titleBarBuilder;
        private readonly ConfigSchemeView _schemeView;

        // ===== 标签页内容区 =====
        private readonly Panel _contentHost = new Panel();
        private readonly Panel _panelSync = new Panel();
        private readonly Panel _panelBackup = new Panel();
        private readonly Panel _panelScheme = new Panel();
        private readonly Panel _panelHelp = new Panel();
        private readonly Panel _panelLog = new Panel();
        private readonly Panel _panelUpdate = new Panel();
        private readonly Panel _panelTools = new Panel();

        // ===== 其他工具二级导航：7 个内容子面板 =====
        private readonly Panel _panelLogViewer = new Panel();       // 查看聊天记录
        private readonly Panel _panelConfigImport = new Panel();    // 配置方案导入
        private readonly Panel _panelPiImport = new Panel();        // 种菜模板导入
        private readonly Panel _panelFittingImport = new Panel();   // 装配方案导入
        private readonly Panel _panelJumpDistance = new Panel();    // 星系间距查询
        private readonly Panel _panelJianZaiSaoMiao = new Panel();  // 舰载扫描
        private readonly Panel _panelOverviewImport = new Panel();  // 总览模板导入
        private readonly List<Button> _toolButtons = new List<Button>();
        private readonly List<Panel> _toolPanels = new List<Panel>();

        /// <summary>当前选中的「其他工具」二级项（构建界面时会先设默认项，仅记状态不加载）</summary>
        private int _toolIndex;
        private readonly ChatLogView _chatLogView;                    // 查看聊天记录
        private readonly ConfigSchemeImportView _configImportView;    // 配置方案导入
        private readonly SystemDistanceView _systemDistanceView;      // 星系间距查询
        private readonly PlantingTemplateView _plantingTemplateView;  // 种菜模板导入
        private readonly FittingPlanView _fittingPlanView;            // 装配方案导入
        private readonly OverviewTemplateView _overviewTemplateView;  // 总览模板导入

        // 配置同步标签控件
        private readonly ComboBox _cmbServer = new ComboBox();
        private readonly Button _btnOpenFolder = new Button();
        private readonly Button _btnLoadDefault = new Button();
        private readonly Button _btnSelectFolder = new Button();
        private readonly Button _btnSync = new Button();

        // 更新标签控件
        private readonly Button _btnCheckUpdate = new Button();
        private readonly Button _btnGithub = new Button();
        private readonly Button _btnGitee = new Button();

        // 共享 HttpClient：开启 GZip/Deflate 自动解压（星系数据等接口可能压缩传输）；
        // 超时放宽到 60 秒：大响应下载慢时 15 秒容易误杀，需要更短超时的调用方自行用 CancellationTokenSource 控制。
        private static readonly HttpClient _httpClient = new HttpClient(new HttpClientHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate
        })
        {
            Timeout = TimeSpan.FromSeconds(60)
        };
        private string _currentServer = "曙光服 (Infinity)";
        private string _currentFolder;

        private List<UserFileItem> _userFileItems = new List<UserFileItem>();
        private List<CharacterFileItem> _charFileItems = new List<CharacterFileItem>();
        private List<BackupItem> _backupItems = new List<BackupItem>();

        private RichTextBox _rtbLog;
        private System.Windows.Forms.Timer _logRefreshTimer;
        private int _lastLogCount;

        // 运行期间检查更新（每分钟一次，最多 10 次后停止）
        private readonly System.Windows.Forms.Timer _updateCheckTimer;
        private int _updateCheckCount = 1; // 启动立即检查算第 1 次

        public string CurrentFolder => _currentFolder;

        public MainForm()
        {
            _configManager = new ConfigManager();
            _currentServer = _configManager.GetLastServer();

            _logService = new LogService();

            // 启动第一条就记下当前服务器：操作日志里最需要看到的就是「在用哪个服的配置」，
            // 否则后面一串记录不知道是在操作什么。
            // 配置目录路径在这一刻可能还没查出来（自动查找随后才跑），
            // 查到后由「加载配置文件 - 成功」补齐。
            _logService.Log("程序启动", "服务器", _currentServer);

            // 内置模板已编进 exe：首次运行（或文件缺失/损坏）时释放到 文档\EVE\templates
            BuiltInTemplateResource.QueBaoDaoChu(BuiltInTemplateResource.MoBanGenMuLu, _logService.Log);

            // 旧版本残留在程序目录的 templates 换位置后就没用了，顺手送回收站
            BuiltInTemplateResource.QingLiJiuMuLu(_logService.Log);

            // 模板模块目录英文化后改了名，老用户的 文档\EVE\templates 下会留着旧中文目录、
            // 与新目录并排出现重复模板；只清理「全是内置原件」的，含自加文件的保留
            BuiltInTemplateResource.QingLiJiuMoKuaiMuLu(_logService.Log);

            _systemDistanceView = new SystemDistanceView(_httpClient, _configManager);

            _chatLogView = new ChatLogView(_logService.Log);
            _configImportView = new ConfigSchemeImportView(_configManager, _logService.Log);
            _plantingTemplateView = new PlantingTemplateView();
            _fittingPlanView = new FittingPlanView();
            _overviewTemplateView = new OverviewTemplateView();

            ConfigFolderFinder folderFinder = new ConfigFolderFinder(ServerInfo.ToKeywordMap(), _logService.Log, null);

            _updateDownloader = new UpdateDownloader(_httpClient);
            _updateService = new UpdateService(_httpClient, _updateDownloader, _logService.Log, this);

            _fileListService = new FileListService(
                _httpClient,
                _currentServer,
                _logService.Log,
                null
            );

            FileSyncManager fileSyncManager = new FileSyncManager();

            _fileListRefreshService = new FileListRefreshService(
                _fileListService,
                _configManager,
                _logService,
                () => _currentFolder,
                action => action.Invoke()
            );

            _folderService = new ConfigFolderService(
                _configManager,
                folderFinder,
                _logService,
                async (folder) => await LoadConfigFilesAsync(folder)
            );
            _folderService.SetCurrentServer(_currentServer);

            _backupService = new BackupService(
                fileSyncManager,
                _logService,
                _configManager,
                () => _currentFolder,
                action => action.Invoke(),
                () => RefreshBackupList(),
                () => { _ = RefreshFileListAsync(); }
            );

            _syncService = new SyncService(
                fileSyncManager,
                null,
                _logService.Log
            );

            _serverStatusManager = new ServerStatusManager(_httpClient, _currentFolder, _logService.Log);

            _dataGridViewHandler = new GridHandler(
                _backupService,
                _syncService,
                () => _currentFolder,
                (item) => ShowUserSyncDialog((UserFileItem)item),
                (item) => ShowCharSyncDialog((CharacterFileItem)item)
            );

            _leftPanel = new LeftPanelBuilder();
            _rightPanel = new RightPanelBuilder();
            _titleBarBuilder = new TitleBarBuilder(this);
            _schemeView = new ConfigSchemeView(msg => _logService.Log(msg));

            InitializeComponent();

            // 加载并应用上次的主题模式（保存于 evesync_config.json 的 UseDarkMode）
            ThemeManager.SetDarkMode(_configManager.Config.UseDarkMode);
            ThemeManager.ThemeChanged += ApplyTheme;
            ApplyTheme(ThemeManager.IsDarkMode);

            // 隐私模式：只恢复状态，界面应用放到构造函数末尾（那时控件才齐全）
            PrivacyMode.SetEnabled(_configManager.GetPrivacyMode());
            _titleBarBuilder.PrivacyToggled += () =>
            {
                PrivacyMode.Toggle();
                _configManager.SavePrivacyMode(PrivacyMode.Enabled);
                ApplyPrivacyMode();
                _logService.Log("隐私模式", PrivacyMode.Enabled ? "开启" : "关闭", "");
            };
            PrivacyMode.EnabledChanged += _ => _titleBarBuilder.SetPrivacyState(PrivacyMode.Enabled);
            _titleBarBuilder.SetPrivacyState(PrivacyMode.Enabled);

            _serverStatusManager.SetStatusLabels(
                _leftPanel.LblInfinityStatus,
                _leftPanel.LblSerenityStatus,
                _leftPanel.LblTranquilityStatus
            );

            // 先设定下拉框选中项，再绑定事件。
            // 顺序反了会出事：设置 SelectedItem 会触发 SelectedIndexChanged，
            // 于是启动时先整跑一遍「切换服务器」流程，紧接着自动查找又跑一遍
            //（日志里那套「快速查找 → 加载配置 → 切换服务器」会重复两次）。
            _cmbServer.SelectedItem = _currentServer;

            BindEvents();

            // 「程序启动」日志已在构造函数开头记过（带服务器名），这里不再重复
            _ = AutoFindFolderAsync();
            _serverStatusManager.Start();

            // 启动时立即检查一次，之后每分钟再查（网络不稳定时尽快捕获到新版本）
            _updateCheckTimer = new System.Windows.Forms.Timer();
            _updateCheckTimer.Interval = 60 * 1000;
            _updateCheckTimer.Tick += async (s, e) =>
            {
                // 检测满 10 次后停止，直到下次启动
                if (_updateCheckCount >= 10)
                {
                    _updateCheckTimer.Stop();
                    return;
                }
                _updateCheckCount++;
                await _updateService.CheckForUpdatesAsync();
            };
            _updateCheckTimer.Start();
            _ = _updateService.CheckForUpdatesAsync();

            // 控件齐全后应用一次隐私模式（若上次是开启状态，启动即处于保护态）
            ApplyPrivacyMode();
        }

        private void InitializeComponent()
        {
            this.Text = "EVE BOX";
            this.Size = new Size(950, 588);
            this.MinimumSize = new Size(950, 588);
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = Color.FromArgb(240, 248, 255);

            // 注意：WinForms 按 Controls 逆序处理停靠——标题栏必须最后添加，
            // 否则 Dock=Fill 的内容区先占满全屏，标题栏会覆盖在内容区顶部
            BuildTabPanels();

            TableLayoutPanel mainContainer = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Color.Transparent,
                Margin = new Padding(15, 0, 15, 0),
                Location = new Point(0, 35)
            };
            mainContainer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 180));
            mainContainer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            mainContainer.Controls.Add(_leftPanel.Build(), 0, 0);
            mainContainer.Controls.Add(_contentHost, 1, 0);

            this.Controls.Add(mainContainer);
            this.Controls.Add(_titleBarBuilder.Build());
            _leftPanel.BtnTheme.Click += BtnTheme_Click;
            _leftPanel.BtnShipTag.Click += BtnShipTag_Click;

            // ★★★ 标签切换 ★★★
            _leftPanel.TabSelected += OnTabSelected;
            ShowTab(LeftPanelBuilder.TabSync);

            this.FormClosing += (s, e) =>
            {
                _serverStatusManager?.Stop();
                _updateCheckTimer?.Stop();
                _configManager.FlushSave(); // 确保防抖中的配置（如新加的配置方案）写入磁盘
            };
        }

        /// <summary>
        /// 构建 7 个标签页内容面板
        /// </summary>
        private void BuildTabPanels()
        {
            // ===== 配置同步：顶部工具条 + 用户/角色表格 =====
            _panelSync.Dock = DockStyle.Fill;
            _panelSync.BackColor = Color.White;

            FlowLayoutPanel syncTop = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 44,
                Padding = new Padding(6, 3, 6, 3),
                BackColor = Color.FromArgb(248, 250, 252)
            };

            Label lblServer = new Label
            {
                Text = "服务器:",
                AutoSize = true,
                Font = new Font("Microsoft YaHei", 12, FontStyle.Bold),
                ForeColor = Color.FromArgb(70, 130, 180),
                Margin = new Padding(0, 13, 0, 0)
            };
            syncTop.Controls.Add(lblServer);

            _cmbServer.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbServer.Font = new Font("Microsoft YaHei", 10);
            _cmbServer.Size = new Size(150, 36);
            _cmbServer.Margin = new Padding(0, 10, 10, 0);
            _cmbServer.Items.AddRange(new object[] { "曙光服 (Infinity)", "晨曦服 (Serenity)", "国际服 (Tranquility)" });
            syncTop.Controls.Add(_cmbServer);

            syncTop.Controls.Add(CreateTabButton(_btnOpenFolder, "未识别到可用配置", Color.FromArgb(70, 130, 180), Color.White, 150));
            syncTop.Controls.Add(CreateTabButton(_btnLoadDefault, "默认配置路径", Color.FromArgb(70, 130, 180), Color.White, 110));
            syncTop.Controls.Add(CreateTabButton(_btnSelectFolder, "手动选择文件夹", Color.FromArgb(70, 130, 180), Color.White, 120));
            syncTop.Controls.Add(CreateTabButton(_btnSync, "快捷覆盖", Color.FromArgb(50, 205, 50), Color.White, 100));

            // ★★★ Dock 逆序规则：先放 Top 内容，后放 Top 工具条（否则工具条盖住内容）★★★
            // 框体高度减小：同步面板固定高度，不再占满整个标签页
            Panel syncPanel = _rightPanel.BuildSyncPanel();
            syncPanel.Dock = DockStyle.Top;
            syncPanel.Height = 505;
            _panelSync.Controls.Add(syncPanel);
            _panelSync.Controls.Add(syncTop);

            // ===== 备份管理：顶部按钮 + 备份表格 =====
            _panelBackup.Dock = DockStyle.Fill;
            _panelBackup.BackColor = Color.White;

            // 顶部操作条：左右分布（同配置方案页布局/参数，仅颜色保留备份页原色）
            Panel backupTop = new Panel
            {
                Dock = DockStyle.Top,
                Height = 50,
                BackColor = Color.White,
                Padding = new Padding(10, 8, 10, 8)
            };

            // 左侧：备份当前配置（参数对齐配置方案页按钮，颜色保留原绿色，事件直接绑定）
            Button btnBackupNow = new Button
            {
                Text = "💾 备份当前配置",
                Size = new Size(150, 34),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(50, 205, 50),
                ForeColor = Color.White,
                Font = new Font("Microsoft YaHei", 9, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Dock = DockStyle.Left
            };
            btnBackupNow.FlatAppearance.BorderSize = 0;
            btnBackupNow.Click += (s, e) => _backupService.PerformBackup();

            // 右侧：删除所有备份（参数对齐配置方案页按钮，颜色保留原橙色，事件直接绑定）
            Button btnDeleteAll = new Button
            {
                Text = "🗑️ 删除所有备份",
                Size = new Size(150, 34),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(255, 69, 0),
                ForeColor = Color.White,
                Font = new Font("Microsoft YaHei", 9, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Dock = DockStyle.Right
            };
            btnDeleteAll.FlatAppearance.BorderSize = 0;
            btnDeleteAll.Click += (s, e) => _backupService.DeleteAllBackups();

            // ★★★ Dock 逆序：标题 Fill 最先 Add，按钮 Left/Right 后停靠（标题居中填两按钮间）★★★
            backupTop.Controls.Add(_rightPanel.LblBackupTitle);
            backupTop.Controls.Add(btnBackupNow);
            backupTop.Controls.Add(btnDeleteAll);

            // ★★★ Dock 逆序规则：先放 Top 内容，后放 Top 工具条 ★★★
            // 框体高度减小：备份面板固定高度，不再占满整个标签页
            Panel backupPanel = _rightPanel.BuildBackupPanel();
            backupPanel.Dock = DockStyle.Top;
            backupPanel.Height = 495;
            _panelBackup.Controls.Add(backupPanel);
            _panelBackup.Controls.Add(backupTop);

            // ===== 配置方案：UserControl 嵌入 =====
            _panelScheme.Dock = DockStyle.Fill;
            _panelScheme.BackColor = Color.White;
            // ★★★ 外层不再设 Padding：按钮条与备份页一样贴边；列表框体的左右下边距在 PeiZhiFangAnView 内单独处理 ★★★
            _schemeView.Dock = DockStyle.Fill;
            _schemeView.OnSchemesChanged += async () => await RefreshFileListAsync();
            _panelScheme.Controls.Add(_schemeView);

            // ===== 使用说明：RichTextBox 显示说明文本 =====
            _panelHelp.Dock = DockStyle.Fill;
            _panelHelp.BackColor = Color.White;
            _panelHelp.Padding = new Padding(10);

            RichTextBox rtbHelp = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                Font = new Font("Microsoft YaHei", 9),
                BackColor = Color.FromArgb(248, 248, 248),
                BorderStyle = BorderStyle.Fixed3D
            };
            rtbHelp.Text = EVEBox.Common.Shared.HelpText.Content;

            // 标题「EVE BOX 使用说明」单独放大两号（小五 9pt → 小四 12pt）并加粗
            string bangZhuBiaoTi = "EVE BOX 使用说明";
            int biaoTiQiDian = rtbHelp.Text.IndexOf(bangZhuBiaoTi, StringComparison.Ordinal);
            if (biaoTiQiDian >= 0)
            {
                rtbHelp.Select(biaoTiQiDian, bangZhuBiaoTi.Length);
                rtbHelp.SelectionFont = new Font(
                    rtbHelp.Font.FontFamily, rtbHelp.Font.Size + 3, FontStyle.Bold);
                rtbHelp.SelectionStart = 0;
                rtbHelp.SelectionLength = 0;
            }

            _panelHelp.Controls.Add(rtbHelp);

            // ===== 操作日志：RichTextBox + 定时刷新 =====
            _panelLog.Dock = DockStyle.Fill;
            _panelLog.BackColor = Color.White;
            _panelLog.Padding = new Padding(10);

            _rtbLog = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                Font = new Font("Consolas", 9),
                BackColor = Color.FromArgb(248, 248, 248),
                BorderStyle = BorderStyle.Fixed3D
            };
            _panelLog.Controls.Add(_rtbLog);

            _logRefreshTimer = new System.Windows.Forms.Timer();
            _logRefreshTimer.Interval = 500;
            _logRefreshTimer.Tick += (s, e) => AppendNewLogs();
            _logRefreshTimer.Start();

            // ===== 更新：检查更新 + GitHub + Gitee =====
            _panelUpdate.Dock = DockStyle.Fill;
            _panelUpdate.BackColor = Color.White;

            FlowLayoutPanel updatePanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 60,
                Padding = new Padding(10, 12, 10, 10),
                BackColor = Color.White
            };
            updatePanel.Controls.Add(CreateTabButton(_btnCheckUpdate, "🔍 检查更新", Color.FromArgb(70, 130, 180), Color.White, 120));
            updatePanel.Controls.Add(CreateTabButton(_btnGithub, "🐙 GitHub", Color.FromArgb(36, 41, 46), Color.White, 110));
            updatePanel.Controls.Add(CreateTabButton(_btnGitee, "🚩 Gitee", Color.FromArgb(199, 29, 35), Color.White, 100));

            // 版本信息（当前版本/更新内容/更新日期）
            RichTextBox rtbVersion = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                Font = new Font("Microsoft YaHei", 10),
                BackColor = Color.White,
                BorderStyle = BorderStyle.None
            };
            rtbVersion.Text =
                $"当前版本：{AppInfo.Version}\n\n" +
                "更新内容：\n" +
                $"{AppInfo.ReleaseNotes}\n\n" +
                $"更新日期：{AppInfo.ReleaseDate}";

            // ★★★ Dock 逆序规则：先放 Fill 内容，后放 Top 按钮条 ★★★
            _panelUpdate.Controls.Add(rtbVersion);
            _panelUpdate.Controls.Add(updatePanel);

            // ===== 其他工具：二级导航（左窄列表 + 右内容区） =====
            _panelTools.Dock = DockStyle.Fill;
            _panelTools.BackColor = Color.FromArgb(245, 245, 250);
            _panelTools.Padding = new Padding(10);

            string[] toolNames = new[]
            {
                "查看聊天记录", "配置方案导入", "种菜模板导入", "装配方案导入",
                "总览模板导入", "星系间距查询", "舰载扫描",
            };
            Panel[] toolPanels = new[]
            {
                _panelLogViewer, _panelConfigImport, _panelPiImport, _panelFittingImport,
                _panelOverviewImport, _panelJumpDistance, _panelJianZaiSaoMiao,
            };

            // 右侧 7 个内容子面板（已实现的挂上对应视图，其余先占位）
            for (int i = 0; i < toolPanels.Length; i++)
            {
                toolPanels[i].Dock = DockStyle.Fill;
                toolPanels[i].BackColor = Color.White;
                toolPanels[i].Visible = false;
                if (toolPanels[i] == _panelJumpDistance)
                    toolPanels[i].Controls.Add(_systemDistanceView);
                else if (toolPanels[i] == _panelLogViewer)
                    toolPanels[i].Controls.Add(_chatLogView);
                else if (toolPanels[i] == _panelConfigImport)
                    toolPanels[i].Controls.Add(_configImportView);
                else if (toolPanels[i] == _panelPiImport)
                    toolPanels[i].Controls.Add(_plantingTemplateView);
                else if (toolPanels[i] == _panelFittingImport)
                    toolPanels[i].Controls.Add(_fittingPlanView);
                else if (toolPanels[i] == _panelOverviewImport)
                    toolPanels[i].Controls.Add(_overviewTemplateView);
                else
                    toolPanels[i].Controls.Add(CreatePlaceholderLabel(
                        $"{toolNames[i]}开发中…\n\n有bug或者建议请游戏内邮件联系：曙光服-醉晚月\n\n欢迎投喂QAQ"));
            }
            _toolPanels.AddRange(toolPanels);

            // 左侧窄列表
            Panel toolsNav = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(251, 251, 252),
                BorderStyle = BorderStyle.FixedSingle,
                Padding = new Padding(6),
                Margin = new Padding(0)
            };
            FlowLayoutPanel navList = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                BackColor = Color.Transparent
            };
            for (int i = 0; i < toolNames.Length; i++)
            {
                int idx = i;
                Button btn = new Button
                {
                    Text = $" {toolNames[i]}",
                    Width = 100,
                    Height = 38,
                    FlatStyle = FlatStyle.Flat,
                    BackColor = Color.Transparent,
                    ForeColor = Color.FromArgb(98, 106, 115),
                    Font = new Font("Microsoft YaHei", 9),
                    Cursor = Cursors.Hand,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Margin = new Padding(0, 0, 0, 4)
                };
                btn.FlatAppearance.BorderSize = 0;
                btn.Click += (s, e) => SelectTool(idx);
                _toolButtons.Add(btn);
                navList.Controls.Add(btn);
            }
            toolsNav.Controls.Add(navList);

            // 右侧内容容器
            Panel toolsContent = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0)
            };
            foreach (var p in toolPanels) toolsContent.Controls.Add(p);

            // 左窄列表 + 右内容区 布局
            TableLayoutPanel toolsLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Color.Transparent,
                Margin = new Padding(0)
            };
            toolsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 118));
            toolsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            toolsLayout.Controls.Add(toolsNav, 0, 0);
            toolsLayout.Controls.Add(toolsContent, 1, 0);

            _panelTools.Controls.Add(toolsLayout);

            // 默认选中第一项（查看日志）
            SelectTool(0);

            _contentHost.Dock = DockStyle.Fill;
            _contentHost.BackColor = Color.White;

            _contentHost.Controls.AddRange(new Control[]
            {
                _panelSync, _panelBackup, _panelScheme, _panelHelp, _panelLog, _panelUpdate, _panelTools
            });
        }

        /// <summary>
        /// 标签切换：只显示当前标签面板
        /// </summary>
        private void OnTabSelected(int index)
        {
            ShowTab(index);
        }

        private void ShowTab(int index)
        {
            // ★★★ 切换时挂起布局，避免表格/工具条重新排布产生刷新闪烁动画 ★★★
            _contentHost.SuspendLayout();
            _panelSync.Visible = index == LeftPanelBuilder.TabSync;
            _panelBackup.Visible = index == LeftPanelBuilder.TabBackup;
            _panelScheme.Visible = index == LeftPanelBuilder.TabScheme;
            _panelHelp.Visible = index == LeftPanelBuilder.TabHelp;
            _panelLog.Visible = index == LeftPanelBuilder.TabLog;
            _panelUpdate.Visible = index == LeftPanelBuilder.TabUpdate;
            _panelTools.Visible = index == LeftPanelBuilder.TabTools;
            _contentHost.ResumeLayout();

            // 进入「其他工具」时才按需加载当前二级项的数据。
            // 放在这里而不是只放在 SelectTool 里：切换二级项和切换主标签是两条路径，
            // 两边都要能触发，否则第一次点进来会一直空白。
            if (index == LeftPanelBuilder.TabTools)
                EnsureToolLoaded(_toolIndex);
        }

        /// <summary>
        /// 按需加载某个工具项的数据。
        /// 只在面板**真的显示着**的时候加载：构建界面时会先调 SelectTool 设默认项，
        /// 那时整页还不可见，不加判断就会在启动时白跑一遍扫描
        ///（日志里「扫描完成：5 个角色，716 个日志文件」就是这么来的）。
        /// </summary>
        private void EnsureToolLoaded(int index)
        {
            if (index < 0 || index >= _toolPanels.Count) return;
            if (!_panelTools.Visible || !_toolPanels[index].Visible) return;

            if (_toolPanels[index] == _panelJumpDistance)
                _ = _systemDistanceView.EnsureLoadedAsync();
            else if (_toolPanels[index] == _panelLogViewer)
                _ = _chatLogView.EnsureLoadedAsync();
        }

        /// <summary>
        /// 其他工具二级导航：切换右侧内容子面板 + 左侧按钮高亮
        /// </summary>
        private void SelectTool(int index)
        {
            for (int i = 0; i < _toolButtons.Count; i++)
            {
                bool active = i == index;
                _toolButtons[i].BackColor = active ? Color.FromArgb(234, 241, 254) : Color.Transparent;
                _toolButtons[i].ForeColor = active ? Color.FromArgb(37, 99, 235) : Color.FromArgb(98, 106, 115);
                _toolButtons[i].Font = new Font("Microsoft YaHei", 9, active ? FontStyle.Bold : FontStyle.Regular);
                if (i < _toolPanels.Count)
                    _toolPanels[i].Visible = active;
            }

            // 懒加载：这里只记状态，不加载数据——构建界面时会先调一次设默认项，
            // 那时整页还不可见，真正加载交给 ShowTab 在标签可见时触发
            _toolIndex = index;
            EnsureToolLoaded(index);
        }

        private Button CreateTabButton(Button btn, string text, Color backColor, Color foreColor, int width)
        {
            btn.Text = text;
            btn.Size = new Size(width, 36);
            btn.FlatStyle = FlatStyle.Flat;
            btn.BackColor = backColor;
            btn.ForeColor = foreColor;
            btn.Font = new Font("Microsoft YaHei", 9, FontStyle.Bold);
            btn.Cursor = Cursors.Hand;
            btn.FlatAppearance.BorderSize = 0;
            btn.Margin = new Padding(2, 6, 6, 0);
            return btn;
        }

        private Label CreatePlaceholderLabel(string text)
        {
            return new Label
            {
                Text = text,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Microsoft YaHei", 11),
                ForeColor = Color.FromArgb(148, 163, 184)
            };
        }

        private void BindEvents()
        {
            // ===== 配置同步标签 =====
            _cmbServer.SelectedIndexChanged += async (s, e) =>
            {
                string newServer = _cmbServer.SelectedItem?.ToString() ?? "曙光服 (Infinity)";
                await OnServerChanged(newServer);
            };

            _btnOpenFolder.Click += (s, e) => _folderService.OpenCurrentFolder();
            _btnLoadDefault.Click += async (s, e) => await _folderService.LoadDefaultFolderAsync();
            _btnSelectFolder.Click += async (s, e) => await _folderService.ManualSelectFolderAsync(this);

            // 快捷覆盖
            _btnSync.Click += async (s, e) =>
            {
                var result = CustomMessageBox.Show(
                    "确定要执行快捷覆盖吗？\n\n" +
                    "将用当前最新的配置文件覆盖所有其他配置文件。\n" +
                    "建议先点击「备份当前配置」进行备份。",
                    "确认覆盖",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);

                if (result == DialogResult.Yes)
                {
                    // ★★★ 检测 EVE 客户端（修改文件操作）；选"否"则取消操作 ★★★
                    if (!EveClientGuard.EnsureNoClient()) return;

                    await _syncService.SyncAllFilesAsync(
                        () => _currentFolder,
                        (folder) => { _currentFolder = folder; },
                        async () => await RefreshFileListAsync(),
                        (msg) => _logService.Log(msg)
                    );
                }
            };

            // ===== 备份管理标签（按钮事件已在 BuildTabPanels 内直接绑定）=====

            // ===== 更新标签 =====
            _btnCheckUpdate.Click += BtnCheckUpdate_Click;
            _btnGithub.Click += (s, e) => OpenUrl(AppInfo.GithubUrl);
            _btnGitee.Click += (s, e) => OpenUrl(AppInfo.GiteeUrl);

            // ★★★ 绑定用户备注编辑事件 ★★★
            _rightPanel.UserRemarkEdited += OnUserRemarkEdited;
            // 备份备注编辑事件
            _rightPanel.BeiFenBeiZhuBianJi += OnBeiFenBeiZhuBianJi;

            _rightPanel.DgvUserFiles.CellClick += (s, e) => _dataGridViewHandler.OnUserFileCellClick(s as DataGridView, e);
            _rightPanel.DgvCharFiles.CellClick += (s, e) => _dataGridViewHandler.OnCharFileCellClick(s as DataGridView, e);
            _rightPanel.DgvBackups.CellClick += (s, e) => _dataGridViewHandler.OnBackupCellClick(s as DataGridView, e);
        }

        private static void OpenUrl(string url)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch
            {
                // 忽略打开失败
            }
        }

        // ===== 用户备注编辑事件处理 =====
        private void OnUserRemarkEdited(object sender, YongHuBeiZhuBianJiCanShu e)
        {
            if (string.IsNullOrEmpty(e.UserId)) return;

            // 保存备注
            _configManager.SaveUserRemark(e.UserId, e.Remark);

            // 更新显示
            string displayName = _configManager.GetUserDisplayName(e.UserId);
            _rightPanel.UpdateUserRemarkDisplay(e.UserId, displayName);

            // 更新本地列表中的DisplayName
            foreach (var item in _userFileItems)
            {
                if (item.UserId == e.UserId)
                {
                    item.DisplayName = displayName;
                    break;
                }
            }

            _logService.Log("用户备注", string.IsNullOrEmpty(e.Remark) ? "删除" : "更新", $"{e.UserId} → {e.Remark}");
        }

        // ===== 备份备注编辑事件处理 =====
        private void OnBeiFenBeiZhuBianJi(object sender, BeiFenBeiZhuBianJiCanShu e)
        {
            if (string.IsNullOrEmpty(e.BackupName)) return;

            string beiZhu = e.Remark ?? "";
            _configManager.SaveBackupRemark(e.BackupName, beiZhu);

            // 把单元格更新为保存后的内容（去掉首尾空格）
            string xianShi = PrivacyMode.Enabled ? PrivacyMode.MaskText(beiZhu) : beiZhu;
            foreach (DataGridViewRow row in _rightPanel.DgvBackups.Rows)
            {
                BackupItem item = row.Tag as BackupItem;
                if (item != null && item.Name == e.BackupName)
                {
                    row.Cells[1].Value = xianShi;
                    break;
                }
            }

            _logService.Log("备份备注", string.IsNullOrEmpty(beiZhu) ? "删除" : "更新",
                $"{e.BackupName} → {beiZhu}");
        }

        private async Task OnServerChanged(string newServer)
        {
            _currentServer = newServer;
            _configManager.SaveLastServer(newServer);

            // ★ 同步角色名查询的服务器，否则会用旧服务器查询新服务器的角色 → 一直"查询中"
            _fileListService.UpdateServer(newServer);

            await _folderService.SwitchServerAsync(
                newServer,
                (server) => ShowSearchFailDialog()
            );

            _logService.Log("切换服务器", "完成", newServer);
        }

        private async Task AutoFindFolderAsync()
        {
            _btnOpenFolder.Text = "正在查找...";
            _btnOpenFolder.Enabled = false;

            await _folderService.AutoFindFolderAsync(() => { });

            UpdateFolderButtonState();
        }

        private async Task LoadConfigFilesAsync(string folder)
        {
            _currentFolder = folder;
            UpdateFolderButtonState();

            await RefreshFileListAsync();
            RefreshBackupList();
            UpdateShipTagButtonState();
            _schemeView?.SetParentFolder(folder);

            _configManager.Save();
            _logService.Log("加载配置文件", "成功", folder);
        }

        private void UpdateFolderButtonState()
        {
            _folderService.UpdateFolderButtonState((text, enabled) =>
            {
                _btnOpenFolder.Text = text;
                _btnOpenFolder.Enabled = enabled;
            });
        }

        private async Task RefreshFileListAsync()
        {
            await _fileListRefreshService.RefreshFileListAsync(
                (grid, items) =>
                {
                    _userFileItems = items;
                    RefreshUserGridRows();
                },
                (grid, items) =>
                {
                    _charFileItems = items;
                    RefreshCharacterGridRows();
                },
                (userCount, charCount, backupCount) =>
                {
                    _rightPanel.LblUserTitle.Text = $"用户配置文件 ({userCount}个文件)";
                    _rightPanel.LblCharTitle.Text = $"角色配置文件 ({charCount}个文件)";
                    _rightPanel.LblBackupTitle.Text = $"备份管理 ({backupCount}个备份)";
                }
            );
        }

        /// <summary>
        /// 按当前隐私模式重绘用户列表。
        /// 显示内容：有备注显示备注、无备注显示用户ID；隐私模式下两者都会被遮蔽。
        /// </summary>
        private void RefreshUserGridRows()
        {
            if (_userFileItems == null) return;

            _rightPanel.DgvUserFiles.Rows.Clear();

            foreach (var item in _userFileItems)
            {
                // 遮蔽放在渲染时做：DisplayName 存的是原始值，
                // 这样切换隐私模式重画表格就能立刻生效
                string xianShi = PrivacyMode.Enabled
                    ? PrivacyMode.MaskUserLabel(item.BeiZhu, item.UserId)
                    : item.DisplayName;

                int rowIndex = _rightPanel.DgvUserFiles.Rows.Add(
                    xianShi,
                    item.ModifyTime.ToString("MM-dd HH:mm"),
                    "💾",
                    "📂"
                );

                if (rowIndex >= 0)
                {
                    _rightPanel.DgvUserFiles.Rows[rowIndex].Tag = item;
                }
            }

            // ★★★ 默认按修改时间递减排序（覆盖上次手动排序状态）★★★
            _rightPanel.DgvUserFiles.Sort(_rightPanel.DgvUserFiles.Columns[1], ListSortDirection.Descending);
        }

        /// <summary>
        /// 按当前隐私模式重绘角色列表（角色名、角色ID 在隐私模式下都会遮蔽）。
        /// </summary>
        private void RefreshCharacterGridRows()
        {
            if (_charFileItems == null) return;

            _rightPanel.DgvCharFiles.Rows.Clear();

            foreach (var item in _charFileItems)
            {
                string charName = item.CharacterName ?? item.CharacterId;

                int rowIndex = _rightPanel.DgvCharFiles.Rows.Add(
                    PrivacyMode.MaskText(charName),
                    PrivacyMode.MaskId(item.CharacterId),
                    item.ModifyTime.ToString("MM-dd HH:mm"),
                    "💾",
                    "📂"
                );

                if (rowIndex >= 0)
                {
                    _rightPanel.DgvCharFiles.Rows[rowIndex].Tag = item;
                }
            }

            // ★★★ 默认按修改时间递减排序（覆盖上次手动排序状态）★★★
            _rightPanel.DgvCharFiles.Sort(_rightPanel.DgvCharFiles.Columns[2], ListSortDirection.Descending);
        }

        private void RefreshBackupList()
        {
            _fileListRefreshService.RefreshBackupList(
                (grid, items) =>
                {
                    _backupItems = items;
                    // ★★★ 同步更新标题计数（备份/删除后立即反映真实数量）★★★
                    _rightPanel.LblBackupTitle.Text = $"备份管理 ({items.Count}个备份)";
                    _rightPanel.DgvBackups.Rows.Clear();
                    foreach (var item in items)
                    {
                        // 备份名里含备注/ID/角色名，按当前隐私状态重新遮蔽
                        string beiZhu = _configManager.GetBackupRemark(item.Name);
                        string beiZhuXianShi = PrivacyMode.Enabled ? PrivacyMode.MaskText(beiZhu) : beiZhu;

                        int rowIndex = _rightPanel.DgvBackups.Rows.Add(
                            BackupDisplayName(item),
                            beiZhuXianShi,
                            item.CreatedAt.ToString("MM-dd HH:mm:ss"),
                            "📂",
                            "↩️",
                            "🗑️"
                        );

                        // ★★★ 存储数据项到行Tag（排序后仍能对应到正确备份）★★★
                        if (rowIndex >= 0)
                        {
                            _rightPanel.DgvBackups.Rows[rowIndex].Tag = item;
                        }
                    }
                },
                new FileSyncManager()
            );
        }

        /// <summary>
        /// 备份列表的显示名：关闭隐私模式用缓存好的原名；
        /// 开启时用备份的原始文件名重新生成，保证备注/ID/角色名都被遮蔽。
        /// （DisplayName 是一次扫描算一次的缓存，不能直接当当前状态用。）
        /// </summary>
        private string BackupDisplayName(BackupItem item)
        {
            if (!PrivacyMode.Enabled) return item.DisplayName;

            if (item.IsFile)
            {
                return _fileListRefreshService.BuildBackupDisplayName(item.Name) ?? item.DisplayName;
            }
            return item.DisplayName;
        }

        private void ShowSearchFailDialog()
        {
            using (SearchFailedDialog dialog = new SearchFailedDialog(_currentServer))
            {
                dialog.Owner = this;
                var choice = dialog.ShowDialogAndGetResult();

                switch (choice)
                {
                    case SearchFailedDialog.YongHuXuanZe.SwitchServer:
                        CustomMessageBox.Show("请切换到「配置同步」页，在服务器下拉框选择其他服务器", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        break;
                    case SearchFailedDialog.YongHuXuanZe.DeepSearch:
                        _ = _folderService.DeepSearchAndLoadAsync(this);
                        break;
                    case SearchFailedDialog.YongHuXuanZe.ManualSelect:
                        _ = _folderService.ManualSelectFolderAsync(this);
                        break;
                    case SearchFailedDialog.YongHuXuanZe.Cancel:
                        UpdateFolderButtonState();
                        break;
                }
            }
        }

        private void ShowUserSyncDialog(UserFileItem sourceItem)
        {
            var otherFiles = _userFileItems.Where(f => f.FilePath != sourceItem.FilePath).ToList();
            if (otherFiles.Count == 0)
            {
                CustomMessageBox.Show("没有其他用户文件可以同步", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // 创建目标列表：显示名（备注优先）+ 用户ID（用于匹配备注）
            // 显示名在 SyncDialog 内部按隐私模式遮蔽，这里保留原始备注以便匹配
            var targets = otherFiles.Select(item => new FileTargetItem(
                item.FilePath,
                _configManager.GetUserDisplayName(item.UserId),
                item.UserId
            )).ToList();

            ShowSyncDialog(
                sourceItem.FilePath,
                PrivacyMode.Enabled
                    ? PrivacyMode.MaskUserLabel(null, sourceItem.UserId)
                    : (sourceItem.DisplayName ?? sourceItem.UserId),
                targets,
                _configManager.GetUserRemarks(),
                "同步用户文件");
        }

        private void ShowCharSyncDialog(CharacterFileItem sourceItem)
        {
            var otherFiles = _charFileItems.Where(f => f.FilePath != sourceItem.FilePath).ToList();
            if (otherFiles.Count == 0)
            {
                CustomMessageBox.Show("没有其他角色文件可以同步", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // 角色文件没有备注，DisplayName 为角色名或ID（隐私模式下要遮蔽）
            var targets = otherFiles.Select(item => new FileTargetItem(
                item.FilePath,
                PrivacyMode.MaskText(item.CharacterName ?? item.CharacterId)
            )).ToList();

            ShowSyncDialog(
                sourceItem.FilePath,
                PrivacyMode.MaskText(sourceItem.CharacterName ?? sourceItem.CharacterId),
                targets,
                null,
                "同步角色文件");
        }

        /// <summary>
        /// 通用同步对话框：选择目标 → 复制 → 刷新列表
        /// </summary>
        private void ShowSyncDialog(
            string sourceFilePath,
            string sourceDisplayName,
            List<FileTargetItem> targets,
            Dictionary<string, string> remarks,
            string operationName)
        {
            using (SyncDialog fileDialog = new SyncDialog(
                sourceDisplayName,
                System.IO.Path.GetFileName(_currentFolder),
                targets,
                remarks))
            {
                if (fileDialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                // ★★★ 检测 EVE 客户端（修改文件操作）；选"否"则取消操作 ★★★
                if (!EveClientGuard.EnsureNoClient()) return;

                int count = _syncService.CopyFileToTargets(sourceFilePath, fileDialog.SelectedTargets, operationName);
                _ = RefreshFileListAsync();
                CustomMessageBox.Show($"同步完成，共同步 {count} 个文件", "成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void BtnTheme_Click(object sender, EventArgs e)
        {
            ThemeManager.Toggle();
            _configManager.Config.UseDarkMode = ThemeManager.IsDarkMode;
            _configManager.Save();
            _logService.Log("主题切换", "成功", ThemeManager.IsDarkMode ? "夜间模式" : "日间模式");
        }

        // ===== 全局舰船标签显示开关 =====
        private void BtnShipTag_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(_currentFolder) || !Directory.Exists(_currentFolder))
            {
                CustomMessageBox.Show("请先选择有效的EVE配置文件夹", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // ★★★ 修改 prefs.ini 也检测客户端；选"否"则取消操作 ★★★
            if (!EveClientGuard.EnsureNoClient()) return;

            bool enabled = !ShipTagTool.IsEnabled(_currentFolder);
            ShipTagTool.SetEnabled(_currentFolder, enabled);
            UpdateShipTagButtonState();
            _logService.Log("舰船标签", enabled ? "开启" : "关闭", Path.Combine(_currentFolder, "prefs.ini"));
        }

        private void UpdateShipTagButtonState()
        {
            bool enabled = ShipTagTool.IsEnabled(_currentFolder);
            _leftPanel.BtnShipTag.Text = enabled ? "舰船标签:开启" : "舰船标签:关闭";
            _leftPanel.BtnShipTag.BackColor = enabled
                ? Color.FromArgb(50, 205, 50)
                : Color.FromArgb(70, 130, 180);
        }

        private async void BtnCheckUpdate_Click(object sender, EventArgs e)
        {
            _logService.Log("版本检查", "手动触发", "");

            // async void 是事件处理器的必要形态，异常必须在这里兜住，
            // 否则会冒到未处理异常层，用户只看到程序崩掉。
            try
            {
                await _updateService.CheckForUpdatesAsync(showResultWhenUpToDate: true);
            }
            catch (Exception ex)
            {
                _logService.Log("版本检查", "异常", ex.Message);
                CustomMessageBox.Show($"版本检查出错: {ex.Message}", "版本检查",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// 应用隐私模式：隐藏配置同步界面，并让右侧列表按遮蔽规则重新渲染。
        /// 只影响显示，不动任何文件与配置数据。
        /// </summary>
        /// <summary>
        /// 应用隐私模式：隐藏配置同步界面的内容，并让右侧列表按遮蔽规则重新渲染。
        /// 只影响显示，不动任何文件与配置数据。
        /// </summary>
        private void ApplyPrivacyMode()
        {
            // 隐私模式只隐藏「敏感信息」，不限制任何功能：
            // 配置同步左栏入口与内容一律照常显示，只是其中涉及用户/角色的标识被遮蔽
            //（表格里的备注/ID/角色名，以及同步对话框里的这些显示）。
            RefreshUserGridRows();
            RefreshCharacterGridRows();
            RefreshBackupList();
        }

        private void ApplyTheme(bool isDark)
        {
            // ★★★ 禁用重绘块：标题栏和主体颜色一次性应用、一次性重绘，避免切换闪烁 ★★★
            ThemeManager.BeginThemeUpdate(this);
            try
            {
                _titleBarBuilder.ApplyTheme(isDark);
                ThemeManager.ApplyCore(this);
                // ★★★ 主题按钮：显示夜间模式→按钮暗黑色；显示日间模式→按钮太阳光色（金黄）；文字白色 ★★★
                // 放在 ApplyCore 之后，避免被蓝色→Accent 逻辑覆盖
                _leftPanel.BtnTheme.Text = isDark ? "☀️日间模式" : "🌙夜间模式";
                _leftPanel.BtnTheme.BackColor = isDark
                    ? Color.FromArgb(255, 170, 0)   // 太阳光色（显示日间模式时）
                    : Color.FromArgb(40, 40, 40);   // 暗黑色（显示夜间模式时）
                _leftPanel.BtnTheme.ForeColor = Color.White;
                UpdateShipTagButtonState();
                // 主题会把标题栏按钮底色重置，这里补回隐私模式的开启高亮
                _titleBarBuilder.SetPrivacyState(PrivacyMode.Enabled);
            }
            finally
            {
                ThemeManager.EndThemeUpdate(this);
            }
        }

        /// <summary>
        /// 追加操作日志面板的新日志（定时器驱动）
        /// </summary>
        private void AppendNewLogs()
        {
            if (_rtbLog == null || _rtbLog.IsDisposed) return;

            var logs = _logService.GetLogs();
            int currentCount = logs.Count;
            if (currentCount > _lastLogCount)
            {
                for (int i = _lastLogCount; i < currentCount; i++)
                {
                    if (_rtbLog.Text.Length > 0)
                        _rtbLog.AppendText(Environment.NewLine);
                    _rtbLog.AppendText(logs[i]);
                }
                _rtbLog.SelectionStart = _rtbLog.Text.Length;
                _rtbLog.ScrollToCaret();
                _lastLogCount = currentCount;
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.F1:
                    _leftPanel.SelectTab(LeftPanelBuilder.TabHelp);
                    ShowTab(LeftPanelBuilder.TabHelp);
                    return true;
                case Keys.F2:
                    _leftPanel.SelectTab(LeftPanelBuilder.TabLog);
                    ShowTab(LeftPanelBuilder.TabLog);
                    return true;
                default:
                    return base.ProcessCmdKey(ref msg, keyData);
            }
        }
    }
}