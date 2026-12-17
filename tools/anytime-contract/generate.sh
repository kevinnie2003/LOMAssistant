#!/usr/bin/env bash
# 重新生成随时存档的兼容契约（LOMAssistant.Features.AnytimeSave/contract.tsv.gz）。
# 契约只覆盖随时存档真正依赖的游戏代码（范围见 CompatibilityContract.cs）。游戏里只有两种改动会停用随时存档：
#   用到的成员没了或签名变了；SaveSystem 有不经过回放拦截的存档写入（这条不看契约，直接查游戏）。
# 掷骰、随机数等回放相关的代码变了只在随时存档页显示提示，照常可用；确认不影响回放后重新生成契约，提示就消失。
# 游戏更新后先只对比：./tools/anytime-contract/generate.sh -   （逐项标出「会停用」「只提示」，没有改动时返回 0）
# 确认改动不影响存读档后再生成：./tools/anytime-contract/generate.sh
# 生成器要在 .NET Framework 或 Mono 上跑：.NET Core 起 double 常量转字符串的位数不同，会把 System.Random::Sample 误报成改动
set -euo pipefail
cd "$(dirname "$0")/../.."
GAME="${GAME:-D:/Steam/steamapps/common/LegendOfMortal}"
CSC="$(ls /c/Windows/Microsoft.NET/Framework64/v4*/csc.exe | head -1)"
OUT=tools/anytime-contract/bin
mkdir -p "$OUT"
cp "$GAME/BepInEx/core/Mono.Cecil.dll" "$OUT/"
# 旧版 csc 不认正斜杠路径
"$CSC" -nologo -out:"$(cygpath -w "$OUT/generate.exe")" -r:"$(cygpath -w "$OUT/Mono.Cecil.dll")" "$(cygpath -w tools/anytime-contract/Generate.cs)" "$(cygpath -w LOMAssistant.Features.AnytimeSave/CompatibilityContract.cs)"
C=LOMAssistant.Features.AnytimeSave/contract.tsv.gz
if [ "${1:-}" = "-" ]; then
	"$OUT/generate.exe" "$GAME/Mortal_Data/Managed" - "$C"
else
	"$OUT/generate.exe" "$GAME/Mortal_Data/Managed" "$C" $([ -f "$C" ] && echo "$C")
fi
