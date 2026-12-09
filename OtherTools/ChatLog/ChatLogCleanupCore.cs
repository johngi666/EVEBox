using EVEBox.Common.Shared;
using System;
using System.Collections.Generic;
using System.Linq;

namespace EVEBox.OtherTools.ChatLog
{
    /// <summary>删除一个文件的动作（返回是否成功；失败时给出原因）。默认走回收站，可注入便于测试。</summary>
    public delegate bool ShanChuWeiTuo(string luJing, out string cuoWu);

    /// <summary>一次清理的结果</summary>
    public class QingLiJieGuo
    {
        /// <summary>成功送进回收站的文件数</summary>
        public int ChengGongShu { get; set; }

        /// <summary>释放的字节数</summary>
        public long ShiFangZiJie { get; set; }

        /// <summary>失败的文件及原因（"文件名：原因"）</summary>
        public List<string> ShiBaiXiang { get; } = new List<string>();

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

        /// <summary>
        /// 执行删除：逐个送回收站，统计成功/失败。
        /// 默认走 <see cref="RecycleBin.ShanChu"/>；测试可注入自定义动作。
        /// </summary>
        public static QingLiJieGuo QingLi(IEnumerable<ChatFile> wenJian, ShanChuWeiTuo shanChu = null)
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
