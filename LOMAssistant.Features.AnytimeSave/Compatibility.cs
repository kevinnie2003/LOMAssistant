using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using UnityEngine;

namespace LOMAssistant.Features.AnytimeSave;

public partial class AnytimeSave
{
	private string compatibilityId;

	/// <summary>版本核验通过、但游戏改了回放相关的代码时的提示（随时存档页显示）；没有就是 null。</summary>
	public static string Warning { get; private set; }

	// 以前核验过的契约对应的存档标识：游戏更新后确认存读档逻辑没变，旧档继续可读
	private static readonly HashSet<string> AcceptedIds = new HashSet<string>(StringComparer.Ordinal)
	{
		"CA3DF8712A594A7636DA70D24105C88C0EE0920F49669F122B379CE17A640B6E", // MortalAnytimeSave 原版，游戏 1.0.6000.3
		"82C718B84503409D5D32218A90AE862DC1C3C2888270BE585E239C07A488E64E", // 本 Mod 2.1.1 的契约（游戏 1.0.6000.5 之前），游戏更新后存档继续可读
		"E49E8D0E881EE2473E56ACB733713A073492CB57945911CD1219D3AC89743DB3", // 本 Mod 2.1.2～2.2.1 的整库契约（游戏 1.0.6000.5）
	};

	/// <summary>把游戏里存读档用到的方法和类型结构跟内置契约比对，有改动就停用，返回原因；通过返回 null。</summary>
	private string CheckCompatibility()
	{
		if (IntPtr.Size != 8) return "随时存档需要 64 位游戏。";
		try
		{
			string managed = Path.Combine(Paths.GameRootPath, "Mortal_Data", "Managed");
			coreHash = HashFile(Path.Combine(managed, "Mortal.Core.dll"));
			storyHash = HashFile(Path.Combine(managed, "Mortal.Story.dll"));
			// 1.0.6001 以前的游戏（回想改版前的旧版）存读档、掷骰的代码不一样：对照改版前（1.0.6000.5）的契约。
			// 随时存档自己的代码两边都能用（回想只在新版读，见 StoryLogCompat）
			var build = System.Text.RegularExpressions.Regex.Match(Application.version ?? "", @"(\d+)\.(\d+)\.(\d+)");
			bool old = build.Success && new Version(int.Parse(build.Groups[1].Value), int.Parse(build.Groups[2].Value), int.Parse(build.Groups[3].Value)) < new Version(1, 0, 6001);
			// 1.0.6001 以后按游戏版本各有一份契约（1.0.6001.3 加了存档标签、1.0.6001.5 加了存档摘要缓存，SaveSystem 都变了）：
			// 对得上其中一份就行，新的在前。contract = 1.0.6001.5 起，contract-6001.3 = 6001.3～6001.4，contract-6001 = 6001.0～6001.2
			string[] contracts = old ? new[] { "contract-6000.tsv.gz" } : new[] { "contract.tsv.gz", "contract-6001.3.tsv.gz", "contract-6001.tsv.gz" };
			// 存档写入必须都经过回放时拦下的几个方法，否则重演时可能写坏原版存档：这条不看契约，直接查当前游戏
			var ungated = CompatibilityContract.UngatedWrites(managed);
			if (ungated.Count != 0)
			{
				foreach (string write in ungated) FileLogger.LogError("[随时存档] 存档写入绕过了拦截：" + write);
				return "游戏改了存档的写入方式，随时存档重演时可能会改到原版存档，已停用。等 Mod 适配新版游戏后再用；已有的随时存档没有改动。";
			}
			var snapshot = CompatibilityContract.Snapshot(managed);
			// 挑最接近的契约：先比会停用的差异（用到的成员没了、签名变了），再比只提示的（掷骰、随机数代码变了）
			List<string> differences = null;
			int critical = 0;
			foreach (string name in contracts)
			{
				var found = CompatibilityContract.Differences(CompatibilityContract.Parse(ReadResource(name)), snapshot);
				int foundCritical = found.Count(CompatibilityContract.Critical);
				if (differences == null || foundCritical < critical || (foundCritical == critical && found.Count < differences.Count))
				{
					differences = found;
					critical = foundCritical;
				}
				if (found.Count == 0)
				{
					break;
				}
			}
			if (critical != 0 && old)
			{
				foreach (string difference in differences) FileLogger.LogError("[随时存档] 和改版前的契约不同：" + difference);
				return "随时存档只支持游戏 1.0.6001 及以后的版本（当前 " + Application.version + "），已停用。";
			}
			if (critical != 0)
			{
				var broken = differences.Where(CompatibilityContract.Critical).ToList();
				foreach (string difference in broken) FileLogger.LogError("[随时存档] 游戏改动：" + difference);
				string files = string.Join("、", broken.Select(d => d.Substring(0, Math.Max(0, d.IndexOf('|')))).Distinct().ToArray());
				return "存读档相关的游戏代码有冲突（" + files + "），随时存档已停用。请检查是否装了会修改游戏文件的其它 Mod，或者游戏最近有大更新、Mod 还没适配。已有的随时存档没有改动。";
			}
			// 只是掷骰、随机数等回放相关的代码变了：照常启用。重演和存档时对不上会在运行时停下（见 AnytimeSave.Fail），不会写坏原版存档
			Warning = null;
			if (differences.Count != 0)
			{
				foreach (string difference in differences) FileLogger.LogWarning("[随时存档] 游戏改动（不影响启用）：" + difference);
				Warning = "游戏更新改了掷骰、随机数相关的代码，随时存档照常可用，但还没针对这一版核验过：读档时如果剧情和存档时对不上，会停下并回到标题画面，原版存档不受影响。";
			}
			// 存档标识只跟存档格式和回放脚本走、不跟契约走：契约只管这版游戏能不能用，游戏更新后重新生成契约，旧档照样能读
			compatibilityId = Hash("ams-format-2-replay-1\n" + Hash(ReadResource("Replay.lua")));
			FileLogger.Log("[随时存档] 版本核验通过：game=" + Application.version + " id=" + compatibilityId);
			return null;
		}
		catch (Exception ex) { return "无法核验游戏版本，随时存档已停用：" + ex.Message; }
	}

	private void ValidateSaveCompatibility(SaveFile data)
	{
		if (data == null) throw new InvalidDataException("存档内容为空");
		if (data.format == 2 && (data.compatibilityId == compatibilityId || AcceptedIds.Contains(data.compatibilityId ?? ""))) return;
		throw new InvalidDataException("这个存档来自不兼容的游戏或 Mod 版本（存档：" + data.version + "，当前：" + Application.version + "），文件没有改动");
	}
}
