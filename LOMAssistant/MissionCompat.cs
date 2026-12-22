using System.Reflection;
using HarmonyLib;
using Mortal.Core;

namespace LOMAssistant;

/// <summary>
/// 刷新任务（哪些主线、支线现在能触发）。游戏 1.0.6001.5 给 UpdateCheckMissions 加了参数 fromLoad，方法签名变了：
/// 直接调用的话，对着哪一版编译就只能在哪一版上跑，另一边会报找不到方法。这里按当前游戏的签名调。
/// </summary>
internal static class MissionCompat
{
	private static readonly MethodInfo Update = AccessTools.Method(typeof(MissionManagerData), "UpdateCheckMissions");
	private static readonly bool HasFromLoad = Update != null && Update.GetParameters().Length == 1;

	/// <summary>fromLoad：刚读完档。新版游戏读到剧情里时不推进时间、不扣旗标，免得任务触发不了；旧版没有这个区别。</summary>
	internal static void UpdateCheckMissions(bool fromLoad) => Update.Invoke(MissionManagerData.Instance, HasFromLoad ? new object[] { fromLoad } : null);
}
