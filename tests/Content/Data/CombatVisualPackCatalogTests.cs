using System;
using System.Collections.Generic;
using System.Text.Json;
using Game.Data;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Content.Data;

/// <summary>
/// <see cref="CombatVisualPackCatalog"/> 的验收用例：<c>combat.xlsx / ArtPacks</c> 的
/// 「Id → 模型路径 + 缩放」这条唯一读取入口。
/// <para>
/// 用合成表而不是真 xlsx：这里钉的是**解析契约**（缺列 / 重复 Id / 非法 Scale 必须当场抛），
/// 与「真表内容对不对」是两层验收，后者由生成物与绑定层用例覆盖。
/// </para>
/// </summary>
[TestClass]
public sealed class CombatVisualPackCatalogTests
{
	private static readonly string[] VisualPackColumns = { "Id", "ModelPath", "Scale", "TintHex", "AnimClips", "HitVisual", "DeathVisual", "Note" };

	[TestMethod]
	public void FromSheet_ParsesModelAndScale()
	{
		GeneratedContentSheet sheet = Sheet(
			Row(VisualPackColumns, "vp_a", "res://assets/models/a.glb", 1.0f, "", "idle=Idle,run=Run", "", "", ""),
			Row(VisualPackColumns, "vp_none", "", 1.0f, "", "", "", "", ""));

		CombatVisualPackCatalog catalog = CombatVisualPackCatalog.FromSheet(sheet);

		Assert.AreEqual(2, catalog.Count);

		Assert.IsTrue(catalog.TryGet("vp_a", out VisualPackSpec withModel));
		Assert.AreEqual("res://assets/models/a.glb", withModel.ModelPath);
		Assert.AreEqual(1.0f, withModel.Scale);

		Assert.IsTrue(catalog.TryGet("vp_none", out VisualPackSpec none));
		Assert.AreEqual(string.Empty, none.ModelPath);
		Assert.AreEqual(1.0f, none.Scale);

		Assert.AreEqual("idle=Idle,run=Run", withModel.AnimClips);
		Assert.AreEqual(string.Empty, none.AnimClips);

		Assert.IsFalse(catalog.TryGet("missing", out _));
	}

	[TestMethod]
	public void FromSheet_ParsesAnimClipsColumn()
	{
		GeneratedContentSheet sheet = Sheet(
			Row(VisualPackColumns, "vp_anim", "", 1.0f, "", "idle=Idle,attack=Idle_Atta", "", "", ""));

		CombatVisualPackCatalog catalog = CombatVisualPackCatalog.FromSheet(sheet);

		Assert.IsTrue(catalog.TryGet("vp_anim", out VisualPackSpec spec));
		Assert.AreEqual("idle=Idle,attack=Idle_Atta", spec.AnimClips);
	}

	[TestMethod]
	public void FromSheet_ParsesHitAndDeathVisualColumns()
	{
		GeneratedContentSheet sheet = Sheet(
			Row(VisualPackColumns, "vp_fx", "", 1.0f, "", "", "fx_impact_light", "fx_death", ""));

		CombatVisualPackCatalog catalog = CombatVisualPackCatalog.FromSheet(sheet);

		Assert.IsTrue(catalog.TryGet("vp_fx", out VisualPackSpec spec));
		Assert.AreEqual("fx_impact_light", spec.HitVisual, "HitVisual 列必须被解析到 VisualPackSpec");
		Assert.AreEqual("fx_death", spec.DeathVisual, "DeathVisual 列必须被解析到 VisualPackSpec");
	}

	[TestMethod]
	public void FromSheet_MissingAnimClipsColumn_UsesEmpty()
	{
		string[] columns = { "Id", "ModelPath", "Scale" };
		var sheet = new GeneratedContentSheet(
			"ArtPacks",
			columns,
			new List<GeneratedContentRow>
			{
				Row(columns, "vp_old", "", 1.0f),
			});

		CombatVisualPackCatalog catalog = CombatVisualPackCatalog.FromSheet(sheet);

		Assert.IsTrue(catalog.TryGet("vp_old", out VisualPackSpec spec));
		Assert.AreEqual(string.Empty, spec.AnimClips);
	}

	[TestMethod]
	public void FromSheet_DuplicateId_Throws()
	{
		GeneratedContentSheet sheet = Sheet(
			Row(VisualPackColumns, "vp_dup", "", 1.0f, "", "", "", "", ""),
			Row(VisualPackColumns, "vp_dup", "", 1.0f, "", "", "", "", ""));

		ContentLoadException error = Assert.ThrowsExactly<ContentLoadException>(
			() => CombatVisualPackCatalog.FromSheet(sheet));

		StringAssert.Contains(error.Message, "vp_dup");
		StringAssert.Contains(error.Message, "重复");
	}

	[TestMethod]
	public void FromSheet_NonPositiveScale_Throws()
	{
		GeneratedContentSheet sheet = Sheet(
			Row(VisualPackColumns, "vp_zero", "", 0f, "", "", "", "", ""));

		ContentLoadException error = Assert.ThrowsExactly<ContentLoadException>(
			() => CombatVisualPackCatalog.FromSheet(sheet));

		StringAssert.Contains(error.Message, "Scale");
	}

	[TestMethod]
	public void FromSheet_MissingColumn_Throws()
	{
		var sheet = new GeneratedContentSheet(
			"ArtPacks",
			new[] { "Id", "ModelPath" },
			new List<GeneratedContentRow>
			{
				Row(new[] { "Id", "ModelPath" }, "vp_a", ""),
			});

		ContentLoadException error = Assert.ThrowsExactly<ContentLoadException>(
			() => CombatVisualPackCatalog.FromSheet(sheet));

		StringAssert.Contains(error.Message, "Scale");
	}

	private static GeneratedContentRow Row(string[] columns, params object[] values)
	{
		var cells = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
		for (int i = 0; i < columns.Length; i++)
		{
			cells[columns[i]] = JsonSerializer.SerializeToElement(values[i]);
		}
		return new GeneratedContentRow(cells);
	}

	private static GeneratedContentSheet Sheet(params GeneratedContentRow[] rows)
		=> new("ArtPacks", VisualPackColumns, new List<GeneratedContentRow>(rows));
}