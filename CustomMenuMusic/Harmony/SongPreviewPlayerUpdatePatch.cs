using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using UnityEngine;

namespace CustomMenuMusic.Harmony
{
    [HarmonyPatch(typeof(SongPreviewPlayer), nameof(SongPreviewPlayer.Update))]
    public class SongPreviewPlayerUpdatePatch
    {
        private static readonly CodeInstruction s_arguments = new CodeInstruction(OpCodes.Ldc_R4, -1f);
        /// <summary>
        /// Update関数内で呼ばれる<see cref="SongPreviewPlayer.CrossfadeTo(AudioClip, float, float, float, bool, Action)"/>のsongStartTimeを-1にする処理。
        /// 絶対バグる気がする
        /// </summary>
        /// <param name="instructions"></param>
        /// <returns></returns>
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var codes = instructions.ToList();
            var crossfadeTo = AccessTools.Method(typeof(SongPreviewPlayer), nameof(SongPreviewPlayer.CrossfadeTo),
                new Type[] { typeof(AudioClip), typeof(float), typeof(float), typeof(float), typeof(bool), typeof(Action) });
            for (var i = 4; i < codes.Count; i++) {
                if (!codes[i].Calls(crossfadeTo)) {
                    continue;
                }
                // startTime is the third argument, pushed four instructions before the call
                var startTime = codes[i - 4];
                if (startTime.opcode == OpCodes.Ldc_R4 && (float)startTime.operand == 0f) {
                    codes[i - 4] = new CodeInstruction(s_arguments).MoveLabelsFrom(startTime);
                }
            }
            return codes;
        }
    }
}
