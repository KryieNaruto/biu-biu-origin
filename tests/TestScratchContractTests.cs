using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests;

/// <summary>
/// 钉住「测试临时目录只有一个入口」这条契约。
/// <para>
/// 背景：某些加固环境的 .NET 进程令牌缺少完整性级别（<c>S-1-16-*</c>），
/// CLR 发起的文件创建/写入一律 <c>E_ACCESSDENIED</c>，而 <c>cmd</c>/PowerShell 子进程照常可写。
/// 症状是 <c>Directory.CreateDirectory(Path.GetTempPath() + ...)</c> 在 10ms 内失败、
/// 目录根本没被创建，报错看着像「临时目录被占用」，排查成本极高（本轮为此绕了很久）。
/// </para>
/// <para>
/// 所以：<b>任何用例都不许直接调 <c>Path.GetTempPath()</c></b>，必须走
/// <see cref="TestScratch"/>，由它逐根探测「能不能真的写」再决定落到哪。
/// 这条用例把「绕过入口」钉死在编译产物之外 —— 它读源码。
/// </para>
/// </summary>
[TestClass]
public sealed class TestScratchContractTests
{
    /// <summary>整个 tests/ 里，除 <see cref="TestScratch"/> 自己外不许出现 <c>GetTempPath</c>。</summary>
    [TestMethod]
    public void OnlyTestScratch_MayCallGetTempPath()
    {
        // ★ 只往上一层：ProjectRoot() 返回的是「含 BiuBiuOrigin.csproj 的仓库根」，
        //   tests/ 就挂在它下面。多退一层会退到 .worktrees/ 容器，把**别的**会话也扫进来。
        string testsRoot = Path.Combine(ProjectRoot(), "tests");
        Assert.IsTrue(Directory.Exists(testsRoot), "找不到 tests 目录：" + testsRoot);

        string[] offenders = Directory
            .EnumerateFiles(testsRoot, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(file => !string.Equals(Path.GetFileName(file), "TestScratch.cs", StringComparison.Ordinal)
                && !string.Equals(Path.GetFileName(file), "TestScratchContractTests.cs", StringComparison.Ordinal))
            .Where(file => File.ReadAllText(file).Contains("GetTempPath", StringComparison.Ordinal))
            .Select(file => Path.GetRelativePath(testsRoot, file))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.AreEqual(0, offenders.Length, string.Concat(
            "这些用例绕过了 TestScratch 直接调 Path.GetTempPath()：\n  ",
            string.Join("\n  ", offenders),
            "\n在「.NET 进程写不了 %TEMP%」的环境里它们会集体 E_ACCESSDENIED。",
            "请改用 TestScratch.NewDirectory / TestScratch.NewPath / TestScratch.Root。"));
    }

    /// <summary>临时根必须真的可写：建目录、写文件、删干净，全流程走一遍。</summary>
    [TestMethod]
    public void Root_IsActuallyWritable()
    {
        string directory = TestScratch.NewDirectory("biubiu-contract-");
        try
        {
            Assert.IsTrue(Directory.Exists(directory), "TestScratch.NewDirectory 应当建好目录");
            string file = Path.Combine(directory, "probe.txt");
            File.WriteAllText(file, "ok");
            Assert.AreEqual("ok", File.ReadAllText(file));
        }
        finally
        {
            TestScratch.TryDelete(directory);
        }
    }

    /// <summary><see cref="TestScratch.NewPath"/> 只算路径、不建目录（缺失目录类用例依赖这点）。</summary>
    [TestMethod]
    public void NewPath_DoesNotCreateAnything()
    {
        string path = TestScratch.NewPath("biubiu-must-not-exist-");
        Assert.IsFalse(Directory.Exists(path), "NewPath 不许建目录：它有「缺失目录」类用例在用");
        Assert.IsFalse(File.Exists(path), "NewPath 不许建文件");
        Assert.IsTrue(path.StartsWith(TestScratch.Root, StringComparison.Ordinal),
            "NewPath 必须落在本次进程实际可写的根下");
    }

    /// <summary>向上找工程根（以 <c>BiuBiuOrigin.csproj</c> 为标记）。</summary>
    private static string ProjectRoot()
    {
        DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "BiuBiuOrigin.csproj")))
            {
                return directory.FullName;
            }
            directory = directory.Parent;
        }
        Assert.Fail("向上找不到 BiuBiuOrigin.csproj。");
        return string.Empty;
    }
}