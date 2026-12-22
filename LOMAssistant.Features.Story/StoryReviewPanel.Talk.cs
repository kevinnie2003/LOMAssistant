using System;
using System.Collections.Generic;
using System.Linq;
using Mortal.Core;
using UnityEngine;

namespace LOMAssistant.Features.Story;

// 剧情图右栏的「对白」：选中的那一段的完整对白，按分岔分开，没读过的标出来；点方块里的一行只看那一支。
public partial class StoryReviewPanel
{
	/// <summary>一行：分岔说明（Head）或一句对白。文字已经是界面语言。</summary>
	private sealed class TalkRow
	{
		public string Text = "";
		public bool Head;
	}

	private bool _flowTalk;
	/// <summary>选中方块里的第几行，-1 是整段。</summary>
	private int _flowWay = -1;
	private List<TalkRow> _talk;
	private (FlowBox Box, int Way, string Language) _talkFor;
	private readonly LazyRows _talkRows = new LazyRows();

	private void DrawTalk(FlowBox box, float width, float height)
	{
		bool branch = _flowWay >= 0 && _flowWay < box.Ways.Count;
		if (branch)
		{
			GUILayout.Label(box.Ways[_flowWay].Short, _heading);
			if (GUILayout.Button("看整段对白", _button, Ctl()))
			{
				_flowWay = -1;
				_flowDetailScroll = Vector2.zero;
			}
		}
		else if (box.Ways.Count > 1)
		{
			GUILayout.Label("点中间方块里的一行，只看那一支的对白", _muted);
		}
		// 点按钮的这一次刷新里还照原来的画，下一次再换，排版前后才一致
		var current = (box, branch ? _flowWay : -1, TextConverter.DisplayLanguage);
		if (_talk == null || (Event.current.type == EventType.Layout && !_talkFor.Equals(current)))
		{
			_talk = BuildTalk(box, branch ? box.Ways[current.Item2].Paths : null);
			_talkFor = current;
		}
		if (_talk.Count == 0)
		{
			GUILayout.Label(branch ? "这一支没有对白" : "这一段没有对白", _muted);
			return;
		}
		_talkRows.Begin(width + "|" + _scale + "|" + ModFont.Mode, _flowDetailScroll.y, height, _talk.Count, S(50));
		for (int i = 0; i < _talk.Count; i++)
		{
			TalkRow row = _talk[i];
			if (_talkRows.Row(i.ToString(), row.Text))
			{
				if (row.Head)
				{
					GUILayout.Space(S(10));
				}
				GUILayout.Label(row.Text, row.Head ? _muted : _rich);
				_talkRows.Measure(isRow: !row.Head);
			}
		}
		_talkRows.End();
	}

	private static List<TalkRow> BuildTalk(FlowBox box, List<List<StoryStep>> paths)
	{
		var rows = new List<TalkRow>();
		// 只有一条路、没有分岔的那一行（「接着」）就是整段
		bool whole = paths == null || paths.All(p => p.Count == 0);
		var scripts = whole
			? box.Chain.Select(n => string.Equals(n, box.Last.Name, StringComparison.OrdinalIgnoreCase) ? box.Last : StoryScripts.Get(n)).Where(s => s != null).ToList()
			: new List<StoryScript> { box.Last };
		var spoken = new HashSet<string>(StringComparer.Ordinal);
		string lastPath = "";
		foreach (StoryScript script in scripts)
		{
			var lines = (whole ? script.Talk : OwnTalk(script, paths)).Select(t => (t.Path, Id: FlowPathKey(t.Path), t.Speaker, t.Key, Text: DisplayLine(t.Key))).Where(t => t.Text.Length > 0).ToList();
			for (int i = 0; i < lines.Count; i++)
			{
				var line = lines[i];
				spoken.Add(line.Key);
				if (line.Id != lastPath)
				{
					// 同一条路上接连的几句算一组，分岔说明后面写这一组读过多少
					int? read = StoryScripts.ReadPercent(lines.Skip(i).TakeWhile(t => t.Id == line.Id).Select(t => t.Key));
					string mark = read == null || read == 100 ? "" : read == 0 ? "〔未读〕" : "〔读过 " + read + "%〕";
					string where = line.Path.Count == 0 ? TextConverter.ForDisplay("合回来以后")
						: string.Join("\n", line.Path.Select(step => OnPaper(StoryScripts.Describe(step, TextConverter.ForDisplay))).ToArray());
					rows.Add(new TalkRow { Head = true, Text = TextConverter.Verbatim + "<b>" + where + "</b><color=#A3302A>" + TextConverter.ForDisplay(mark) + "</color>" });
					lastPath = line.Id;
				}
				rows.Add(new TalkRow
				{
					Text = TextConverter.Verbatim + (Unread(line.Key) ? "<color=#A3302A>" + TextConverter.ForDisplay("〔未读〕") + "</color>" : "")
						+ "<color=#73644F>" + TextConverter.ForDisplay(Ai.AiKnowledge.Speaker(line.Speaker)) + "</color>　" + line.Text
				});
			}
		}
		// 读过的比例也算选项文字：对白都读过、比例却不满时，差的就是这些
		if (whole)
		{
			var options = scripts.SelectMany(s => s.Lines).Distinct().Where(k => !spoken.Contains(k) && Unread(k)).Select(DisplayLine).Where(t => t.Length > 0).ToList();
			if (options.Count > 0)
			{
				rows.Add(new TalkRow { Head = true, Text = "<b>还没出现过的选项</b>" });
				rows.AddRange(options.Select(t => new TalkRow { Text = TextConverter.Verbatim + "「" + t + "」" }));
			}
		}
		return rows;
	}

	private static bool Unread(string key) => ReadStorySystem.Instance != null && !ReadStorySystem.Instance.ExistKey(key);

	// 繁体界面直接用游戏原文，不从简体转回来
	private static string DisplayLine(string key) => TextConverter.DisplayLanguage == "ChineseTraditional" ? StoryAtlas.LineRaw(key) : StoryAtlas.LineText(key);

	/// <summary>只在这几条路上才有的对白：走到这一步之前同一条分岔上的，和走了以后再往下分的；不经分岔的不算。</summary>
	private static IEnumerable<(List<StoryStep> Path, string Speaker, string Key)> OwnTalk(StoryScript script, IEnumerable<List<StoryStep>> paths) =>
		script.Talk.Where(t => t.Path.Count > 0 && paths.Any(p => p.Count > 0 && (StoryScripts.IsPrefix(t.Path, p) || StoryScripts.IsPrefix(p, t.Path))));

	/// <summary>一个选项在剧本里的位置（所在菜单的分岔加上选它这一步）。</summary>
	private static IEnumerable<List<StoryStep>> OptionPaths(StoryScript script, string key)
	{
		for (int i = 0; i < script.Menus.Count && i < script.MenuPaths.Count; i++)
		{
			StoryStep option = script.Menus[i].Find(s => s.Kind == StoryStep.Option && s.Key == key);
			if (option != null)
			{
				yield return script.MenuPaths[i].Concat(new[] { option }).ToList();
			}
		}
	}
}
