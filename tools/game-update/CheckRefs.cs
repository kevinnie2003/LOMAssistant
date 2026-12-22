// 检查编好的 Mod 直接引用的游戏类型、方法、字段在每一版游戏里都有：编译只对着当前这一版，
// 游戏给方法加个可选参数，源码照样编译通过，编出来的 Mod 在旧版游戏上却会报找不到方法。
// 用法见 tools/game-update.sh：check-refs.exe <Mod dll> <当前游戏的 Managed> <各版留底的程序集目录…>
// 只有新版才有、代码里已经按版本分开调用的，写进 Known。用 .NET Framework 自带的旧版 csc 编译，只能用 C# 5 的写法。
using System;
using System.IO;
using System.Linq;
using System.Text;
using Mono.Cecil;

internal static class CheckRefs
{
	private static readonly string[] Known = { };

	private static int Main(string[] args)
	{
		Console.OutputEncoding = new UTF8Encoding(false);
		int bad = 0;
		foreach (string version in args.Skip(2))
		{
			// 留底的目录只有游戏自己的程序集，Unity 等其他的用当前游戏的
			var resolver = new DefaultAssemblyResolver();
			foreach (string dir in resolver.GetSearchDirectories()) resolver.RemoveSearchDirectory(dir);
			resolver.AddSearchDirectory(version);
			resolver.AddSearchDirectory(args[1]);
			using (var mod = ModuleDefinition.ReadModule(args[0], new ReaderParameters { AssemblyResolver = resolver }))
			{
				var types = mod.GetTypeReferences().Where(t => IsGame(t) && t.Resolve() == null).Select(t => t.FullName);
				var members = mod.GetMemberReferences().Where(m => IsGame(m.DeclaringType.GetElementType()) && m.DeclaringType.Resolve() != null && m.Resolve() == null).Select(m => m.FullName);
				var missing = types.Concat(members).Where(name => !Known.Contains(name)).Distinct().ToList();
				Console.WriteLine(Path.GetFileName(version.TrimEnd('/', '\\')) + "：" + (missing.Count == 0 ? "都有" : "缺 " + missing.Count + " 个"));
				foreach (string name in missing) Console.WriteLine("  " + name);
				bad += missing.Count;
			}
		}
		return bad == 0 ? 0 : 1;
	}

	private static bool IsGame(TypeReference type)
	{
		return type != null && type.Scope != null && (type.Scope.Name.StartsWith("Mortal.", StringComparison.Ordinal) || type.Scope.Name == "Assembly-CSharp");
	}
}
