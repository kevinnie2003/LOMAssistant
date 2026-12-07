using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Mortal.Core;
using UnityEngine;

namespace LOMAssistant.Features.Extras;

/// <summary>
/// 游戏 1.0.6001.3 起的存档标签：每个存档可以挑几个预设的标签（分好组、带颜色），在读档页编辑。
/// 本 Mod 的存档界面盖住了原来的栏位，标签在这里读出来显示，编辑时打开游戏自己的标签面板。
/// 旧版游戏没有这些类型和字段，全部用反射找，找不到就什么都不显示。
/// </summary>
internal static class SaveTags
{
	private static readonly FieldInfo TagsField = AccessTools.Field(typeof(GameSave), "Tags");
	private static readonly PropertyInfo CollectionProperty = AccessTools.Property(typeof(SaveSystem), "TagCollection");
	private static readonly MethodInfo OpenTagPanel = AccessTools.Method(typeof(LoadGamePanel), "OpenTagPanel");
	private static readonly FieldInfo EditPanelField = AccessTools.Field(typeof(LoadGamePanel), "_tagEditPanel");

	/// <summary>游戏有存档标签（1.0.6001.3 起）。</summary>
	internal static bool Supported => TagsField != null && CollectionProperty != null;

	private static List<string> Keys(GameSave data) => data != null && TagsField != null ? TagsField.GetValue(data) as List<string> : null;

	/// <summary>存档的标签，按游戏的顺序，前面一个分组颜色的圆点：「●名字 ●名字」。没有标签、旧版游戏返回空字符串。</summary>
	internal static string Describe(GameSave data)
	{
		List<string> keys = Keys(data);
		if (keys == null || keys.Count == 0)
		{
			return "";
		}
		try
		{
			object collection = CollectionProperty.GetValue(SaveSystem.Instance, null);
			if (collection == null || !(AccessTools.Method(collection.GetType(), "Resolve")?.Invoke(collection, new object[] { keys }) is IList entries))
			{
				return "";
			}
			var parts = new List<string>();
			foreach (object entry in entries)
			{
				Type type = entry.GetType();
				object tag = AccessTools.Field(type, "Tag")?.GetValue(entry);
				object group = AccessTools.Field(type, "Group")?.GetValue(entry);
				if (tag == null)
				{
					continue;
				}
				string name = AccessTools.Method(tag.GetType(), "GetName")?.Invoke(tag, null) as string ?? "";
				Color color = group != null && AccessTools.Property(group.GetType(), "Color")?.GetValue(group, null) is Color c ? c : Color.white;
				parts.Add("<color=#" + ColorUtility.ToHtmlStringRGB(color) + ">●</color>" + name);
			}
			return string.Join(" ", parts.ToArray());
		}
		catch (Exception e)
		{
			FileLogger.LogWarning("[存档标签] 读取标签失败：" + e.Message);
			return "";
		}
	}

	/// <summary>读档页能不能编辑这个手动存档的标签。</summary>
	internal static bool CanEdit(MonoBehaviour panel) => Supported && panel is LoadGamePanel && OpenTagPanel != null && EditPanelField?.GetValue(panel) != null;

	/// <summary>
	/// 打开游戏的标签面板编辑这个栏位：游戏的面板要一个原来的栏位（被本 Mod 的界面盖住了，但还在），确定后游戏自己存标签。
	/// 打开了返回 true。
	/// </summary>
	internal static bool Edit(MonoBehaviour panel, string slot)
	{
		if (!CanEdit(panel))
		{
			return false;
		}
		LoadSlotPanel target = Traverse.Create(panel).Field("_saveSlots").GetValue<LoadSlotPanel[]>()?
			.FirstOrDefault(s => s != null && Traverse.Create(s).Field("_slot").GetValue<string>() == slot);
		if (target == null)
		{
			return false;
		}
		try
		{
			// 原来的栏位可能还没刷新过（本 Mod 的界面不经过它们），先让它读一遍存档，游戏才认得它有存档
			target.Setup();
			OpenTagPanel.Invoke(panel, new object[] { target });
			return IsEditing(panel);
		}
		catch (Exception e)
		{
			FileLogger.LogWarning("[存档标签] 打开标签面板失败：" + e.Message);
			return false;
		}
	}

	/// <summary>游戏的标签面板开着。</summary>
	internal static bool IsEditing(MonoBehaviour panel)
	{
		object editor = EditPanelField?.GetValue(panel);
		return editor != null && AccessTools.Property(editor.GetType(), "IsOpen")?.GetValue(editor, null) is bool open && open;
	}
}
