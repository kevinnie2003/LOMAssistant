using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace LOMAssistant.Features.AnytimeSave
{
    // Semantic contract over the game code Anytime Save actually relies on: do not
    // trust version numbers, MVIDs or metadata tokens. Replay itself is guarded at
    // run time (story scripts are hashed per save, queries are replayed from the
    // trace and any divergence stops the restore, native saves are blocked while
    // replaying), so unrelated game changes must not disable the feature.
    //   FullTypes:   layout and every method body (nested state machines included).
    //   BodyMethods: method bodies we replace or whose input we rewrite.
    //   Members:     fields/methods used through reflection; only their signatures.
    // Only two things disable the feature (Critical / UngatedWrites): a member we use is
    // gone or changed signature, or SaveSystem writes saves / unlocks achievements outside
    // the methods we block while replaying. A changed FullTypes / BodyMethods hash is a
    // warning: replay may diverge, which the run-time guards catch.
    public static class CompatibilityContract
    {
        public static string Digest(string value)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", "");
        }
        static IEnumerable<TypeDefinition> Types(IEnumerable<TypeDefinition> types)
        {
            foreach (var t in types) { yield return t; foreach (var n in Types(t.NestedTypes)) yield return n; }
        }
        static string Value(object value)
        {
            if (value == null) return "null";
            var bytes = value as byte[];
            return bytes != null ? Convert.ToBase64String(bytes) : Convert.ToString(value, CultureInfo.InvariantCulture);
        }
        static string Attributes(ICustomAttributeProvider item)
        {
            return String.Join(";", item.CustomAttributes.Select(a => a.AttributeType.FullName + ":" + Convert.ToBase64String(a.GetBlob())).OrderBy(s => s, StringComparer.Ordinal).ToArray());
        }
        static string Body(MethodDefinition method)
        {
            var s = new StringBuilder(method.FullName + "|" + ((int)method.Attributes) + "|" + ((int)method.ImplAttributes) + "|" + Attributes(method));
            foreach (var p in method.Parameters) s.Append("\nP:").Append(p.Name).Append(':').Append(((int)p.Attributes)).Append(':').Append(Value(p.Constant));
            if (!method.HasBody) return s.ToString();
            var b = method.Body;
            s.Append("\nInit:").Append(b.InitLocals);
            foreach (var v in b.Variables) s.Append("\nV:").Append(v.VariableType.FullName);
            foreach (var i in b.Instructions)
            {
                // Cecil resolves member operands to symbolic names, not tokens.
                var branch = i.Operand as Instruction;
                var branches = i.Operand as Instruction[];
                string operand = branch != null ? "@" + b.Instructions.IndexOf(branch) : branches != null
                    ? String.Join(",", branches.Select(x => "@" + b.Instructions.IndexOf(x)).ToArray()) : Value(i.Operand);
                s.Append('\n').Append(i.OpCode.Name).Append(':').Append(operand.Length).Append(':').Append(operand);
            }
            foreach (var e in b.ExceptionHandlers)
                s.Append("\nEH:").Append(((int)e.HandlerType)).Append(':').Append(b.Instructions.IndexOf(e.TryStart)).Append(':').Append(b.Instructions.IndexOf(e.TryEnd)).Append(':').Append(b.Instructions.IndexOf(e.HandlerStart)).Append(':').Append(b.Instructions.IndexOf(e.HandlerEnd)).Append(':').Append(b.Instructions.IndexOf(e.FilterStart)).Append(':').Append(e.CatchType);
            return s.ToString();
        }
        static readonly string[] Files = { "Mortal.Core.dll", "Mortal.Story.dll", "Mortal.Free.dll", "Fungus.dll", "mscorlib.dll", "UnityEngine.CoreModule.dll" };
        static readonly string[] FullTypes =
        {
            "Mortal.Story.DiceMenuDialog", "Mortal.Story.DiceCheckResult", "Mortal.Story.DiceCheckAddition",
            "System.Random", "UnityEngine.Random",
        };
        static readonly string[] BodyMethods =
        {
            "Mortal.Core.CustomMenuDialog::InteractableCacheButton", "Mortal.Core.CustomMenuDialog::get_CachedButtons",
            "Fungus.LuaEnvironment::LoadLuaFunction",
        };
        static readonly string[] Members =
        {
            "Mortal.Core.GameSave::StartStoryScript",
            "Mortal.Core.PlayerStatManagerData::get_Instance", "Mortal.Core.PlayerStatManagerData::get_CurrentStoryScript",
            "Mortal.Core.PlayerStatManagerData::SetStoryScript", "Mortal.Core.PlayerStatManagerData::SetStartScript",
            "Mortal.Core.SceneController::get_Instance", "Mortal.Core.SceneController::get_IsPrepare", "Mortal.Core.SceneController::get_IsLoading",
            "Mortal.Core.SceneController::LoadTitle", "Mortal.Core.SceneController::LoadNewScene",
            "Mortal.Core.SoundManager::get_Instance", "Mortal.Core.SoundManager::_currentMusic", "Mortal.Core.SoundManager::_currentEnvSound",
            "Mortal.Core.SoundManager::PlayMusic", "Mortal.Core.SoundManager::PlayEnvSound", "Mortal.Core.SoundManager::StopMusic",
            "Mortal.Free.FreeManager::get_Instance", "Mortal.Free.FreeManager::_rand",
            "Mortal.Free.FreeManager::get_IsProcessing", "Mortal.Free.FreeManager::get_EnableHotKey",
            "Mortal.Core.SaveSystem::get_Instance", "Mortal.Core.SaveSystem::get_CurrentSlot", "Mortal.Core.SaveSystem::SetSlot",
            "Mortal.Core.SaveSystem::GetCurrentSaveData", "Mortal.Core.SaveSystem::ExecuteLoadGameData", "Mortal.Core.SaveSystem::GetSaveDataFile",
            "Mortal.Core.SaveSystem::SaveUniverseData",
            "Mortal.Core.SaveSystem::ExecuteSaveData", "Mortal.Core.SaveSystem::ExecuteSaveJsonData", "Mortal.Core.SaveSystem::SetAchivement",
            "Mortal.Core.SaveSystem::DeleteSaveData",
        };
        // SaveSystem methods we skip while replaying (AnytimeSavePatches): every disk write and achievement
        // in SaveSystem must happen inside them, otherwise replay could overwrite native saves.
        public const string WriteGateType = "Mortal.Core.SaveSystem";
        static readonly string[] WriteGates = { "ExecuteSaveData", "ExecuteSaveJsonData", "SetAchivement", "DeleteSaveData" };
        /// <summary>A missing or changed member signature: the feature cannot work. Other differences only mean replay may diverge.</summary>
        public static bool Critical(string key)
        {
            return key.Contains("|S:");
        }
        /// <summary>Whether a contract line is still checked: older contracts list items that left the scope since (e.g. SaveSystem as a full type).</summary>
        public static bool InScope(string key)
        {
            int bar = key.IndexOf('|');
            if (bar < 0 || key.Length < bar + 3) return false;
            string kind = key.Substring(bar + 1, 2), rest = key.Substring(bar + 3);
            if (kind == "S:") return Members.Contains(rest);
            if (kind == "T:") return IsFull(rest);
            if (kind != "M:") return false;
            int space = rest.IndexOf(' '), colon = rest.IndexOf("::", StringComparison.Ordinal), paren = rest.IndexOf('(');
            if (space < 0 || colon < space || paren < colon) return false;
            string type = rest.Substring(space + 1, colon - space - 1);
            return IsFull(type) || BodyMethods.Contains(type + "::" + rest.Substring(colon + 2, paren - colon - 2));
        }
        /// <summary>Calls in SaveSystem (nested types included) that write files, unlock achievements or store
        /// settings outside the write gates; empty when every such call goes through a gate.</summary>
        public static List<string> UngatedWrites(string managed)
        {
            var found = new List<string>();
            using (var module = ModuleDefinition.ReadModule(Path.Combine(managed, "Mortal.Core.dll")))
            {
                var root = module.Types.FirstOrDefault(t => t.FullName == WriteGateType);
                if (root == null) { found.Add(WriteGateType + " missing"); return found; }
                foreach (var gate in WriteGates)
                    if (!root.Methods.Any(m => m.Name == gate)) found.Add(WriteGateType + "::" + gate + " missing");
                foreach (var type in Types(new[] { root }))
                foreach (var method in type.Methods)
                {
                    if (!method.HasBody || (type == root && WriteGates.Contains(method.Name))) continue;
                    foreach (var i in method.Body.Instructions)
                    {
                        var callee = i.Operand as MethodReference;
                        if (callee != null && Writes(callee)) found.Add(method.FullName + " -> " + callee.DeclaringType.FullName + "::" + callee.Name);
                    }
                }
            }
            return found.Distinct().ToList();
        }
        static bool Writes(MethodReference callee)
        {
            string name = callee.Name;
            switch (callee.DeclaringType.FullName)
            {
                case "System.IO.File":
                    return !(name == "Exists" || name == "OpenRead" || name == "OpenText" || name.StartsWith("Read", StringComparison.Ordinal) || name.StartsWith("Get", StringComparison.Ordinal));
                case "System.IO.FileInfo":
                    return name == "Delete" || name == "MoveTo" || name == "CopyTo" || name == "Replace" || name == "Create" || name == "CreateText"
                        || name == "AppendText" || name == "Open" || name == "OpenWrite" || name.StartsWith("set_", StringComparison.Ordinal);
                case "System.IO.Directory":
                case "System.IO.DirectoryInfo":
                    return name == "Delete" || name == "Move" || name == "MoveTo";
                case "System.IO.FileStream":
                case "System.IO.StreamWriter":
                    return name == ".ctor" && callee.Parameters.Count > 0 && callee.Parameters[0].ParameterType.FullName == "System.String";
                case "Steamworks.SteamUserStats":
                    return name.StartsWith("Set", StringComparison.Ordinal) || name == "StoreStats" || name.StartsWith("Clear", StringComparison.Ordinal)
                        || name.StartsWith("Reset", StringComparison.Ordinal) || name.StartsWith("Indicate", StringComparison.Ordinal) || name.StartsWith("Update", StringComparison.Ordinal);
                case "Steamworks.SteamRemoteStorage":
                    return name.Contains("Write") || name.Contains("Delete") || name.Contains("Forget") || name.Contains("Share");
                case "UnityEngine.PlayerPrefs":
                    return name.StartsWith("Set", StringComparison.Ordinal) || name.StartsWith("Delete", StringComparison.Ordinal) || name == "Save";
            }
            return false;
        }
        static bool IsFull(string type)
        {
            return FullTypes.Any(t => type == t || type.StartsWith(t + "/", StringComparison.Ordinal));
        }
        public static SortedDictionary<string, string> Snapshot(string managed)
        {
            var result = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (string file in Files)
            using (var module = ModuleDefinition.ReadModule(Path.Combine(managed, file)))
            foreach (var type in Types(module.Types))
            {
                string prefix = file + "|";
                if (IsFull(type.FullName))
                {
                    var shape = new StringBuilder(type.FullName + "|" + ((int)type.Attributes) + "|" + type.BaseType + "|" + type.PackingSize + "|" + type.ClassSize + "|" + Attributes(type));
                    foreach (var face in type.Interfaces) shape.Append("\nI:").Append(face.InterfaceType.FullName);
                    // Preserve field order: native/Unity serialization may depend on it.
                    foreach (var f in type.Fields) shape.Append("\nF:").Append(f.FullName).Append('|').Append(((int)f.Attributes)).Append('|').Append(f.Offset).Append('|').Append(Value(f.Constant)).Append('|').Append(Value(f.InitialValue)).Append('|').Append(Attributes(f));
                    result[prefix + "T:" + type.FullName] = Digest(shape.ToString());
                    foreach (var method in type.Methods) result[prefix + "M:" + method.FullName] = Digest(Body(method));
                    continue;
                }
                foreach (var method in type.Methods)
                    if (BodyMethods.Contains(type.FullName + "::" + method.Name)) result[prefix + "M:" + method.FullName] = Digest(Body(method));
                foreach (string member in Members)
                {
                    if (!member.StartsWith(type.FullName + "::", StringComparison.Ordinal)) continue;
                    string name = member.Substring(type.FullName.Length + 2);
                    var signatures = type.Fields.Where(f => f.Name == name).Select(f => f.FullName + "|" + (f.IsStatic ? "static" : "instance"))
                        .Concat(type.Methods.Where(m => m.Name == name).Select(m => m.FullName + "|" + (m.IsStatic ? "static" : "instance")))
                        .OrderBy(x => x, StringComparer.Ordinal).ToArray();
                    if (signatures.Length != 0) result[prefix + "S:" + member] = Digest(String.Join("\n", signatures));
                }
            }
            return result;
        }
        public static string Serialize(SortedDictionary<string, string> snapshot)
        { return String.Join("\n", snapshot.Select(p => p.Value + "\t" + p.Key).ToArray()) + "\n"; }
        public static SortedDictionary<string, string> Parse(string text)
        {
            var result = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var line in text.Split('\n'))
            {
                if (line.Length == 0) continue;
                var at = line.IndexOf('\t');
                if (at != 64) throw new InvalidDataException("Invalid compatibility contract");
                result.Add(line.Substring(at + 1).TrimEnd('\r'), line.Substring(0, at));
            }
            if (result.Count < 50) throw new InvalidDataException("Incomplete compatibility contract");
            return result;
        }
        public static List<string> Differences(SortedDictionary<string, string> expected, SortedDictionary<string, string> current)
        {
            var differences = new List<string>();
            foreach (var p in expected) { string value; if (InScope(p.Key) && (!current.TryGetValue(p.Key, out value) || value != p.Value)) differences.Add(p.Key); }
            return differences;
        }
    }
}

