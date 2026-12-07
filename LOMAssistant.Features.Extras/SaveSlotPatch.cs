using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using LOMAssistant.Config;
using Mortal.Core;

namespace LOMAssistant.Features.Extras;

/// <summary>
/// 增加手动存档栏位：存档/读档界面在 Awake 时按栏位数生成栏位，存档文件名为 Save_{n}.dat，没有其他上限，所以只需在生成前改大数量。
/// 栏位数在 1.0.6001.3 以前是两块面板各自的 _slotCount（原版 20），之后统一放在 SaveSystem 的 _manualSlotCount（原版 100）。
/// </summary>
public static class SaveSlotPatch
{
	[HarmonyPrefix]
	[HarmonyPatch(typeof(SaveGamePanel), "Awake")]
	public static void SaveGamePanel_Awake_Prefix(SaveGamePanel __instance)
	{
		Apply(__instance);
		_awaking = __instance;
	}

	[HarmonyFinalizer]
	[HarmonyPatch(typeof(SaveGamePanel), "Awake")]
	public static void SaveGamePanel_Awake_Finalizer() => _awaking = null;

	[HarmonyPrefix]
	[HarmonyPatch(typeof(LoadGamePanel), "Awake")]
	public static void LoadGamePanel_Awake_Prefix(LoadGamePanel __instance)
	{
		Apply(__instance);
		_awaking = __instance;
	}

	[HarmonyFinalizer]
	[HarmonyPatch(typeof(LoadGamePanel), "Awake")]
	public static void LoadGamePanel_Awake_Finalizer() => _awaking = null;

	// ---- 延迟建栏位 ----
	// 游戏每次加载场景都会在 Awake 里把存档、读档面板的所有栏位实例化一遍（100 个栏位每块面板约 0.15 秒，
	// 一次切场景要建好几块，玩家感觉剧情节点之间会卡）。而打开面板时 OnPanelOpen → UpdateSlot 本来就会把每个栏位刷新一遍，
	// 所以 Awake 时先不建，第一次用到时再建。

	private static readonly HashSet<object> Pending = new HashSet<object>();

	private static bool _building;

	// 正在执行 Awake 的面板（_saveSlots 是序列化字段，场景加载时就不是 null，不能拿它判断是不是第一次建）
	private static object _awaking;

	[HarmonyPrefix]
	[HarmonyPatch(typeof(SaveGamePanel), "CreateSlot")]
	public static bool SaveGamePanel_CreateSlot_Prefix(SaveGamePanel __instance) => Defer(__instance);

	[HarmonyPrefix]
	[HarmonyPatch(typeof(SaveGamePanel), "SetButtonNavigation")]
	public static bool SaveGamePanel_SetButtonNavigation_Prefix(SaveGamePanel __instance) => _building || !Pending.Contains(__instance);

	[HarmonyPrefix]
	[HarmonyPatch(typeof(LoadGamePanel), "CreateSlot")]
	public static bool LoadGamePanel_CreateSlot_Prefix(LoadGamePanel __instance) => Defer(__instance);

	[HarmonyPrefix]
	[HarmonyPatch(typeof(LoadGamePanel), "SetButtonNavigation")]
	public static bool LoadGamePanel_SetButtonNavigation_Prefix(LoadGamePanel __instance) => _building || !Pending.Contains(__instance);

	[HarmonyPrefix]
	[HarmonyPatch(typeof(SaveGamePanel), "OnPanelOpen")]
	public static void SaveGamePanel_OnPanelOpen_Prefix(SaveGamePanel __instance) => Ensure(__instance);

	[HarmonyPrefix]
	[HarmonyPatch(typeof(SaveGamePanel), "UpdateSlot")]
	public static void SaveGamePanel_UpdateSlot_Prefix(SaveGamePanel __instance) => Ensure(__instance);

	[HarmonyPrefix]
	[HarmonyPatch(typeof(LoadGamePanel), "OnPanelOpen")]
	public static void LoadGamePanel_OnPanelOpen_Prefix(LoadGamePanel __instance) => Ensure(__instance);

	[HarmonyPrefix]
	[HarmonyPatch(typeof(LoadGamePanel), "UpdateSlot")]
	public static void LoadGamePanel_UpdateSlot_Prefix(LoadGamePanel __instance) => Ensure(__instance);

	private static bool Defer(object panel)
	{
		if (_building)
		{
			return true;
		}
		// 只推迟 Awake 里的那次；之后（比如 Ensure 里）照常建
		if (ReferenceEquals(_awaking, panel) && !Pending.Contains(panel))
		{
			Pending.RemoveWhere(p => p == null || p.Equals(null));
			Pending.Add(panel);
			return false;
		}
		return true;
	}

	private static void Ensure(object panel)
	{
		if (!Pending.Remove(panel))
		{
			return;
		}
		_building = true;
		try
		{
			var tr = Traverse.Create(panel);
			tr.Method("CreateSlot").GetValue();
			tr.Method("SetButtonNavigation").GetValue();
		}
		finally
		{
			_building = false;
		}
	}

	// 1.0.6001.3 以前：两块面板各自的栏位数
	private static void Apply(object panel)
	{
		Traverse field = Traverse.Create(panel).Field("_slotCount");
		if (!field.FieldExists())
		{
			return;
		}
		int count = ConfigManager.SaveSlotCount.Value;
		if (count > field.GetValue<int>())
		{
			field.SetValue(count);
		}
	}

	// ---- 1.0.6001.3 起：栏位数、传奇页数都放在 SaveSystem 上（原版 100 个、5 页），游戏自己就有传奇翻页 ----
	// 设置比游戏原本的多时改大，改回少的时恢复原本的；旧版游戏没有这两个字段，什么都不做

	private static readonly FieldInfo ManualCount = AccessTools.Field(typeof(SaveSystem), "_manualSlotCount");
	private static readonly FieldInfo LegendPages = AccessTools.Field(typeof(SaveSystem), "_legendPageCount");
	private static int? _nativeManual, _nativeLegend;
	private static (SaveSystem, int, int) _applied;

	/// <summary>游戏有没有自己的传奇翻页（1.0.6001.3 起）。</summary>
	internal static bool NativeLegendPaging => LegendPages != null;

	// 面板、传奇翻页建格子时都会先取 SaveSystem.Instance：在这里把数量改好
	[HarmonyPostfix]
	[HarmonyPatch(typeof(SaveSystem), "get_Instance")]
	public static void Instance_Postfix(SaveSystem __result)
	{
		if (__result == null || ManualCount == null)
		{
			return;
		}
		// 取 Instance 的地方很多：同一个对象、设置没变就不再动
		var state = (__result, ConfigManager.SaveSlotCount.Value, ConfigManager.LegendSlotPages.Value);
		if (state.Equals(_applied))
		{
			return;
		}
		_applied = state;
		Raise(__result, ManualCount, ref _nativeManual, ConfigManager.SaveSlotCount.Value);
		if (LegendPages != null)
		{
			Raise(__result, LegendPages, ref _nativeLegend, ConfigManager.LegendSlotPages.Value);
		}
	}

	private static void Raise(SaveSystem system, FieldInfo field, ref int? native, int wanted)
	{
		int current = (int)field.GetValue(system);
		native ??= current;
		int value = Math.Max(native.Value, wanted);
		if (current != value)
		{
			field.SetValue(system, value);
		}
	}
}
