using EVEBox.Common.Shared;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace EVEBox.OtherTools.ChatLog
{
    /// <summary>删除一个文件的动作（返回是否成功；失败时给出原因）。默认走回收站，可注入便于测试。</summary>
    public delegate bool ShanChuWeiTuo(string luJing, out string cuoWu);

    /// <summary>批量删除一批文件的动作。默认走回收站一次性批量调用，可注入便于测试。</summary>
    public delegate bool PiLiangShanChuWeiTuo(IReadOnlyList<string> luJingLieBiao, out string cuoWu);

    /// <summary>清理进度：已处理数 / 总数</summary>
    public readonly struct QingLiJinDu
    {
        public int YiWanCheng { get; }
        public int ZongShu { get; }

        public QingLiJinDu(int yiWanCheng, int zongShu)
        {
            YiWanCheng = yiWanCheng;
            ZongShu = zongShu;
        }

        public int BaiFenBi => ZongShu <= 0 ? 0 : (int)(YiWanCheng * 100L / ZongShu);
    }

    /// <summary>一次清理的结果</summary>
    public class QingLiJieGuo
    {
        /// <summary>成功送进回收站的文件数</summary>
        public int ChengGongShu { get; set; }

        /// <summary>释放的字节数</summary>
        public long ShiFangZiJie { get; set; }

        /// <summary>失败的文件及原因（"文件名：原因"）</summary>
        public List<string> ShiBaiXiang { get; } = new List<string>();

        /// <summary>是否被用户中断（中断时已处理的那部分照样生效）</summary>
        public bool YiQuXiao { get; set; }

        public int ShiBaiShu => ShiBaiXiang.Count;

        public bool YouBianHua => ChengGongShu > 0;
    }

    /// <summary>按保留天数筛出来的待清理文件，供对话框预览</summary>
    public class QingLiXuanZe
    {
        /// <summary>将被清理的文件（按时间升序）</summary>
        public List<ChatFile> WenJian { get; } = new List<ChatFile>();

        /// <summary>文件名日期解析不出来、因此跳过的文件数（宁可不删）</summary>
        public int TiaoGuoShu { get; set; }

        public int ShuLiang => WenJian.Count;

        public bool Kong => ShuLiang == 0;

        public long ZiJieShu => WenJian.Sum(w => w.DaXiao);

        public DateTime? ZuiZao => WenJian.Count == 0 ? (DateTime?)null : WenJian.Min(w => w.BenDiShiJian);

        public DateTime? ZuiWan => WenJian.Count == 0 ? (DateTime?)null : WenJian.Max(w => w.BenDiShiJian);
    }

    /// <summary>
    /// 聊天记录清理的纯逻辑：按「保留最近 N 天」筛出超期文件，并执行删除。
    ///
    /// 不碰界面、不弹窗，因此可以单独写单元测试（与 BackupCore / SyncCore 同一路子）。
    /// 删除统一走 <see cref="RecycleBin"/>，符合项目「删除必须进回收站」的规则。
    ///
    /// 时间基准：一律用 <see cref="ChatFile.BenDiShiJian"/>（本地时间）。
    /// 文件名里编码的是 UTC，索引阶段已经换算过；这里若直接用 UtcShiJian，
    /// 中国区会整整错 8 小时，跨日边界上会误删或漏删。
    /// </summary>
    public static class ChatLogCleanupCore
    {
        /// <summary>保留天数下限（不允许 0，避免「清空全部」这种一失手就没了的结果）</summary>
        public const int ZuiShaoBaoLiuTianShu = 1;

        /// <summary>保留天数上限（10 年，足够覆盖任何实际需要）</summary>
        public const int ZuiDuoBaoLiuTianShu = 3650;

        /// <summary>把用户填的天数收进合法区间</summary>
        public static int GuiFanBaoLiuTianShu(int tianShu)
            => Math.Max(ZuiShaoBaoLiuTianShu, Math.Min(ZuiDuoBaoLiuTianShu, tianShu));

        /// <summary>
        /// 算截止时间：以「今天 00:00」为基准往前推 N 天。
        /// 早于该时刻的文件即为超期。
        /// </summary>
        public static DateTime JiSuanJieZhiShiJian(DateTime jinTian, int baoLiuTianShu)
            => jinTian.Date.AddDays(-GuiFanBaoLiuTianShu(baoLiuTianShu));

        /// <summary>从一批文件里挑出超期的（按时间升序返回）</summary>
        public static QingLiXuanZe XuanZe(IEnumerable<ChatFile> wenJian, DateTime jinTian, int baoLiuTianShu)
        {
            var jieGuo = new QingLiXuanZe();
            if (wenJian == null) return jieGuo;

            DateTime jieZhi = JiSuanJieZhiShiJian(jinTian, baoLiuTianShu);

            foreach (ChatFile w in wenJian)
            {
                if (w == null) continue;

                // 日期解析失败的（MinValue）不参与清理：删错了无法挽回，宁可留着
                if (w.BenDiShiJian == DateTime.MinValue)
                {
                    jieGuo.TiaoGuoShu++;
                    continue;
                }

                if (w.BenDiShiJian < jieZhi)
                    jieGuo.WenJian.Add(w);
            }

            jieGuo.WenJian.Sort((a, b) => a.BenDiShiJian.CompareTo(b.BenDiShiJian));
            return jieGuo;
        }

        /// <summary>从选中的若干个角色里挑出超期文件（角色下所有频道一起算）</summary>
        public static QingLiXuanZe XuanZe(IEnumerable<ChatCharacter> jiaoSeLieBiao, DateTime jinTian, int baoLiuTianShu)
        {
            if (jiaoSeLieBiao == null) return new QingLiXuanZe();

            return XuanZe(jiaoSeLieBiao.Where(j => j != null).SelectMany(j => j.SuoYouWenJian()),
                          jinTian, baoLiuTianShu);
        }

        /// <summary>单个角色在当前保留天数下会被清掉多少文件（对话框列表实时显示用）</summary>
        public static int JiSuanDaiQingLiShu(ChatCharacter jiaoSe, DateTime jinTian, int baoLiuTianShu)
        {
            if (jiaoSe == null) return 0;
            return XuanZe(jiaoSe.SuoYouWenJian(), jinTian, baoLiuTianShu).ShuLiang;
        }

        /// <summary>每批提交多少个文件。
        /// 太大：一批失败时要整批回退逐个重试，回退代价高；
        /// 太小：系统调用次数多，失去批量的意义。200 是实测折中值。</summary>
        public const int MeiPiShuLiang = 200;

        /// <summary>
        /// 执行删除：**分批**送回收站，每批完成后报告进度，支持取消。
        ///
        /// 为什么分批而不是逐个：逐个删时每个文件一次 SHFileOperation，
        /// 四五千个文件会把界面卡死好几分钟。分批后同样量级只需几秒。
        ///
        /// 某一批整体失败时（比如其中有文件被占用），自动把这批拆开逐个重试，
        /// 这样既能拿到「哪个文件、什么原因」的明细，又不至于每次都慢。
        /// </summary>
        public static QingLiJieGuo QingLi(
            IEnumerable<ChatFile> wenJian,
            IProgress<QingLiJinDu> jinDu = null,
            CancellationToken quXiao = default,
            PiLiangShanChuWeiTuo piLiangShanChu = null,
            ShanChuWeiTuo danGeShanChu = null)
        {
            var jieGuo = new QingLiJieGuo();
            if (wenJian == null) return jieGuo;

            piLiangShanChu ??= RecycleBin.ShanChuPiLiang;
            danGeShanChu ??= RecycleBin.ShanChu;

            List<ChatFile> quanBu = wenJian.Where(w => w != null).ToList();
            int zongShu = quanBu.Count;
            jinDu?.Report(new QingLiJinDu(0, zongShu));

            for (int qiShi = 0; qiShi < zongShu; qiShi += MeiPiShuLiang)
            {
                if (quXiao.IsCancellationRequested) break;

                List<ChatFile> yiPi = quanBu.GetRange(qiShi, Math.Min(MeiPiShuLiang, zongShu - qiShi));
                List<string> luJing = yiPi.Select(w => w.LuJing).ToList();

                if (piLiangShanChu(luJing, out _))
                {
                    jieGuo.ChengGongShu += yiPi.Count;
                    jieGuo.ShiFangZiJie += yiPi.Sum(w => w.DaXiao);
                }
                else
                {
                    // 整批失败：拆开逐个重试，把真删掉的算成功，剩下的记原因
                    foreach (ChatFile w in yiPi)
                    {
                        if (quXiao.IsCancellationRequested) break;

                        if (danGeShanChu(w.LuJing, out string cuoWu))
                        {
                            jieGuo.ChengGongShu++;
                            jieGuo.ShiFangZiJie += w.DaXiao;
                        }
                        else
                        {
                            string wenJianMing = string.IsNullOrEmpty(w.LuJing)
                                ? "（未知文件）"
                                : System.IO.Path.GetFileName(w.LuJing);
                            jieGuo.ShiBaiXiang.Add($"{wenJianMing}：{cuoWu}");
                        }
                    }
                }

                jinDu?.Report(new QingLiJinDu(Math.Min(qiShi + yiPi.Count, zongShu), zongShu));
            }

            jieGuo.YiQuXiao = quXiao.IsCancellationRequested;
            return jieGuo;
        }

        /// <summary>逐个删除（保留旧接口，便于测试和向后兼容）</summary>
        public static QingLiJieGuo QingLi(IEnumerable<ChatFile> wenJian, ShanChuWeiTuo shanChu)
        {
            var jieGuo = new QingLiJieGuo();
            if (wenJian == null) return jieGuo;

            shanChu ??= RecycleBin.ShanChu;

            foreach (ChatFile w in wenJian)
            {
                if (w == null) continue;

                if (shanChu(w.LuJing, out string cuoWu))
                {
                    jieGuo.ChengGongShu++;
                    jieGuo.ShiFangZiJie += w.DaXiao;
                }
                else
                {
                    string wenJianMing = string.IsNullOrEmpty(w.LuJing)
                        ? "（未知文件）"
                        : System.IO.Path.GetFileName(w.LuJing);
                    jieGuo.ShiBaiXiang.Add($"{wenJianMing}：{cuoWu}");
                }
            }

            return jieGuo;
        }
    }
}
