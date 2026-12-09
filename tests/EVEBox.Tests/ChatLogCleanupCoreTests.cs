using EVEBox.OtherTools.ChatLog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Xunit;

namespace EVEBox.Tests;

/// <summary>
/// 聊天记录清理的筛选逻辑。
///
/// 三件事最容易出错，这里都钉住：
///   ① 时间基准必须是「本地时间」（文件名里的 UTC 已在索引阶段换算，直接用 UTC 会错 8 小时）；
///   ② 边界：恰好 N 天前的文件保留，比它早一秒的才删；
///   ③ 日期解析不出来的文件宁可不删——删错了捞回来很麻烦。
/// </summary>
public class ChatLogCleanupCoreTests : IDisposable
{
    private readonly string _root;
    private readonly DateTime _jinTian = new DateTime(2026, 12, 10, 14, 30, 0);

    public ChatLogCleanupCoreTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "evebox_chatclean_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private ChatFile WenJian(string ming, DateTime benDi, long daXiao = 1000)
    {
        // 本地时间比 UTC 快 8 小时；MinValue 代表「日期解析失败」，不能再减
        DateTime utc = benDi == DateTime.MinValue ? DateTime.MinValue : benDi.AddHours(-8);

        return new ChatFile
        {
            LuJing = Path.Combine(_root, ming),
            PinDao = "本地",
            JiaoSeId = "1",
            BenDiShiJian = benDi,
            UtcShiJian = utc,
            DaXiao = daXiao
        };
    }

    // ---------------- 边界 ----------------

    [Fact]
    public void 恰好保留天数之内的文件不删()
    {
        // 今天 2026-12-10，保留 30 天 → 截止 2026-11-10 00:00
        var qiaHao = WenJian("qiaHao.txt", new DateTime(2026, 11, 10, 0, 0, 0));
        var xin = WenJian("xin.txt", new DateTime(2026, 12, 1, 8, 0, 0));

        var jieGuo = ChatLogCleanupCore.XuanZe(new[] { qiaHao, xin }, _jinTian, 30);

        Assert.True(jieGuo.Kong);
        Assert.Equal(0, jieGuo.TiaoGuoShu);
    }

    [Fact]
    public void 比截止时间早一秒的文件会被选中()
    {
        var chaoQi = WenJian("chaoQi.txt", new DateTime(2026, 11, 9, 23, 59, 59));

        var jieGuo = ChatLogCleanupCore.XuanZe(new[] { chaoQi }, _jinTian, 30);

        Assert.Single(jieGuo.WenJian);
        Assert.Equal("chaoQi.txt", Path.GetFileName(jieGuo.WenJian[0].LuJing));
    }

    [Fact]
    public void 截止时间取当天零点而不是当前时刻()
    {
        // 保留 1 天，今天 14:30 → 截止 2026-12-09 00:00。
        // 若拿「现在-24小时」当界限，12-09 08:00 的文件会被误删。
        var zuoTianZaoShang = WenJian("zuoTian.txt", new DateTime(2026, 12, 9, 8, 0, 0));

        var jieGuo = ChatLogCleanupCore.XuanZe(new[] { zuoTianZaoShang }, _jinTian, 1);

        Assert.True(jieGuo.Kong);
    }

    // ---------------- 日期异常 ----------------

    [Fact]
    public void 日期无法识别的文件不删且计入跳过()
    {
        var huai = WenJian("huai.txt", DateTime.MinValue);
        var chaoQi = WenJian("chaoQi.txt", new DateTime(2020, 1, 1));

        var jieGuo = ChatLogCleanupCore.XuanZe(new[] { huai, chaoQi }, _jinTian, 30);

        Assert.Single(jieGuo.WenJian);
        Assert.Equal(1, jieGuo.TiaoGuoShu);
        Assert.Equal("chaoQi.txt", Path.GetFileName(jieGuo.WenJian[0].LuJing));
    }

    // ---------------- 统计 ----------------

    [Fact]
    public void 汇总数量体积与时间范围()
    {
        var a = WenJian("a.txt", new DateTime(2026, 1, 5), 1000);
        var b = WenJian("b.txt", new DateTime(2026, 6, 20), 2500);
        var c = WenJian("c.txt", new DateTime(2026, 12, 1), 999);   // 未超期

        var jieGuo = ChatLogCleanupCore.XuanZe(new[] { a, b, c }, _jinTian, 30);

        Assert.Equal(2, jieGuo.ShuLiang);
        Assert.Equal(3500, jieGuo.ZiJieShu);
        Assert.Equal(new DateTime(2026, 1, 5), jieGuo.ZuiZao);
        Assert.Equal(new DateTime(2026, 6, 20), jieGuo.ZuiWan);
    }

    [Fact]
    public void 结果按时间升序排列()
    {
        var jieGuo = ChatLogCleanupCore.XuanZe(new[]
        {
            WenJian("wan.txt", new DateTime(2026, 8, 1)),
            WenJian("zao.txt", new DateTime(2026, 1, 1)),
            WenJian("zhong.txt", new DateTime(2026, 4, 1)),
        }, _jinTian, 30);

        Assert.Equal(new[] { "zao.txt", "zhong.txt", "wan.txt" },
            jieGuo.WenJian.Select(w => Path.GetFileName(w.LuJing)).ToArray());
    }

    [Fact]
    public void 空集合不抛异常()
    {
        Assert.True(ChatLogCleanupCore.XuanZe((IEnumerable<ChatFile>)null!, _jinTian, 30).Kong);
        Assert.True(ChatLogCleanupCore.XuanZe(new List<ChatFile>(), _jinTian, 30).Kong);
        Assert.True(ChatLogCleanupCore.XuanZe((IEnumerable<ChatCharacter>)null!, _jinTian, 30).Kong);
    }

    // ---------------- 天数规范化 ----------------

    [Theory]
    [InlineData(0, ChatLogCleanupCore.ZuiShaoBaoLiuTianShu)]
    [InlineData(-5, ChatLogCleanupCore.ZuiShaoBaoLiuTianShu)]
    [InlineData(99999, ChatLogCleanupCore.ZuiDuoBaoLiuTianShu)]
    [InlineData(30, 30)]
    public void 天数被收进合法区间(int shuRu, int qiDai)
    {
        Assert.Equal(qiDai, ChatLogCleanupCore.GuiFanBaoLiuTianShu(shuRu));
    }

    [Fact]
    public void 零天不会被当成清空全部()
    {
        // 下限是 1 天：哪怕调用方传 0，也只清「今天零点之前」的
        var jinTianZaoShang = WenJian("jinTian.txt", new DateTime(2026, 12, 10, 0, 0, 0));

        var jieGuo = ChatLogCleanupCore.XuanZe(new[] { jinTianZaoShang }, _jinTian, 0);

        Assert.True(jieGuo.Kong);
    }

    // ---------------- 按角色 ----------------

    [Fact]
    public void 只统计被选中角色下的文件()
    {
        var jia = new ChatCharacter { Id = "111", MingCheng = "甲" };
        jia.PinDaoBiao["本地"] = new List<ChatFile> { WenJian("j1.txt", new DateTime(2020, 1, 1)) };
        jia.PinDaoBiao["舰队"] = new List<ChatFile> { WenJian("j2.txt", new DateTime(2020, 2, 1)) };

        var yi = new ChatCharacter { Id = "222", MingCheng = "乙" };
        yi.PinDaoBiao["本地"] = new List<ChatFile> { WenJian("y1.txt", new DateTime(2020, 3, 1)) };

        var jieGuo = ChatLogCleanupCore.XuanZe(new[] { jia }, _jinTian, 30);

        // 甲的两个频道都算，乙的一个都不算
        Assert.Equal(2, jieGuo.ShuLiang);
        Assert.All(jieGuo.WenJian, w => Assert.DoesNotContain("y1.txt", w.LuJing));
    }

    [Fact]
    public void 单角色待清理数量用于列表实时显示()
    {
        var jia = new ChatCharacter { Id = "111", MingCheng = "甲" };
        jia.PinDaoBiao["本地"] = new List<ChatFile>
        {
            WenJian("a.txt", new DateTime(2020, 1, 1)),
            WenJian("b.txt", new DateTime(2026, 12, 5)),   // 5 天前，30 天内保留
        };

        Assert.Equal(1, ChatLogCleanupCore.JiSuanDaiQingLiShu(jia, _jinTian, 30));
        Assert.Equal(0, ChatLogCleanupCore.JiSuanDaiQingLiShu(jia, _jinTian, 3650));
        Assert.Equal(0, ChatLogCleanupCore.JiSuanDaiQingLiShu(null, _jinTian, 30));
    }

    // ---------------- 执行删除 ----------------

    [Fact]
    public void 删除成功时累计数量与体积()
    {
        var wenJian = new[]
        {
            WenJian("a.txt", new DateTime(2020, 1, 1), 1000),
            WenJian("b.txt", new DateTime(2020, 2, 1), 2000),
        };

        var jieGuo = ChatLogCleanupCore.QingLi(wenJian, (string p, out string e) => { e = null!; return true; });

        Assert.Equal(2, jieGuo.ChengGongShu);
        Assert.Equal(3000, jieGuo.ShiFangZiJie);
        Assert.Equal(0, jieGuo.ShiBaiShu);
        Assert.True(jieGuo.YouBianHua);
    }

    [Fact]
    public void 删除失败时记录文件名与原因()
    {
        var wenJian = new[] { WenJian("beizhanyong.txt", new DateTime(2020, 1, 1)) };

        var jieGuo = ChatLogCleanupCore.QingLi(wenJian,
            (string p, out string e) => { e = "文件被占用"; return false; });

        Assert.Equal(0, jieGuo.ChengGongShu);
        Assert.Equal(1, jieGuo.ShiBaiShu);
        Assert.Contains("beizhanyong.txt", jieGuo.ShiBaiXiang[0]);
        Assert.Contains("文件被占用", jieGuo.ShiBaiXiang[0]);
        Assert.False(jieGuo.YouBianHua);
    }

    [Fact]
    public void 真实文件会被移出原位置()
    {
        string p1 = Path.Combine(_root, "real1.txt");
        string p2 = Path.Combine(_root, "real2.txt");
        File.WriteAllText(p1, "聊天记录");
        File.WriteAllText(p2, "聊天记录");

        var wenJian = new[]
        {
            new ChatFile { LuJing = p1, BenDiShiJian = new DateTime(2020, 1, 1), DaXiao = new FileInfo(p1).Length },
            new ChatFile { LuJing = p2, BenDiShiJian = new DateTime(2020, 1, 1), DaXiao = new FileInfo(p2).Length },
        };

        var jieGuo = ChatLogCleanupCore.QingLi(wenJian);

        Assert.Equal(2, jieGuo.ChengGongShu);
        Assert.False(File.Exists(p1));
        Assert.False(File.Exists(p2));
    }

    [Fact]
    public void 目录里的其他文件不受影响()
    {
        // 清理只针对传进来的 ChatFile，不会去扫目录
        string other = Path.Combine(_root, "用户自己放的.txt");
        File.WriteAllText(other, "别删我");

        string target = Path.Combine(_root, "yichuli.txt");
        File.WriteAllText(target, "删我");

        ChatLogCleanupCore.QingLi(new[]
        {
            new ChatFile { LuJing = target, BenDiShiJian = new DateTime(2020, 1, 1), DaXiao = 100 }
        });

        Assert.False(File.Exists(target));
        Assert.True(File.Exists(other));
    }

    // ---------------- 分批清理 ----------------

    /// <summary>同步记录进度，避开 Progress&lt;T&gt; 的跨线程投递</summary>
    private sealed class JiLuJinDu : IProgress<QingLiJinDu>
    {
        public List<QingLiJinDu> JiLu { get; } = new List<QingLiJinDu>();
        public void Report(QingLiJinDu value) => JiLu.Add(value);
    }

    /// <summary>总是在成功的逐个删除实现（用于填充不关心的参数）</summary>
    private static bool ZongShiChengGong(string luJing, out string cuoWu)
    {
        cuoWu = null!;
        return true;
    }

    private ChatFile[] ZaoYiPiWenJian(int shuLiang)
        => Enumerable.Range(0, shuLiang)
            .Select(i => WenJian($"p{i:D5}.txt", new DateTime(2020, 1, 1), 10))
            .ToArray();

    [Fact]
    public void 少量文件只提交一次批量调用()
    {
        // 5 个文件 < 每批 200 → 应该只调一次系统接口，而不是调 5 次
        int ciShu = 0;
        var wenJian = ZaoYiPiWenJian(5);

        var jieGuo = ChatLogCleanupCore.QingLi(wenJian, null, CancellationToken.None,
            (IReadOnlyList<string> ps, out string e) => { ciShu++; e = null!; return true; }, ZongShiChengGong);

        Assert.Equal(1, ciShu);
        Assert.Equal(5, jieGuo.ChengGongShu);
        Assert.Equal(50, jieGuo.ShiFangZiJie);
    }

    [Fact]
    public void 大批量按批拆分提交()
    {
        // 401 个 → 200 + 200 + 1，共 3 次调用（而旧实现是 401 次）
        int ciShu = 0;
        var wenJian = ZaoYiPiWenJian(ChatLogCleanupCore.MeiPiShuLiang * 2 + 1);

        var jieGuo = ChatLogCleanupCore.QingLi(wenJian, null, CancellationToken.None,
            (IReadOnlyList<string> ps, out string e) => { ciShu++; e = null!; return true; }, ZongShiChengGong);

        Assert.Equal(3, ciShu);
        Assert.Equal(wenJian.Length, jieGuo.ChengGongShu);
        Assert.Equal(0, jieGuo.ShiBaiShu);
    }

    [Fact]
    public void 整批失败时回退逐个并记录失败原因()
    {
        // 批量接口整体报错（比如批里有文件被占用）→ 拆开逐个重试，
        // 能删的算成功，删不掉的记下文件名和原因
        var wenJian = ZaoYiPiWenJian(3);

        var jieGuo = ChatLogCleanupCore.QingLi(wenJian, null, CancellationToken.None,
            (IReadOnlyList<string> ps, out string e) => { e = "批量失败"; return false; },
            (string p, out string e) =>
            {
                if (p.EndsWith("p00001.txt")) { e = "文件被占用"; return false; }
                e = null!; return true;
            });

        Assert.Equal(2, jieGuo.ChengGongShu);
        Assert.Equal(1, jieGuo.ShiBaiShu);
        Assert.Contains("p00001.txt", jieGuo.ShiBaiXiang[0]);
        Assert.Contains("文件被占用", jieGuo.ShiBaiXiang[0]);
    }

    [Fact]
    public void 进度回调报告起点与终点()
    {
        var jiLu = new JiLuJinDu();
        var wenJian = ZaoYiPiWenJian(ChatLogCleanupCore.MeiPiShuLiang + 2);   // 两批

        ChatLogCleanupCore.QingLi(wenJian, jiLu, CancellationToken.None,
            (IReadOnlyList<string> ps, out string e) => { e = null!; return true; }, ZongShiChengGong);

        Assert.True(jiLu.JiLu.Count >= 3);            // 起点 + 每批一次
        Assert.Equal(0, jiLu.JiLu[0].YiWanCheng);
        Assert.Equal(wenJian.Length, jiLu.JiLu[^1].YiWanCheng);
        Assert.Equal(100, jiLu.JiLu[^1].BaiFenBi);
    }

    [Fact]
    public void 取消后不再处理后续批次()
    {
        int ciShu = 0;
        using var cts = new CancellationTokenSource();
        var wenJian = ZaoYiPiWenJian(ChatLogCleanupCore.MeiPiShuLiang * 3);

        var jieGuo = ChatLogCleanupCore.QingLi(wenJian, null, cts.Token,
            (IReadOnlyList<string> ps, out string e) =>
            {
                ciShu++;
                if (ciShu == 1) cts.Cancel();   // 第一批之后就取消
                e = null!; return true;
            }, ZongShiChengGong);

        Assert.Equal(1, ciShu);
        Assert.Equal(ChatLogCleanupCore.MeiPiShuLiang, jieGuo.ChengGongShu);
        Assert.True(jieGuo.YiQuXiao);
    }

    [Fact]
    public void 默认路径用批量删除真文件()
    {
        // 不注入任何委托，走真实的 RecycleBin.ShanChuPiLiang，验证批量确实把文件送走了
        var paths = Enumerable.Range(0, 3).Select(i => Path.Combine(_root, $"batch{i}.txt")).ToArray();
        foreach (string p in paths) File.WriteAllText(p, "聊天记录");

        var wenJian = paths.Select(p => new ChatFile
        {
            LuJing = p,
            BenDiShiJian = new DateTime(2020, 1, 1),
            DaXiao = new FileInfo(p).Length
        }).ToArray();

        var jieGuo = ChatLogCleanupCore.QingLi(wenJian);

        Assert.Equal(3, jieGuo.ChengGongShu);
        Assert.All(paths, p => Assert.False(File.Exists(p)));
    }
}
