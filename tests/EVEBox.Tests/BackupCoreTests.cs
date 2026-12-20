using EVEBox.Features.Backup;
using EVEBox.Features.ConfigSync;
using System;
using System.IO;
using Xunit;

namespace EVEBox.Tests;

/// <summary>
/// 备份/还原的纯业务逻辑。
///
/// 这些用例原先写不出来：逻辑和弹窗混在 BeiFenService 里，
/// 一跑就会弹 WinForms 对话框。抽出 BeiFenHeXin 后业务判断可以独立验证，
/// 界面层只剩「问一句 → 调这里 → 提示一句」。
/// </summary>
public class BackupCoreTests : IDisposable
{
    private readonly string _root;
    private readonly BackupCore _core = new BackupCore();

    public BackupCoreTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "evebox_beifen_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private string PathOf(string name) => Path.Combine(_root, name);

    // ---------------- 整目录备份 ----------------

    [Fact]
    public void WholeFolderBackupReturnsBackupPath()
    {
        string source = PathOf("config");
        Directory.CreateDirectory(source);
        File.WriteAllText(Path.Combine(source, "core_user_1.dat"), "数据");
        string backupRoot = PathOf("backup");

        var result = _core.BackupWholeFolder(
            source,
            basePath =>
            {
                string target = Path.Combine(basePath, "backup_20261002");
                Directory.CreateDirectory(target);
                foreach (string f in Directory.GetFiles(source))
                    File.Copy(f, Path.Combine(target, Path.GetFileName(f)), true);
                return target;
            },
            backupRoot);

        Assert.True(result.Success, result.Message);
        Assert.Null(result.Message);
        Assert.Equal(Path.Combine(backupRoot, "backup_20261002"), result.Path);
        Assert.True(File.Exists(Path.Combine(result.Path, "core_user_1.dat")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void WholeFolderBackupFailsWithoutCurrentFolder(string currentFolder)
    {
        var result = _core.BackupWholeFolder(currentFolder, _ => PathOf("x"), PathOf("backup"));

        Assert.False(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
    }

    [Fact]
    public void WholeFolderBackupFailsWhenCurrentFolderMissing()
    {
        var result = _core.BackupWholeFolder(
            PathOf("not_exist"), _ => PathOf("x"), PathOf("backup"));

        Assert.False(result.Success);
    }

    [Fact]
    public void WholeFolderBackupTurnsExceptionIntoFailureResult()
    {
        string source = PathOf("config2");
        Directory.CreateDirectory(source);

        var result = _core.BackupWholeFolder(
            source,
            _ => throw new IOException("磁盘满了"),
            PathOf("backup"));

        Assert.False(result.Success);
        Assert.Contains("磁盘满了", result.Message);
    }

    [Fact]
    public void WholeFolderBackupFailsWhenActionReturnsNoPath()
    {
        string source = PathOf("config3");
        Directory.CreateDirectory(source);

        var result = _core.BackupWholeFolder(source, _ => null, PathOf("backup"));

        Assert.False(result.Success);
    }

    // ---------------- 单文件备份 ----------------

    [Fact]
    public void SingleFileBackupCreatesFolderAndKeepsMultipleCopies()
    {
        string file = PathOf("core_user_7.dat");
        File.WriteAllText(file, "新内容");
        string backupRoot = PathOf("backup_single");
        DateTime shiJian = new DateTime(2026, 12, 16, 4, 15, 0);

        var first = _core.BackupSingleFile(file, backupRoot, shiJian);
        Assert.True(first.Success, first.Message);
        Assert.EndsWith("core_user_7_20261216_041500.dat", first.Path);

        File.WriteAllText(file, "又一份");
        var second = _core.BackupSingleFile(file, backupRoot, shiJian);
        Assert.True(second.Success, second.Message);
        Assert.EndsWith("core_user_7_20261216_041500_2.dat", second.Path);

        // 两次备份都在，不再覆盖上一次的
        Assert.True(File.Exists(first.Path));
        Assert.True(File.Exists(second.Path));
        Assert.Equal("新内容", File.ReadAllText(first.Path));
        Assert.Equal("又一份", File.ReadAllText(second.Path));
    }

    [Fact]
    public void SingleFileBackupRefreshesLastWriteTime()
    {
        string file = PathOf("core_user_8.dat");
        File.WriteAllText(file, "内容");
        File.SetLastWriteTime(file, DateTime.Now.AddDays(-30));

        var result = _core.BackupSingleFile(file, PathOf("backup_time"));

        Assert.True(result.Success, result.Message);
        // 备份时间应当接近现在，而不是沿用源文件的旧时间
        Assert.True((DateTime.Now - File.GetLastWriteTime(result.Path)).TotalMinutes < 5,
            "备份文件时间应当刷新为当前时间");
    }

    [Fact]
    public void SingleFileBackupFailsWhenSourceMissing()
    {
        var result = _core.BackupSingleFile(PathOf("missing.dat"), PathOf("backup"));

        Assert.False(result.Success);
        Assert.Contains("不存在", result.Message);
    }

    [Fact]
    public void SingleFileBackupCreatesMissingTargetFolder()
    {
        string file = PathOf("core_user_9.dat");
        File.WriteAllText(file, "内容");
        string newFolder = PathOf("auto_created");

        var result = _core.BackupSingleFile(file, newFolder);

        Assert.True(result.Success, result.Message);
        Assert.True(Directory.Exists(newFolder));
    }

    [Fact]
    public void GetBackupFoldersRecognizesTimestampedAndLegacyBackups()
    {
        string root = PathOf("scan");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "core_char_111_20261216_041500.dat"), "x");
        File.WriteAllText(Path.Combine(root, "core_char_111_20261216_041500_2.dat"), "x");
        File.WriteAllText(Path.Combine(root, "core_user_7.dat"), "x");
        File.WriteAllText(Path.Combine(root, "not_a_backup.dat"), "x");

        var manager = new FileSyncManager();
        var list = manager.GetBackupFolders(root);

        Assert.Equal(3, list.Count);
        Assert.Contains(list, b => b.Name == "core_char_111_20261216_041500.dat");
        Assert.Contains(list, b => b.Name == "core_char_111_20261216_041500_2.dat");
        Assert.Contains(list, b => b.Name == "core_user_7.dat");
        Assert.DoesNotContain(list, b => b.Name == "not_a_backup.dat");
    }

    // ---------------- 还原 ----------------

    [Fact]
    public void RestoreSingleFileOverwritesTargetFile()
    {
        string backupFile = PathOf("backup_file.dat");
        File.WriteAllText(backupFile, "备份内容");
        string target = PathOf("target");
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "backup_file.dat"), "被覆盖内容");

        BackupItem item = new BackupItem { Name = "backup_file.dat", Path = backupFile, IsFile = true };
        var result = _core.Restore(item, target, null);

        Assert.True(result.Success, result.Message);
        Assert.Equal("备份内容", File.ReadAllText(Path.Combine(target, "backup_file.dat")));
    }

    [Theory]
    [InlineData("core_char_2112337288.dat", "core_char_2112337288.dat")]
    [InlineData("core_char_2112337288_20261216_041500.dat", "core_char_2112337288.dat")]
    [InlineData("core_char_2112337288_20261216_041500_2.dat", "core_char_2112337288.dat")]
    [InlineData("core_user_123_20261216_041500.dat", "core_user_123.dat")]
    [InlineData("backup_file.dat", "backup_file.dat")]
    public void JieXiYuanShiWenJianMingStripsTimestamp(string backupName, string expected)
    {
        Assert.Equal(expected, BackupCore.JieXiYuanShiWenJianMing(backupName));
    }

    [Fact]
    public void RestoreTimestampedBackupWritesOriginalFileName()
    {
        string backupFile = PathOf("core_char_2112337288_20261216_041500.dat");
        File.WriteAllText(backupFile, "备份内容");
        string target = PathOf("target_timestamp");
        Directory.CreateDirectory(target);

        BackupItem item = new BackupItem
        {
            Name = Path.GetFileName(backupFile),
            Path = backupFile,
            IsFile = true
        };
        var result = _core.Restore(item, target, null);

        Assert.True(result.Success, result.Message);
        // 写回游戏认的原名，而不是带时间戳的备份文件名
        Assert.True(File.Exists(Path.Combine(target, "core_char_2112337288.dat")));
        Assert.False(File.Exists(Path.Combine(target, "core_char_2112337288_20261216_041500.dat")));
    }

    [Fact]
    public void RestoreFolderInvokesCopyDirectoryAction()
    {
        string target = PathOf("target_folder");
        Directory.CreateDirectory(target);
        bool invoked = false;

        BackupItem item = new BackupItem { Name = "backup_dir", Path = PathOf("backup_dir"), IsFile = false };
        var result = _core.Restore(item, target, (source, destination) =>
        {
            invoked = true;
            Assert.Equal(item.Path, source);
            Assert.Equal(target, destination);
        });

        Assert.True(result.Success, result.Message);
        Assert.True(invoked, "目录备份应当走目录复制动作");
    }

    [Fact]
    public void RestoreFailsWhenTargetFolderInvalid()
    {
        BackupItem item = new BackupItem { Name = "x.dat", Path = PathOf("x.dat"), IsFile = true };

        var result = _core.Restore(item, PathOf("not_exist"), null);

        Assert.False(result.Success);
    }

    [Fact]
    public void RestoreFailsWhenItemIsNull()
    {
        string target = PathOf("target2");
        Directory.CreateDirectory(target);

        var result = _core.Restore(null, target, null);

        Assert.False(result.Success);
    }

    [Fact]
    public void RestoreFolderFailsWhenCopyActionMissing()
    {
        string target = PathOf("target3");
        Directory.CreateDirectory(target);

        BackupItem item = new BackupItem { Name = "d", Path = PathOf("d"), IsFile = false };
        var result = _core.Restore(item, target, null);

        Assert.False(result.Success);
    }

    [Fact]
    public void RestoreTurnsCopyExceptionIntoFailureResult()
    {
        string target = PathOf("target4");
        Directory.CreateDirectory(target);

        BackupItem item = new BackupItem { Name = "d", Path = PathOf("d"), IsFile = false };
        var result = _core.Restore(item, target, (_, __) => throw new IOException("目标被占用"));

        Assert.False(result.Success);
        Assert.Contains("目标被占用", result.Message);
    }

    // ---------------- 还原前是否需要关闭客户端 ----------------

    [Fact]
    public void 单个文件还原不要求关闭客户端()
    {
        // 单文件备份只覆盖某一个角色 / 账户的 .dat，
        // 当前登录的往往是别的角色，那个文件没被占用，不该强制关掉所有客户端
        BackupItem item = new BackupItem { Name = "core_char_1.dat", Path = PathOf("a"), IsFile = true };

        Assert.False(BackupCore.RequiresClientClosed(item));
    }

    [Fact]
    public void 整个文件夹还原仍要求关闭客户端()
    {
        BackupItem item = new BackupItem { Name = "整份备份", Path = PathOf("a"), IsFile = false };

        Assert.True(BackupCore.RequiresClientClosed(item));
    }

    [Fact]
    public void 备份项为空时不要求关闭客户端()
    {
        Assert.False(BackupCore.RequiresClientClosed(null));
    }

    // ---------------- 还原失败时的提示文案 ----------------

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    public void 单文件被占用时给出可照做的中文提示(Type exceptionType)
    {
        var item = new BackupItem { Name = "core_char_1.dat", Path = PathOf("a"), IsFile = true };
        var ex = (Exception)Activator.CreateInstance(exceptionType, "The process cannot access the file")!;

        string msg = BackupCore.DescribeRestoreFailure(item, ex);

        Assert.Contains("文件正被占用", msg);
        Assert.Contains("客户端", msg);
        // 不再把英文系统异常直接甩给用户
        Assert.DoesNotContain("The process cannot access", msg);
    }

    [Fact]
    public void 整个文件夹还原失败时保留原始异常信息()
    {
        BackupItem item = new BackupItem { Name = "整份备份", Path = PathOf("a"), IsFile = false };
        var ex = new IOException("磁盘已满");

        Assert.Equal("磁盘已满", BackupCore.DescribeRestoreFailure(item, ex));
    }

    [Fact]
    public void 单文件还原遇到其他异常时不做改写()
    {
        // 只有「文件被占用」这一类才换成友好提示，别的错误照实说
        BackupItem item = new BackupItem { Name = "a.dat", Path = PathOf("a"), IsFile = true };
        var ex = new InvalidOperationException("路径非法");

        Assert.Equal("路径非法", BackupCore.DescribeRestoreFailure(item, ex));
    }

    [Fact]
    public void 单文件真实被锁时还原返回友好提示()
    {
        // 端到端：真的独占打开目标文件，模拟客户端占用
        string target = PathOf("lockedTarget");
        Directory.CreateDirectory(target);

        string source = PathOf("locked.dat");
        File.WriteAllText(source, "backup content");

        string dest = Path.Combine(target, "locked.dat");
        File.WriteAllText(dest, "current content");

        using (var hold = new FileStream(dest, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var item = new BackupItem { Name = "locked.dat", Path = source, IsFile = true };
            var result = _core.Restore(item, target, null);

            Assert.False(result.Success);
            Assert.Contains("文件正被占用", result.Message);
        }
    }
}
