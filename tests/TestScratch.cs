using System;
using System.IO;

namespace BiuBiuOrigin.Tests;

/// <summary>
/// 测试用的临时目录工厂 —— 「测试进程往哪儿写临时文件」的<b>唯一</b>入口。
/// <para>
/// <b>为什么不直接 <c>Path.GetTempPath()</c></b>：某些加固环境的 .NET 进程令牌里没有完整性级别
/// （<c>S-1-16-*</c> 组缺失），于是<em>任何</em>由 CLR 发起的文件创建/写入都返回
/// <c>0x80070005 (E_ACCESSDENIED)</c>，而同机上的 <c>cmd</c>/PowerShell 子进程照常可写。
/// 实测症状极具误导性：<c>Directory.CreateDirectory</c> 在 10ms 内失败、目录根本没被创建，
/// 看起来像「临时目录被占用」，其实是**整个 .NET 进程写不了盘**。
/// </para>
/// <para>
/// 这里的策略是<b>多根探测</b>而不是假定某一个根可用：依次尝试
/// <c>BIUBIU_TEST_TMP</c> 环境变量、<c>Path.GetTempPath()</c>、工程根的
/// <c>.testtmp/</c>（被 <c>.gitignore</c> 忽略），用<b>实际写入一个探针文件</b>来判定，
/// 第一个成功的作为本次进程的根。全都不行时抛出带诊断信息的异常，
/// 而不是让每个用例各自报「拒绝访问」。
/// </para>
/// </summary>
public static class TestScratch
{
    private static string? _root;

    /// <summary>本次测试进程实际可写的临时根目录（首次调用时探测并缓存）。</summary>
    public static string Root
    {
        get
        {
            if (_root is null)
            {
                _root = Probe();
            }
            return _root;
        }
    }

    /// <summary>在临时根下建一个带前缀的唯一目录，已创建好。</summary>
    /// <param name="prefix">目录名前缀（便于失败时辨认是谁建的）。</param>
    /// <returns>新建目录的绝对路径。</returns>
    public static string NewDirectory(string prefix)
    {
        string path = Path.Combine(Root, prefix + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>在临时根下算一个带前缀的唯一路径（<b>不</b>创建）。</summary>
    /// <param name="prefix">路径名前缀。</param>
    /// <returns>唯一的绝对路径，调用方自己决定要不要建。</returns>
    public static string NewPath(string prefix) => Path.Combine(Root, prefix + Guid.NewGuid().ToString("N"));

    /// <summary>尽力删除（清理失败不影响用例结论）。</summary>
    /// <param name="path">要删的目录或文件。</param>
    public static void TryDelete(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return;
        }
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>逐根探测「能不能真的写」，第一个成功的即选为根。</summary>
    private static string Probe()
    {
        string? projectRoot = FindProjectRoot();
        string[] candidates =
        {
            Environment.GetEnvironmentVariable("BIUBIU_TEST_TMP") ?? string.Empty,
            Path.GetTempPath(),
            projectRoot is null ? string.Empty : Path.Combine(projectRoot, ".testtmp"),
        };

        var failures = new System.Collections.Generic.List<string>();
        foreach (string candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }
            try
            {
                Directory.CreateDirectory(candidate);
                string probe = Path.Combine(candidate, ".write-probe-" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return candidate;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                failures.Add("  " + candidate + " → " + exception.GetType().Name + " 0x"
                    + exception.HResult.ToString("X8"));
            }
        }

        throw new InvalidOperationException(string.Concat(
            "找不到任何可写的临时目录，测试无法现场生成 data/generated。\n",
            "问题不在业务代码：某些加固环境下 .NET 进程令牌缺少完整性级别（S-1-16-*），",
            "CLR 发起的文件写入一律 E_ACCESSDENIED，而同机的 cmd/PowerShell 子进程可写。\n",
            "请设置环境变量 BIUBIU_TEST_TMP 指向一个 .NET 可写的目录，然后重跑。\n",
            "已尝试：\n",
            string.Join("\n", failures)));
    }

    /// <summary>向上找工程根（以 <c>BiuBiuOrigin.csproj</c> 为标记），找不到返回 null。</summary>
    private static string? FindProjectRoot()
    {
        DirectoryInfo? directory;
        try
        {
            directory = new DirectoryInfo(AppContext.BaseDirectory);
        }
        catch (ArgumentException)
        {
            return null;
        }
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "BiuBiuOrigin.csproj")))
            {
                return directory.FullName;
            }
            directory = directory.Parent;
        }
        return null;
    }
}