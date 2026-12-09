using EVEBox.Common.Shared;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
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

            JieGuo = ChatLogCleanupCore.QingLi(wenJian);

            string jieLun = $"已清理 {JieGuo.ChengGongShu} 个文件，释放 {GuiGe(JieGuo.ShiFangZiJie)}。";
            if (JieGuo.ShiBaiShu > 0)
            {
                var qianWuTiao = JieGuo.ShiBaiXiang.Take(5).ToList();
                jieLun += $"\n\n有 {JieGuo.ShiBaiShu} 个文件没能清理：\n" + string.Join("\n", qianWuTiao);
                if (JieGuo.ShiBaiShu > qianWuTiao.Count)
                    jieLun += $"\n…（另有 {JieGuo.ShiBaiShu - qianWuTiao.Count} 个）";
            }

            CustomMessageBox.Show(jieLun, "清理完成", MessageBoxButtons.OK,
                JieGuo.ShiBaiShu > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);

            _riZhi?.Invoke("清理聊天记录",
                JieGuo.ShiBaiShu > 0 ? "部分失败" : "成功",
                $"清理 {JieGuo.ChengGongShu} 个文件，{GuiGe(JieGuo.ShiFangZiJie)}" +
                (JieGuo.ShiBaiShu > 0 ? $"，{JieGuo.ShiBaiShu} 个失败" : ""));

            DialogResult = DialogResult.OK;
            Close();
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
    }
}
