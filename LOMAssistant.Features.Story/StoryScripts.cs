using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Mortal.Core;

namespace LOMAssistant.Features.Story;

/// <summary>剧本里一次分岔：选了哪个选项、掷出哪一档、满足分支判断的第几支。</summary>
public sealed class StoryStep
{
	public const string Option = "选项", Dice = "掷骰", Branch = "条件";

	public string Kind = "";
	/// <summary>选项、掷骰：选项 key；条件：分支判断名。</summary>
	public string Key = "";
	/// <summary>条件的第几支，0 = 以上都不满足。</summary>
	public int Arm;
	/// <summary>选项要满足的条件（Condition 检查点名），没有为空。</summary>
	public string Requirement = "";
	/// <summary>掷骰这一档的门槛，如「&lt;=20」。</summary>
	public string Range = "";
}

/// <summary>剧本的一个去处：走过哪些分岔，最后接到哪个剧本、回地图、推进主线或回标题。</summary>
public sealed class StoryExit
{
	public List<StoryStep> Path = new List<StoryStep>();
	public string Target = "";
	/// <summary>Target 是战斗（或换场景）结束后接着的剧本。</summary>
	public bool AfterScene;
	public bool ToMap, ToTitle;
	public string MainMission = "";
	/// <summary>到达地点的随机事件选择处；不展开抽到的剧本。</summary>
	public string EventPool = "";
	/// <summary>此去处之前明确设置的旅行续接剧本，仅用于静态流程追踪。</summary>
	public string TravelTarget = "";
	/// <summary>去处是前面剧本暂存的（SetTempScript 第几格，GetTempScript 取回）；全部剧本读完后由 StoryScripts.ResolveTemps 填进 Target。</summary>
	public int TempSlot;
}

/// <summary>一个剧本读出来的大概：有没有选项、掷骰、战斗，有哪些去处，用了哪些对白。只读剧本文字，不执行。</summary>
public sealed class StoryScript
{
	public string Name = "";
	public bool Menu, Dice, Fight;
	/// <summary>没有剧情或条件，仅转到 GetCurrentTravelScript 的中转脚本。</summary>
	public bool TravelForward;
	public List<StoryExit> Exits = new List<StoryExit>();
	/// <summary>暂存给后面剧本取回的去处（SetTempScript）：第几格、剧本名。</summary>
	public List<(int Slot, string Target)> TempSets = new List<(int, string)>();
	/// <summary>对白 key（GetStoryText），已读标记按它算。</summary>
	public List<string> Lines = new List<string>();
	/// <summary>说出来的对白（say），按剧本顺序：在哪条分岔路上、谁说的（角色编号，旁白为空）、对白 key。给 AI 按分岔读剧情用。</summary>
	public List<(List<StoryStep> Path, string Speaker, string Key)> Talk = new List<(List<StoryStep>, string, string)>();
	/// <summary>剧情记录 key（AddStory），这一局走没走过按它算。</summary>
	public List<string> Records = new List<string>();
	/// <summary>菜单里的选项（每个 choose 一组），收录节点时列出来。</summary>
	public List<List<StoryStep>> Menus = new List<List<StoryStep>>();
	/// <summary>每个菜单出现时所在的分岔（和 Menus 一一对应）：整组菜单放在某个条件分支里的（和她结缘才有的那组），不在那条路上就不会出现。</summary>
	public List<List<StoryStep>> MenuPaths = new List<List<StoryStep>>();
	/// <summary>结局（汗青书）、死亡（生死簿）的触发位置：在哪条分岔路上、哪个条目。</summary>
	public List<(List<StoryStep> Path, bool Death, string Id)> Endings = new List<(List<StoryStep>, bool, string)>();
	/// <summary>剧本里直接解锁的成就（风云史，AddAchievementLib）：在哪条分岔路上、哪个条目。</summary>
	public List<(List<StoryStep> Path, string Id)> Achievements = new List<(List<StoryStep>, string)>();

	/// <summary>打开结局 CG（讲经堂的 CG 图鉴）的地方。</summary>
	public List<(List<StoryStep> Path, string Id)> Cgs = new List<(List<StoryStep>, string)>();
	/// <summary>决斗（ChangeScene("Combat", 关卡)）：在哪条分岔路上、哪一关。输了会死的关卡见 ConditionBook.CombatDeaths。</summary>
	public List<(List<StoryStep> Path, string Level)> Fights = new List<(List<StoryStep>, string)>();
	/// <summary>数值变化（属性、好感、旗标、物品），记在发生时所在的分岔下。</summary>
	public List<(List<StoryStep> Path, string Text)> Effects = new List<(List<StoryStep>, string)>();
	/// <summary>改旗标、给收物品的原始调用（SetFlag、AddMisc……）和编号、数值，旗标、物品反查用。</summary>
	public List<(List<StoryStep> Path, string Method, string Id, string Value)> Modifies = new List<(List<StoryStep>, string, string, string)>();
	/// <summary>剧本里用到的条件检查点（分支判断 Switch、选项条件 Condition），旗标、物品反查用。</summary>
	public List<(List<StoryStep> Path, string Checkpoint, bool Switch)> Checks = new List<(List<StoryStep>, string, bool)>();

	/// <summary>
	/// 跳转补进度用：改状态的调用（旗标、剧情记录、主线支线任务、物品、好感、数值），记在发生时所在的分岔下，按剧本顺序。
	/// Args 是括号里的参数（字符串去掉引号）。
	/// </summary>
	public List<(List<StoryStep> Path, string Method, string[] Args)> Commands = new List<(List<StoryStep>, string, string[])>();

	/// <summary>走这个去处一路上会有的变化。</summary>
	public List<string> EffectsOn(StoryExit exit)
	{
		// 「旗标暂存」是游戏内部记数用的临时旗标，对玩家没意义，不显示
		return Effects.Where(e => StoryScripts.IsPrefix(e.Path, exit.Path) && !e.Text.Contains("暂存")).Select(e => e.Text).Distinct().ToList();
	}

	public bool Branches => Menu || Dice || Fight;
}

/// <summary>按名字读剧本（游戏 Resources 里的繁中原文），读过的结果缓存起来。</summary>
public static class StoryScripts
{
	private static readonly Dictionary<string, StoryScript> Outlines = new Dictionary<string, StoryScript>(StringComparer.OrdinalIgnoreCase);

	private static readonly Regex TableStart = new Regex(@"^local (\w+) = \{\}$");
	private static readonly Regex TableRow = new Regex(@"^(\w+)\[(\d+)\] = (?:(\w+) and )?""([^""]*)""");
	private static readonly Regex Checkpoint = new Regex(@"^local (\w+) = checkpointmanager\.(Switch|Condition)\(""([^""]+)""\)");
	private static readonly Regex Choose = new Regex(@"^local (\w+) = choose\((\w+)\)");
	private static readonly Regex Roll = new Regex(@"dicemenudialog\.ExecuteRoll\((\w+)");
	private static readonly Regex RollResult = new Regex(@"^local (\w+) = dicemenudialog\.ResultSelection");
	private static readonly Regex ArmTest = new Regex(@"^(if|elseif) (\w+) == (\d+) then$");
	private static readonly Regex Next = new Regex(@"luamanager\.(SetNextScript|SetCurrentStoryScript)\(""([^""]+)""\)");
	private static readonly Regex Assignment = new Regex(@"^(?:local )?(\w+) = (.*)$");
	private static readonly Regex Position = new Regex(@"^checkpointmanager\.Position\(""([^""]+)""\)");
	private static readonly Regex TravelSet = new Regex(@"luamanager\.SetCurrentTravelScript\(""([^""]+)""\)");
	private static readonly Regex TempSet = new Regex(@"luamanager\.SetTempScript\((\d+), *""([^""]+)""\)");
	private static readonly Regex TempGet = new Regex(@"^luamanager\.GetTempScript\((\d+)\)$");
	private static readonly Regex VariableNext = new Regex(@"luamanager\.(SetNextScript|SetCurrentStoryScript)\((\w+)\)");
	private static readonly Regex Literal = new Regex(@"^""([^""]+)""$");
	private static readonly Regex Scene = new Regex(@"luamanager\.ChangeScene\(""(\w+)""(?:, *""(\w*)"")?");
	private static readonly Regex EndPanel = new Regex(@"endgamepanel\.Open\(""(\w+)""\)");
	private static readonly Regex CgPanel = new Regex(@"cgpanel\.Open\(""(\w+)""\)");
	private static readonly Regex Achievement = new Regex(@"statmodifymanager\.AddAchievementLib\(""(\w+)""\)");
	private static readonly Regex MainSet = new Regex(@"statmodifymanager\.Mission\(""Main"", *""([^""]+)""");
	private static readonly Regex StoryText = new Regex(@"GetStoryText\(""([^""]+)""\)");
	private static readonly Regex SetCharacter = new Regex(@"^setcharacter\(characters\.Get\(""(\w+)""\)");
	private static readonly Regex AddStory = new Regex(@"AddStory\(""([^""]+)""\)");
	private static readonly Regex Modify = new Regex(@"statmodifymanager\.(?!GetDisplayTime|AddStory|Mission|IsTrigger|ResetTalkFlag)\w+\(.*?\)");
	private static readonly Regex Command = new Regex(@"statmodifymanager\.(SetFlag|AddFlag|AddStory|Mission|IsTriggerSubMission|AddBook|RemoveBook|AddMisc|RemoveMisc|AddSpecial|RemoveSpecial|Character|SetCharacter|Player|SetPlayer)\(([^()]*)\)");
	private static readonly Regex CommandArg = new Regex(@"""([^""]*)""|(-?\d+)");
	private static readonly Regex Tracked = new Regex(@"^statmodifymanager\.(SetFlag|AddFlag|AddBook|RemoveBook|AddMisc|RemoveMisc|AddSpecial|RemoveSpecial|Character)\(""(\w+)""(?:, *(-?\d+))?");

	/// <summary>读过的全部剧本（生成时间线时一口气读进来的）。</summary>
	public static IEnumerable<StoryScript> All => Outlines.Values.Where(s => s != null);

	/// <summary>剧本原文，没有这个剧本返回 null。</summary>
	public static string Text(string name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return null;
		}
		string text = DataHelper.LoadLuaScript(name);
		return text.Length > 0 ? text : null;
	}

	public static StoryScript Get(string name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return null;
		}
		if (Outlines.TryGetValue(name, out StoryScript cached))
		{
			return cached;
		}
		string text = Text(name);
		StoryScript script = text == null ? null : Parse(name, text);
		Outlines[name] = script;
		return script;
	}

	/// <summary>
	/// 「取回暂存的剧本」的去处：往前找接到这里的剧本，最近一个暂存了这一格的，它存的就是去处（几处来源存的不同就各接一条）。
	/// 赌坊、下棋这类由游戏代码暂存的找不到，照旧留空。全部剧本读完后调用一次。
	/// </summary>
	public static void ResolveTemps()
	{
		var incoming = new Dictionary<string, List<StoryScript>>(StringComparer.OrdinalIgnoreCase);
		foreach (StoryScript s in All)
		{
			foreach (StoryExit e in s.Exits)
			{
				if (e.Target.Length > 0)
				{
					if (!incoming.TryGetValue(e.Target, out var list))
					{
						incoming[e.Target] = list = new List<StoryScript>();
					}
					list.Add(s);
				}
			}
		}
		int resolved = 0;
		foreach (StoryScript s in All)
		{
			foreach (StoryExit exit in s.Exits.Where(e => e.TempSlot > 0 && e.Target.Length == 0).ToList())
			{
				var found = new List<string>();
				var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { s.Name };
				var todo = new Queue<(string Name, int Depth)>();
				todo.Enqueue((s.Name, 0));
				while (todo.Count > 0)
				{
					var (name, depth) = todo.Dequeue();
					if (depth >= 8 || !incoming.TryGetValue(name, out var froms))
					{
						continue;
					}
					foreach (StoryScript from in froms)
					{
						if (!seen.Add(from.Name))
						{
							continue;
						}
						var sets = from.TempSets.Where(t => t.Slot == exit.TempSlot).Select(t => t.Target).ToList();
						if (sets.Count > 0)
						{
							found.AddRange(sets.Where(t => !found.Contains(t, StringComparer.OrdinalIgnoreCase)));
						}
						else
						{
							todo.Enqueue((from.Name, depth + 1));
						}
					}
				}
				for (int i = 0; i < found.Count; i++)
				{
					StoryExit e = i == 0 ? exit : new StoryExit { Path = exit.Path, AfterScene = exit.AfterScene, TempSlot = exit.TempSlot };
					e.Target = found[i];
					if (i > 0)
					{
						s.Exits.Add(e);
					}
					resolved++;
				}
			}
		}
		if (resolved > 0)
		{
			FileLogger.Log($"[剧情回顾] 接上暂存的去处 {resolved} 处");
		}
	}

	/// <summary>生成时间线时一口气读了全部剧本，读出来的大概先存着。</summary>
	public static void Remember(StoryScript script)
	{
		if (script != null)
		{
			Outlines[script.Name] = script;
		}
	}

	/// <summary>「exit+O_KEY+0+0」「O_KEY|>=50」「~O_KEY」都是同一个选项 key。</summary>
	public static string OptionKey(string raw, out string range)
	{
		range = "";
		string text = (raw ?? "").TrimStart('~');
		string[] plus = text.Split('+');
		if (plus.Length == 4)
		{
			text = plus[1];
		}
		int bar = text.IndexOf('|');
		if (bar >= 0)
		{
			range = text.Substring(bar + 1).Trim();
			text = text.Substring(0, bar);
		}
		return text == "x" ? "" : text.Trim();
	}

	private sealed class Block
	{
		public string Var = "";
		public int Arm;
		public bool Else;
		public int Branch;
	}

	public static StoryScript Parse(string name, string text)
	{
		var script = new StoryScript { Name = name };
		var tables = new Dictionary<string, Dictionary<int, StoryStep>>(StringComparer.Ordinal);
		var conditions = new Dictionary<string, string>(StringComparer.Ordinal);
		var switches = new Dictionary<string, string>(StringComparer.Ordinal);
		var choices = new Dictionary<string, (string Kind, Dictionary<int, StoryStep> Rows)>(StringComparer.Ordinal);
		var blocks = new List<Block>();
		// 变量名会在不同选项内复用，只认当前作用域中的最近一次赋值。
		var targets = new List<(string Var, string Target, string Pool, bool Travel, List<(Block Block, int Branch)> Scope)>();
		string lastRoll = null;
		bool InScope(List<(Block Block, int Branch)> scope) => scope.Count <= blocks.Count
			&& scope.Select((s, i) => s.Block == blocks[i] && s.Branch == blocks[i].Branch).All(v => v);
		string TravelTarget() => targets.LastOrDefault(t => t.Var == "#travel" && InScope(t.Scope)).Target ?? "";
		// 下一句 say 的说话人：前面最近一次 setcharacter，说完就清掉（没设的是旁白）
		string speaker = "";

		foreach (string raw in text.Split('\n'))
		{
			string line = raw.Trim();
			if (line.Length == 0 || line.StartsWith("--", StringComparison.Ordinal))
			{
				continue;
			}
			Match m;
			if (line.StartsWith("luamanager.SetCurrentTravelScript(", StringComparison.Ordinal))
				targets.Add(("#travel", TravelSet.Match(line).Groups[1].Value, "", false, blocks.Select(b => (b, b.Branch)).ToList()));
			if ((m = TempSet.Match(line)).Success)
				script.TempSets.Add((int.Parse(m.Groups[1].Value), m.Groups[2].Value));
			if ((m = Assignment.Match(line)).Success && TempGet.Match(m.Groups[2].Value) is Match temp && temp.Success)
				targets.Add((m.Groups[1].Value, "#temp:" + temp.Groups[1].Value, "", false, blocks.Select(b => (b, b.Branch)).ToList()));
			else if ((m = Assignment.Match(line)).Success)
			{
				string variable = m.Groups[1].Value, value = m.Groups[2].Value;
				Match pool = Position.Match(value), literal = Literal.Match(value);
				bool travel = value == "luamanager.GetCurrentTravelScript()";
				if (pool.Success || literal.Success || travel || targets.Any(t => t.Var == variable))
					targets.Add((variable, literal.Success ? literal.Groups[1].Value : "", pool.Success ? pool.Groups[1].Value : "", travel, blocks.Select(b => (b, b.Branch)).ToList()));
			}
			if ((m = TableStart.Match(line)).Success)
			{
				tables[m.Groups[1].Value] = new Dictionary<int, StoryStep>();
				continue;
			}
			if ((m = TableRow.Match(line)).Success && tables.TryGetValue(m.Groups[1].Value, out var rows))
			{
				string key = OptionKey(m.Groups[4].Value, out string range);
				string requirement = m.Groups[3].Success && conditions.TryGetValue(m.Groups[3].Value, out string c) ? c : "";
				rows[int.Parse(m.Groups[2].Value)] = new StoryStep { Key = key, Requirement = requirement, Range = range };
				continue;
			}
			if ((m = Checkpoint.Match(line)).Success)
			{
				(m.Groups[2].Value == "Switch" ? switches : conditions)[m.Groups[1].Value] = m.Groups[3].Value;
				script.Checks.Add((CurrentPath(blocks, choices, switches), m.Groups[3].Value, m.Groups[2].Value == "Switch"));
				continue;
			}
			if ((m = Choose.Match(line)).Success)
			{
				var options = tables.TryGetValue(m.Groups[2].Value, out var t) ? t : new Dictionary<int, StoryStep>();
				choices[m.Groups[1].Value] = (StoryStep.Option, options);
				script.Menu = true;
				script.MenuPaths.Add(CurrentPath(blocks, choices, switches));
				script.Menus.Add(options.OrderBy(p => p.Key).Select(p => p.Value).Where(s => s.Key.Length > 0)
					.Select(s => new StoryStep { Kind = StoryStep.Option, Key = s.Key, Requirement = s.Requirement, Range = s.Range }).ToList());
				continue;
			}
			if ((m = Roll.Match(line)).Success)
			{
				lastRoll = m.Groups[1].Value;
				script.Dice = true;
			}
			if ((m = RollResult.Match(line)).Success)
			{
				choices[m.Groups[1].Value] = (StoryStep.Dice, lastRoll != null && tables.TryGetValue(lastRoll, out var t) ? t : new Dictionary<int, StoryStep>());
				continue;
			}
			// 分支结构
			if ((m = ArmTest.Match(line)).Success)
			{
				if (m.Groups[1].Value == "if")
				{
					blocks.Add(new Block { Var = m.Groups[2].Value, Arm = int.Parse(m.Groups[3].Value) });
				}
				else if (blocks.Count > 0)
				{
					Block top = blocks[blocks.Count - 1];
					top.Branch++;
					top.Else = false;
					top.Arm = top.Var == m.Groups[2].Value ? int.Parse(m.Groups[3].Value) : 0;
				}
				continue;
			}
			if ((line.StartsWith("if ", StringComparison.Ordinal) && line.EndsWith(" then", StringComparison.Ordinal))
				|| ((line.StartsWith("for ", StringComparison.Ordinal) || line.StartsWith("while ", StringComparison.Ordinal)) && line.EndsWith(" do", StringComparison.Ordinal))
				|| line.StartsWith("function", StringComparison.Ordinal) || line.Contains("= function("))
			{
				blocks.Add(new Block());
				continue;
			}
			if (line.StartsWith("elseif ", StringComparison.Ordinal) && blocks.Count > 0)
			{
				blocks[blocks.Count - 1].Branch++;
				blocks[blocks.Count - 1].Var = "";
				continue;
			}
			if (line == "else" && blocks.Count > 0)
			{
				blocks[blocks.Count - 1].Branch++;
				blocks[blocks.Count - 1].Else = true;
				continue;
			}
			if (line == "end")
			{
				if (blocks.Count > 0)
				{
					// 分支内写过旅行目标，汇合后不能继续沿用分支前的值。
					Block top = blocks[blocks.Count - 1];
					bool travelChanged = targets.Any(t => t.Var == "#travel" && t.Scope.Any(s => s.Block == top));
					blocks.RemoveAt(blocks.Count - 1);
					if (travelChanged) targets.Add(("#travel", "", "", false, blocks.Select(b => (b, b.Branch)).ToList()));
				}
				continue;
			}

			if ((m = VariableNext.Match(line)).Success)
			{
				var target = targets.LastOrDefault(t => t.Var == m.Groups[2].Value && InScope(t.Scope));
				if (target.Travel && blocks.Count == 0) script.TravelForward = true;
				if (target.Target != null && target.Target.StartsWith("#temp:", StringComparison.Ordinal))
					AddExit(script, blocks, choices, switches, e => { e.TempSlot = int.Parse(target.Target.Substring(6)); e.AfterScene = m.Groups[1].Value == "SetCurrentStoryScript"; });
				else if (!string.IsNullOrEmpty(target.Target) || !string.IsNullOrEmpty(target.Pool))
					AddExit(script, blocks, choices, switches, e => { e.Target = target.Target; e.TravelTarget = TravelTarget(); e.EventPool = target.Pool; e.AfterScene = m.Groups[1].Value == "SetCurrentStoryScript"; });
			}
			if ((m = SetCharacter.Match(line)).Success)
			{
				speaker = m.Groups[1].Value;
			}
			foreach (Match t in StoryText.Matches(line))
			{
				// 剧情 Mod 缺辅助文件时才说的安装提示，每段剧本开头都带一份，不算剧情，也不能当段落标题
				if (t.Groups[1].Value.EndsWith("_INSTALL_MISSING", StringComparison.Ordinal))
				{
					continue;
				}
				script.Lines.Add(t.Groups[1].Value);
				if (line.StartsWith("say(", StringComparison.Ordinal))
				{
					script.Talk.Add((CurrentPath(blocks, choices, switches), speaker, t.Groups[1].Value));
					speaker = "";
				}
			}
			foreach (Match t in AddStory.Matches(line))
			{
				script.Records.Add(t.Groups[1].Value);
			}
			foreach (Match c in Command.Matches(line))
			{
				string[] args = CommandArg.Matches(c.Groups[2].Value).Cast<Match>().Select(x => x.Groups[1].Success ? x.Groups[1].Value : x.Groups[2].Value).ToArray();
				script.Commands.Add((CurrentPath(blocks, choices, switches), c.Groups[1].Value, args));
			}
			foreach (Match t in Modify.Matches(line))
			{
				Match tracked = Tracked.Match(t.Value);
				if (tracked.Success)
				{
					script.Modifies.Add((CurrentPath(blocks, choices, switches), tracked.Groups[1].Value, tracked.Groups[2].Value, tracked.Groups[3].Value));
				}
				string effect = new LOMAssistant.LuaParse.Action(LOMAssistant.LuaParse.ActionType.ModifyAction, t.Value).Description;
				if (!string.IsNullOrEmpty(effect))
				{
					script.Effects.Add((CurrentPath(blocks, choices, switches), TextConverter.ToSimplified(RichText.Strip(effect))));
				}
			}
			if ((m = Next.Match(line)).Success)
			{
				AddExit(script, blocks, choices, switches, e => { e.Target = m.Groups[2].Value; e.TravelTarget = TravelTarget(); e.AfterScene = m.Groups[1].Value == "SetCurrentStoryScript"; });
			}
			if ((m = Scene.Match(line)).Success)
			{
				string scene = m.Groups[1].Value;
				if (scene == "Combat" || scene == "Battle")
				{
					script.Fight = true;
					if (scene == "Combat" && m.Groups[2].Value.Length > 0)
					{
						script.Fights.Add((CurrentPath(blocks, choices, switches), m.Groups[2].Value));
					}
				}
				else if (scene == "Free")
				{
					AddExit(script, blocks, choices, switches, e => e.ToMap = true);
				}
				else if (scene == "Title")
				{
					AddExit(script, blocks, choices, switches, e => e.ToTitle = true);
				}
				else if ((scene == "GameOver" || scene == "End") && m.Groups[2].Value.Length > 0)
				{
					script.Endings.Add((CurrentPath(blocks, choices, switches), scene == "GameOver", m.Groups[2].Value));
				}
			}
			if ((m = EndPanel.Match(line)).Success)
			{
				script.Endings.Add((CurrentPath(blocks, choices, switches), false, m.Groups[1].Value));
			}
			if ((m = CgPanel.Match(line)).Success)
			{
				script.Cgs.Add((CurrentPath(blocks, choices, switches), m.Groups[1].Value));
			}
			if ((m = Achievement.Match(line)).Success)
			{
				script.Achievements.Add((CurrentPath(blocks, choices, switches), m.Groups[1].Value));
			}
			if ((m = MainSet.Match(line)).Success)
			{
				string mission = m.Groups[1].Value;
				AddExit(script, blocks, choices, switches, e => e.MainMission = mission);
			}
		}
		script.TravelForward &= !script.Branches && script.Lines.Count == 0 && script.Checks.Count == 0
			&& script.Modifies.Count == 0 && script.Commands.Count == 0 && script.Exits.Count == 0;
		script.Lines = script.Lines.Distinct().ToList();
		return script;
	}

	/// <summary>只解析显式设置的旅行续接，不读取运行中的旅行状态，也不改写回放用的 Target。</summary>
	internal static string FlowTarget(StoryExit exit) => exit.TravelTarget.Length > 0 && (Travels(exit) || Get(exit.Target)?.TravelForward == true)
		? exit.TravelTarget : exit.Target;

	/// <summary>赶路时抽路上的随机事件：事件演完照样接到赶路前记下的那段，剧情没在这里断。</summary>
	internal static bool Travels(StoryExit exit) => exit.EventPool.Length > 0 && exit.TravelTarget.Length > 0;

	/// <summary>按当前所在的分岔记一个去处；同一条路上的「接到剧本」和「推进主线」合成一条。</summary>
	private static void AddExit(StoryScript script, List<Block> blocks, Dictionary<string, (string Kind, Dictionary<int, StoryStep> Rows)> choices,
		Dictionary<string, string> switches, Action<StoryExit> fill)
	{
		List<StoryStep> path = CurrentPath(blocks, choices, switches);
		StoryExit same = script.Exits.Find(e => SamePath(e.Path, path));
		if (same == null)
		{
			same = new StoryExit { Path = path };
			script.Exits.Add(same);
		}
		else if (same.Target.Length > 0 || same.EventPool.Length > 0)
		{
			// 同一条路上再跳一次：前一个是战斗后接着的剧本，这次是马上要去的
			var copy = new StoryExit { Path = path };
			fill(copy);
			if ((copy.Target.Length > 0 || copy.EventPool.Length > 0) && (copy.Target != same.Target || copy.EventPool != same.EventPool))
			{
				script.Exits.Add(copy);
				return;
			}
		}
		fill(same);
	}

	/// <summary>当前所在的分岔（从外到里）。</summary>
	private static List<StoryStep> CurrentPath(List<Block> blocks, Dictionary<string, (string Kind, Dictionary<int, StoryStep> Rows)> choices, Dictionary<string, string> switches)
	{
		var path = new List<StoryStep>();
		foreach (Block block in blocks)
		{
			if (block.Var.Length == 0)
			{
				continue;
			}
			if (choices.TryGetValue(block.Var, out var choice))
			{
				if (!block.Else && choice.Rows.TryGetValue(block.Arm, out StoryStep row) && row.Key.Length > 0)
				{
					path.Add(new StoryStep { Kind = choice.Kind, Key = row.Key, Requirement = row.Requirement, Range = row.Range });
				}
			}
			else if (switches.TryGetValue(block.Var, out string name))
			{
				path.Add(new StoryStep { Kind = StoryStep.Branch, Key = name, Arm = block.Else ? 0 : block.Arm });
			}
		}
		return path;
	}

	internal static bool IsPrefix(List<StoryStep> prefix, List<StoryStep> path)
	{
		return prefix.Count <= path.Count && SamePath(prefix, path.Take(prefix.Count).ToList());
	}

	private static bool SamePath(List<StoryStep> a, List<StoryStep> b)
	{
		if (a.Count != b.Count)
		{
			return false;
		}
		for (int i = 0; i < a.Count; i++)
		{
			if (a[i].Kind != b[i].Kind || a[i].Key != b[i].Key || a[i].Arm != b[i].Arm)
			{
				return false;
			}
		}
		return true;
	}

	/// <summary>
	/// 选了这个选项（或掷到这一档）以后的对白：这段剧本里这条路上的，直接接到别的剧本时加上那段剧本开头不分岔的。
	/// 游戏里选项后面的已读标记和剧情图用的是同一份，两边的数字才一致。
	/// </summary>
	internal static List<string> ChoiceLines(StoryScript s, string kind, string key)
	{
		bool OnArm(List<StoryStep> path) => path.Any(st => st.Kind == kind && st.Key == key);
		var lines = s.Talk.Where(t => OnArm(t.Path)).Select(t => t.Key).ToList();
		foreach (StoryExit exit in s.Exits.Where(e => OnArm(e.Path) && !e.ToMap && !e.ToTitle))
		{
			StoryScript next = Get(FlowTarget(exit));
			if (next != null && !string.Equals(next.Name, s.Name, StringComparison.OrdinalIgnoreCase))
			{
				lines.AddRange(next.Talk.Where(t => t.Path.Count == 0).Select(t => t.Key));
			}
		}
		return lines.Distinct().ToList();
	}

	/// <summary>剧情图里一个去处自己的对白，按它最后一步算：选项、掷骰同 ChoiceLines；条件只算这一支的，和「分支判定手动选择」一样。</summary>
	internal static List<string> ExitLines(StoryScript s, StoryExit exit)
	{
		StoryStep last = exit.Path.LastOrDefault();
		if (last == null)
		{
			return new List<string>();
		}
		if (last.Kind != StoryStep.Branch)
		{
			return ChoiceLines(s, last.Kind, last.Key);
		}
		// 老写法每一支都记成 0，分不出哪句属于哪一支，不算
		bool Same(StoryStep st) => st.Kind == last.Kind && st.Key == last.Key;
		return s.Talk.SelectMany(t => t.Path).Concat(s.Exits.SelectMany(e => e.Path)).Any(st => Same(st) && st.Arm > 0)
			? s.Talk.Where(t => t.Path.Any(st => Same(st) && st.Arm == last.Arm)).Select(t => t.Key).Distinct().ToList()
			: new List<string>();
	}

	/// <summary>这些剧本的对白读过多少（全部周目）；没有对白返回 null。只差一句不写成 100，只读过一句不写成 0。</summary>
	public static int? ReadPercent(IEnumerable<string> lines)
	{
		var keys = new HashSet<string>(lines, StringComparer.Ordinal);
		if (keys.Count == 0 || ReadStorySystem.Instance == null)
		{
			return null;
		}
		int read = keys.Count(k => ReadStorySystem.Instance.ExistKey(k));
		return read == 0 ? 0 : read == keys.Count ? 100 : Math.Min(99, Math.Max(1, (int)Math.Round(100.0 * read / keys.Count)));
	}

	/// <summary>剧情记录（回想里那一行）的文字。</summary>
	public static string Legend(string key)
	{
		try
		{
			string text = LocalizationManager.Instance.LocaleResolver.GetString("LegendInfo/" + key);
			if (!string.IsNullOrWhiteSpace(text) && text != "LegendInfo/" + key)
			{
				return TextConverter.ToSimplified(Regex.Replace(text, "<[^>]+>", "").Replace("\n", " ").Trim());
			}
		}
		catch
		{
		}
		return "";
	}

	/// <summary>选项、掷骰结果的文字（游戏里显示的那句）。</summary>
	public static string OptionText(string key)
	{
		// 只要选项原文：不要选项提示接在后面的结果说明
		OptionInfoPatch.Raw = true;
		try
		{
			string text = LocalizationManager.Instance.LocaleResolver.GetStoryText(key);
			if (!string.IsNullOrWhiteSpace(text) && text != key)
			{
				return TextConverter.ToSimplified(Regex.Replace(text, "<[^>]+>", "").Replace("\n", " ").Trim());
			}
		}
		catch
		{
		}
		finally
		{
			OptionInfoPatch.Raw = false;
		}
		return key;
	}

	/// <summary>一步分岔写成一句话，条件带当前值。</summary>
	public static string Describe(StoryStep step)
	{
		return Describe(step, text => text);
	}

	// 界面按句式和参数分别翻译，再拼成说明；原来的重载仍返回原文。
	internal static string Describe(StoryStep step, Func<string, string> format)
	{
		switch (step.Kind)
		{
			case StoryStep.Option:
				string need = step.Requirement.Length > 0 ? DataHelper.ParseConditionCheckpoint(step.Requirement) : "";
				return string.Format(format(need.Length > 0 ? "选「{0}」（需 {1}）" : "选「{0}」"), format(OptionText(step.Key)), format(TextConverter.ToSimplified(need)));
			case StoryStep.Dice:
				return string.Format(format(step.Range.Length > 0 ? "掷骰「{0}」（{1}）" : "掷骰「{0}」"), format(OptionText(step.Key)), step.Range);
			default:
				if (step.Arm == 0)
				{
					return format(Otherwise(step.Key, true));
				}
				string arm = DataHelper.SwitchBranchCondition(step.Key, step.Arm);
				return arm.Length > 0 ? string.Format(format("若 {0}"), format(TextConverter.ToSimplified(arm))) : format("条件不明");
		}
	}

	/// <summary>分支判断前面几支的条件（不带当前值），给「否则」用。</summary>
	public static List<string> ArmConditions(string checkpoint)
	{
		var arms = new List<string>();
		for (int i = 1; i <= 12; i++)
		{
			string text = RichText.Strip(DataHelper.SwitchBranchCondition(checkpoint, i)).Trim();
			if (text.Length == 0 || text == "以上条件都不满足")
			{
				break;
			}
			arms.Add(TextConverter.ToSimplified(Regex.Replace(text, @" → 当前[^ ]*", "").Replace(" 需", "").Trim()));
		}
		return arms;
	}

	/// <summary>分支判断的「以上都不满足」那一支：写出不满足的是哪些条件。</summary>
	public static string Otherwise(string checkpoint, bool full)
	{
		var arms = ArmConditions(checkpoint);
		if (arms.Count == 0)
		{
			return "否则";
		}
		if (!full)
		{
			// 先按界面语言翻译完整条件，再沿用每条 18 字的简略显示，避免截断后无法匹配译文。
			arms = arms.Select(TextConverter.ForDisplay).Select(a => a.Length > 18 ? a.Substring(0, 18) + "…" : a).ToList();
		}
		return arms.Count == 1 ? "否则（不满足：" + arms[0] + "）" : "否则（以下都不满足：" + string.Join("；", arms.ToArray()) + "）";
	}

	/// <summary>一段剧情的名字：它第一条剧情记录（回想里那一行），没有就用剧本名。</summary>
	public static string SegmentName(string script)
	{
		StoryScript s = Get(script);
		string legend = s == null ? "" : s.Records.Select(Legend).FirstOrDefault(t => t.Length > 0) ?? "";
		return legend.Length == 0 ? script : legend.Length > 16 ? legend.Substring(0, 16) + "…" : legend;
	}

	/// <summary>去处写成一句话：走过哪些分岔，接到哪段剧情、推进到哪个主线任务。</summary>
	public static string Describe(StoryExit exit)
	{
		return Describe(exit, text => text);
	}

	// 先处理每一步和每个去处，避免「若… → 选…」整段被当成一条条件。
	internal static string Describe(StoryExit exit, Func<string, string> format)
	{
		var parts = exit.Path.Select(step => Describe(step, format)).ToList();
		string where = exit.ToTitle ? format("回到标题（结局）") : exit.ToMap ? format("回到地图") : Travels(exit) ? string.Format(format("路上随机事件后接到「{0}」"), format(SegmentName(exit.TravelTarget))) : exit.EventPool.Length > 0 ? format("随机事件") : StoryPlaces.IsReturn(exit.Target) ? StoryPlaces.ReturnText(exit.Target, format) : exit.Target.Length > 0 ? string.Format(format(exit.AfterScene ? "战斗之后接到「{0}」" : "接到「{0}」"), format(SegmentName(exit.Target))) : "";
		if (exit.MainMission.Length > 0)
		{
			StoryMission mission = StoryAtlas.Find(exit.MainMission);
			where = (where.Length > 0 ? where + "，" : "") + string.Format(format("主线推进到「{0}」"), format(mission != null ? mission.Title : exit.MainMission));
		}
		parts.Add(where.Length > 0 ? where : format("（这一段里接着往下）"));
		return string.Join(" → ", parts.ToArray());
	}
}
