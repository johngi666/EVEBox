using EVEBox.Common.Shared;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace EVEBox.OtherTools.ChatLog
{
    /// <summary>
    /// 清理旧聊天记录：按角色勾选 + 保留最近 N 天，把超期的日志文件送进回收站。
    ///
    /// 判定与删除都在 <see cref="ChatLogCleanupCore"/> 里（可单测），
    /// 本类只负责收集参数、实时预览、二次确认和汇报结果。
    /// </summary>
    public class ChatLogCleanupDialog : BaseDialog
    {
        private const int Kuan = 580;
        private const int Gao = 566;
        private const int ZuoBianJu = 18;
        private const int NeiRongKuan = Kuan - ZuoBianJu * 2;

        /// <summary>保留天数的固定档位（最后一项是自定义）</summary>
        private static readonly int[] GuDingTianShu = { 7, 30, 90, 180, 365 };

        private readonly Action<string, string, string> _riZhi;
        private readonly List<ChatCharacter> _jiaoSeLieBiao;
        private readonly DateTime _jinTian;

        private readonly CheckedListBox _lstJiaoSe;
        private readonly Button _btnQuanXuan;
        private readonly Button _btnQuanBuXuan;
        private readonly ComboBox _cmbBaoLiu;
        private readonly NumericUpDown _numZiDingYi;
        private readonly Label _lblZiDingYi;
        private readonly Label _lblYuLan;
        private readonly Button _btnQingLi;
        private readonly Button _btnQuXiao;

        /// <summary>清理结果；用户取消时为 null</summary>
        public QingLiJieGuo JieGuo { get; private set; }

        /// <summary>列表项：角色 + 当前保留天数下会被清掉的文件数与体积</summary>
        private class JiaoSeXiang
        {
            public ChatCharacter JiaoSe { get; set; }
            public int DaiQingLiShu { get; set; }
            public long DaiQingLiZiJie { get; set; }

            public override string ToString()
            {
                string ming = string.IsNullOrWhiteSpace(JiaoSe.MingCheng) ? JiaoSe.Id : JiaoSe.MingCheng;
                if (DaiQingLiShu == 0)
                    return $"{ming}（{JiaoSe.Id}）　无需清理";

                return $"{ming}（{JiaoSe.Id}）　{DaiQingLiShu} 个文件　{GuiGe(DaiQingLiZiJie)}";
            }
        }

        public ChatLogCleanupDialog(
            IReadOnlyList<ChatCharacter> jiaoSeLieBiao,
            Action<string, string, string> riZhi)
        {
            _riZhi = riZhi;
            _jiaoSeLieBiao = (jiaoSeLieBiao ?? new List<ChatCharacter>()).ToList();
            _jinTian = DateTime.Now;

            Text = "清理旧聊天记录";
            // 无边框 + 固定大小：标题栏由基类画
            ClientSize = new Size(Kuan, Gao);
            MaximizeBox = false;
            MinimizeBox = false;

            int y = 35 + 16;   // 让开标题栏

            // ===== 说明 =====
            var lblShuoMing = new Label
            {
                Text = "勾选要清理的角色，选择保留时长；早于截止时间的日志文件会被送进回收站（可还原）。",
                Location = new Point(ZuoBianJu, y),
                Size = new Size(NeiRongKuan, 34),
                Font = new Font("Microsoft YaHei", 8.5f),
                ForeColor = Color.FromArgb(110, 110, 115)
            };
            Controls.Add(lblShuoMing);
            y += 38;

            // ===== 角色列表 =====
            Controls.Add(new Label
            {
                Text = "选择要清理的角色",
                Location = new Point(ZuoBianJu, y),
                AutoSize = true,
                Font = new Font("Microsoft YaHei", 9, FontStyle.Bold),
                ForeColor = Color.FromArgb(60, 60, 60)
            });
            y += 22;

            _lstJiaoSe = new CheckedListBox
            {
                Location = new Point(ZuoBianJu, y),
                Size = new Size(NeiRongKuan, 196),
                Font = new Font("Microsoft YaHei", 9),
                CheckOnClick = true,
                IntegralHeight = false,
                BorderStyle = BorderStyle.FixedSingle
            };
            // 构造阶段给列表加勾选项也会触发 ItemCheck，那时窗口句柄还没建，
            // 直接 BeginInvoke 会抛 InvalidOperationException，所以先判句柄
            _lstJiaoSe.ItemCheck += (s, e) =>
            {
                if (_lstJiaoSe.IsHandleCreated)
                    _lstJiaoSe.BeginInvoke(new Action(GengXinYuLan));
            };
            Controls.Add(_lstJiaoSe);
            y += 204;

            // ===== 全选 / 全不选 =====
            _btnQuanXuan = new Button { Text = "全选", Location = new Point(ZuoBianJu, y), Size = new Size(72, 26) };
            YangShiAnNiu(_btnQuanXuan, Color.FromArgb(120, 120, 128));
            Controls.Add(_btnQuanXuan);

            _btnQuanBuXuan = new Button { Text = "全不选", Location = new Point(ZuoBianJu + 80, y), Size = new Size(72, 26) };
            YangShiAnNiu(_btnQuanBuXuan, Color.FromArgb(150, 150, 158));
            Controls.Add(_btnQuanBuXuan);
            y += 36;

            // ===== 保留时长 =====
            Controls.Add(new Label
            {
                Text = "保留最近：",
                Location = new Point(ZuoBianJu, y + 4),
                AutoSize = true,
                Font = new Font("Microsoft YaHei", 9, FontStyle.Bold),
                ForeColor = Color.FromArgb(60, 60, 60)
            });

            _cmbBaoLiu = new ComboBox
            {
                Location = new Point(ZuoBianJu + 76, y),
                Size = new Size(120, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Microsoft YaHei", 9)
            };
            foreach (int tian in GuDingTianShu)
                _cmbBaoLiu.Items.Add($"{tian} 天");
            _cmbBaoLiu.Items.Add("自定义…");
            _cmbBaoLiu.SelectedIndex = 2;   // 默认 90 天
            Controls.Add(_cmbBaoLiu);

            _lblZiDingYi = new Label
            {
                Text = "天数：",
                Location = new Point(ZuoBianJu + 206, y + 4),
                AutoSize = true,
                Font = new Font("Microsoft YaHei", 9),
                ForeColor = Color.FromArgb(60, 60, 60),
                Visible = false
            };
            Controls.Add(_lblZiDingYi);

            _numZiDingYi = new NumericUpDown
            {
                Location = new Point(ZuoBianJu + 246, y),
                Size = new Size(76, 26),
                Minimum = ChatLogCleanupCore.ZuiShaoBaoLiuTianShu,
                Maximum = ChatLogCleanupCore.ZuiDuoBaoLiuTianShu,
                Value = 90,
                Font = new Font("Microsoft YaHei", 9),
                Visible = false
            };
            Controls.Add(_numZiDingYi);

            Controls.Add(new Label
            {
                Text = "天以内的记录保留",
                Location = new Point(ZuoBianJu + 330, y + 4),
                AutoSize = true,
                Font = new Font("Microsoft YaHei", 9),
                ForeColor = Color.FromArgb(110, 110, 115)
            });
            y += 40;

            // ===== 预览 =====
            _lblYuLan = new Label
            {
                Location = new Point(ZuoBianJu, y),
                Size = new Size(NeiRongKuan, 76),
                Font = new Font("Microsoft YaHei", 9),
                ForeColor = Color.FromArgb(30, 30, 30),
                BackColor = Color.FromArgb(246, 249, 252),
                BorderStyle = BorderStyle.FixedSingle,
                Padding = new Padding(10, 6, 10, 6),
                TextAlign = ContentAlignment.TopLeft
            };
            Controls.Add(_lblYuLan);
            y += 90;

            // ===== 底部按钮 =====
            _btnQuXiao = new Button
            {
                Text = "取消",
                Location = new Point(Kuan - ZuoBianJu - 88, y),
                Size = new Size(88, 32)
            };
            YangShiAnNiu(_btnQuXiao, Color.FromArgb(140, 140, 148));
            Controls.Add(_btnQuXiao);

            _btnQingLi = new Button
            {
                Text = "清理",
                Location = new Point(Kuan - ZuoBianJu - 88 - 96, y),
                Size = new Size(88, 32),
                Enabled = false
            };
            YangShiAnNiu(_btnQingLi, Color.FromArgb(198, 60, 60));
            Controls.Add(_btnQingLi);

            // ===== 事件 =====
            _btnQuanXuan.Click += (s, e) => SheZhiQuanXuan(true);
            _btnQuanBuXuan.Click += (s, e) => SheZhiQuanXuan(false);
            _cmbBaoLiu.SelectedIndexChanged += (s, e) => OnBaoLiuTianChanged();
            _numZiDingYi.ValueChanged += (s, e) => { ChongJianLieBiao(); GengXinYuLan(); };
            _btnQingLi.Click += (s, e) => ZhiXingQingLi();
            _btnQuXiao.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };

            ChongJianLieBiao();
            GengXinYuLan();
        }

        /// <summary>当前选中的保留天数</summary>
        private int TianShu()
        {
            int xuan = _cmbBaoLiu.SelectedIndex;
            if (xuan >= 0 && xuan < GuDingTianShu.Length)
                return GuDingTianShu[xuan];
            return (int)_numZiDingYi.Value;
        }

        private void OnBaoLiuTianChanged()
        {
            bool ziDingYi = _cmbBaoLiu.SelectedIndex == GuDingTianShu.Length;
            _numZiDingYi.Visible = ziDingYi;
            _lblZiDingYi.Visible = ziDingYi;
            ChongJianLieBiao();
            GengXinYuLan();
        }

        /// <summary>重建列表（保留时长变了，每个角色的「待清理数」要重算）；勾选状态按角色 ID 保留</summary>
        private void ChongJianLieBiao()
        {
            var gouXuan = new HashSet<string>(
                _lstJiaoSe.CheckedItems.Cast<object>().OfType<JiaoSeXiang>().Select(x => x.JiaoSe.Id));

            int tian = TianShu();

            _lstJiaoSe.BeginUpdate();
            try
            {
                _lstJiaoSe.Items.Clear();
                foreach (ChatCharacter jiaoSe in _jiaoSeLieBiao)
                {
                    QingLiXuanZe xuan = ChatLogCleanupCore.XuanZe(jiaoSe.SuoYouWenJian(), _jinTian, tian);
                    var xiang = new JiaoSeXiang
                    {
                        JiaoSe = jiaoSe,
                        DaiQingLiShu = xuan.ShuLiang,
                        DaiQingLiZiJie = xuan.ZiJieShu
                    };
                    _lstJiaoSe.Items.Add(xiang, gouXuan.Contains(jiaoSe.Id));
                }
            }
            finally
            {
                _lstJiaoSe.EndUpdate();
            }
        }

        private void SheZhiQuanXuan(bool gouXuan)
        {
            for (int i = 0; i < _lstJiaoSe.Items.Count; i++)
                _lstJiaoSe.SetItemChecked(i, gouXuan);
            GengXinYuLan();
        }

        private List<ChatFile> DangQianXuanZe(out int tiaoGuoShu)
        {
            var jiaoSe = _lstJiaoSe.CheckedItems.Cast<object>().OfType<JiaoSeXiang>()
                .Select(x => x.JiaoSe).ToList();
            QingLiXuanZe xuan = ChatLogCleanupCore.XuanZe(jiaoSe, _jinTian, TianShu());
            tiaoGuoShu = xuan.TiaoGuoShu;
            return xuan.WenJian;
        }

        private void GengXinYuLan()
        {
            List<ChatFile> wenJian = DangQianXuanZe(out int tiaoGuo);
            int tian = TianShu();

            if (wenJian.Count == 0)
            {
                _lblYuLan.Text = tiaoGuo > 0
                    ? $"当前条件下没有需要清理的记录。\r\n另有 {tiaoGuo} 个文件日期无法识别，已跳过。"
                    : "当前条件下没有需要清理的记录。";
                _btnQingLi.Enabled = false;
                return;
            }

            long ziJie = wenJian.Sum(w => w.DaXiao);
            DateTime zuiZao = wenJian.Min(w => w.BenDiShiJian);
            DateTime zuiWan = wenJian.Max(w => w.BenDiShiJian);

            string wenBen =
                $"将清理 {wenJian.Count} 个文件，合计 {GuiGe(ziJie)}\r\n" +
                $"时间范围：{zuiZao:yyyy-MM-dd} ～ {zuiWan:yyyy-MM-dd}\r\n" +
                $"截止时间：{ChatLogCleanupCore.JiSuanJieZhiShiJian(_jinTian, tian):yyyy-MM-dd} 之前的都会被清掉";

            if (tiaoGuo > 0)
                wenBen += $"\r\n另有 {tiaoGuo} 个文件日期无法识别，已跳过（不会删除）";

            _lblYuLan.Text = wenBen;
            _btnQingLi.Enabled = true;
        }

        private void ZhiXingQingLi()
        {
            _ = ZhiXingQingLiAsync();
        }

        /// <summary>是否正在清理（挡住重复点击）</summary>
        private bool _zhengZaiQingLi;

        private async Task ZhiXingQingLiAsync()
        {
            if (_zhengZaiQingLi) return;

            List<ChatFile> wenJian = DangQianXuanZe(out _);
            if (wenJian.Count == 0) return;

            long ziJie = wenJian.Sum(w => w.DaXiao);
            var queRen = CustomMessageBox.Show(
                $"确定要清理 {wenJian.Count} 个日志文件吗？（合计 {GuiGe(ziJie)}）\n\n" +
                "文件会送进回收站，需要时可以还原。",
                "确认清理",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);

            if (queRen != DialogResult.Yes) return;

            _zhengZaiQingLi = true;
            _btnQingLi.Enabled = false;
            _btnQuXiao.Enabled = false;
            _lstJiaoSe.Enabled = false;
            _cmbBaoLiu.Enabled = false;
            _btnQuanXuan.Enabled = false;
            _btnQuanBuXuan.Enabled = false;

            using var quXiaoYuan = new CancellationTokenSource();

            // 文件不多时不必弹进度框（一闪而过反而碍眼），但一律放后台线程，
            // 任何情况下都不能把界面卡住 —— 这就是上次 4000 个文件卡死的原因。
            JinDuKuang jinDuKuang = wenJian.Count >= ChatLogCleanupCore.MeiPiShuLiang
                ? new JinDuKuang(wenJian.Count, () => quXiaoYuan.Cancel())
                : null;

            try
            {
                jinDuKuang?.Show(this);

                var jinDu = new Progress<QingLiJinDu>(p => jinDuKuang?.GengXin(p));

                JieGuo = await Task.Run(() =>
                    ChatLogCleanupCore.QingLi(wenJian, jinDu, quXiaoYuan.Token));
            }
            catch (Exception ex)
            {
                jinDuKuang?.Close();
                _riZhi?.Invoke("清理聊天记录", "异常", ex.Message);
                CustomMessageBox.Show($"清理过程出错：{ex.Message}", "清理失败",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                HuiFuCaoZuo();
                return;
            }
            finally
            {
                jinDuKuang?.Close();
                jinDuKuang?.Dispose();
            }

            if (IsDisposed) return;

            string jieLun = JieGuo.YiQuXiao
                ? $"已取消。已清理 {JieGuo.ChengGongShu} 个文件，释放 {GuiGe(JieGuo.ShiFangZiJie)}。"
                : $"已清理 {JieGuo.ChengGongShu} 个文件，释放 {GuiGe(JieGuo.ShiFangZiJie)}。";

            if (JieGuo.ShiBaiShu > 0)
            {
                var qianWuTiao = JieGuo.ShiBaiXiang.Take(5).ToList();
                jieLun += $"\n\n有 {JieGuo.ShiBaiShu} 个文件没能清理：\n" + string.Join("\n", qianWuTiao);
                if (JieGuo.ShiBaiShu > qianWuTiao.Count)
                    jieLun += $"\n…（另有 {JieGuo.ShiBaiShu - qianWuTiao.Count} 个）";
            }

            _riZhi?.Invoke("清理聊天记录",
                JieGuo.ShiBaiShu > 0 ? "部分失败" : (JieGuo.YiQuXiao ? "已取消" : "成功"),
                $"清理 {JieGuo.ChengGongShu} 个文件，{GuiGe(JieGuo.ShiFangZiJie)}" +
                (JieGuo.ShiBaiShu > 0 ? $"，{JieGuo.ShiBaiShu} 个失败" : ""));

            CustomMessageBox.Show(jieLun, JieGuo.YiQuXiao ? "已取消" : "清理完成",
                MessageBoxButtons.OK,
                JieGuo.ShiBaiShu > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);

            DialogResult = DialogResult.OK;
            Close();
        }

        private void HuiFuCaoZuo()
        {
            _zhengZaiQingLi = false;
            _btnQingLi.Enabled = true;
            _btnQuXiao.Enabled = true;
            _lstJiaoSe.Enabled = true;
            _cmbBaoLiu.Enabled = true;
            _btnQuanXuan.Enabled = true;
            _btnQuanBuXuan.Enabled = true;
        }

        private static string GuiGe(long ziJie)
        {
            if (ziJie < 1024) return $"{ziJie} B";
            if (ziJie < 1024 * 1024) return $"{ziJie / 1024.0:0.0} KB";
            if (ziJie < 1024L * 1024 * 1024) return $"{ziJie / 1024.0 / 1024:0.00} MB";
            return $"{ziJie / 1024.0 / 1024 / 1024:0.00} GB";
        }

        private static void YangShiAnNiu(Button anNiu, Color yanSe)
        {
            anNiu.FlatStyle = FlatStyle.Flat;
            anNiu.BackColor = yanSe;
            anNiu.ForeColor = Color.White;
            anNiu.Font = new Font("Microsoft YaHei", 9, FontStyle.Bold);
            anNiu.Cursor = Cursors.Hand;
            anNiu.FlatAppearance.BorderSize = 0;
        }

        /// <summary>
        /// 清理进度小窗：显示进度条、当前数量和取消按钮。
        /// 文件多时（上千个）清理要几秒，没它用户会以为又卡死了。
        /// </summary>
        private sealed class JinDuKuang : Form
        {
            private readonly ProgressBar _tiao;
            private readonly Label _lbl;

            public JinDuKuang(int zongShu, Action quXiao)
            {
                Text = "正在清理";
                FormBorderStyle = FormBorderStyle.FixedDialog;
                StartPosition = FormStartPosition.CenterParent;
                MaximizeBox = false;
                MinimizeBox = false;
                ShowInTaskbar = false;
                ClientSize = new Size(380, 140);
                BackColor = Color.White;
                Padding = new Padding(16);

                _lbl = new Label
                {
                    Text = $"正在清理… 0 / {zongShu}",
                    Location = new Point(16, 18),
                    Size = new Size(348, 22),
                    Font = new Font("Microsoft YaHei", 9),
                    ForeColor = Color.FromArgb(40, 40, 45)
                };

                _tiao = new ProgressBar
                {
                    Location = new Point(16, 48),
                    Size = new Size(348, 20),
                    Minimum = 0,
                    Maximum = 100
                };

                var btn = new Button
                {
                    Text = "取消",
                    Location = new Point(278, 92),
                    Size = new Size(86, 30)
                };
                btn.FlatStyle = FlatStyle.Flat;
                btn.FlatAppearance.BorderSize = 0;
                btn.BackColor = Color.FromArgb(150, 150, 158);
                btn.ForeColor = Color.White;
                btn.Font = new Font("Microsoft YaHei", 9, FontStyle.Bold);
                btn.Cursor = Cursors.Hand;
                btn.Click += (s, e) =>
                {
                    btn.Enabled = false;
                    _lbl.Text = "正在取消，请稍候…";
                    quXiao();
                };

                Controls.Add(_lbl);
                Controls.Add(_tiao);
                Controls.Add(btn);
            }

            /// <summary>进度回调（在 UI 线程上被调用）</summary>
            public void GengXin(QingLiJinDu p)
            {
                if (IsDisposed) return;
                _tiao.Value = Math.Max(0, Math.Min(100, p.BaiFenBi));
                _lbl.Text = $"正在清理… {p.YiWanCheng} / {p.ZongShu}";
            }
        }
    }
}
