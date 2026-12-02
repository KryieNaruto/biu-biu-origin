using Game.Core.Content;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Host;

/// <summary>
/// 热重载代次判定的真值表（T178）。判定本身在 <see cref="ContentReloadStamp"/> 里
/// （零 Godot 依赖），宿主的 <c>ContentReloadWatcher.ShouldReload</c> 只是转发，故这里测的就是同一份逻辑。
/// </summary>
[TestClass]
public sealed class ContentReloadStampTests
{
	[TestMethod]
	public void FirstStamp_NeverReloads() => Assert.IsFalse(ContentReloadStamp.ShouldReload(null, "1"));

	[TestMethod]
	public void EmptyPrevious_NeverReloads() => Assert.IsFalse(ContentReloadStamp.ShouldReload("", "1"));

	[TestMethod]
	public void SameStamp_DoesNotReload() => Assert.IsFalse(ContentReloadStamp.ShouldReload("1", "1"));

	[TestMethod]
	public void NewStamp_Reloads() => Assert.IsTrue(ContentReloadStamp.ShouldReload("1", "2"));

	[TestMethod]
	public void MissingCurrentStamp_DoesNotReload() => Assert.IsFalse(ContentReloadStamp.ShouldReload("1", null));
}