using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace HardcodedTranslator
{
    /// <summary>
    /// 문자열이 화면에 나가는 공통 지점에 사전을 끼운다.
    ///
    ///   Widgets.Label(Rect, string)   일반 글자. TaggedString 판과 기즈모, 우클릭 메뉴,
    ///                                 편지, 대화창 본문도 결국 여기로 온다.
    ///   Widgets.LabelEllipses         말줄임 계산 전에 바꿔야 잘린 원문이 남지 않는다.
    ///   Widgets.ButtonTextWorker      ButtonText 계열 버튼 전부.
    ///   Widgets.ButtonTextSubtle      목록형 버튼.
    ///   Text.CalcSize / CalcHeight    칸 크기를 바뀐 글자로 재야 잘리거나 겹치지 않는다.
    ///   ActiveTip.FinalText           마우스를 올렸을 때 뜨는 설명. 문자열과 지연 함수
    ///                                 둘 다 이 속성을 거친다.
    ///   Messages.Message(Message)     화면 위쪽 알림과 기록.
    ///
    /// 패치는 하나씩 따로 건다. 엔진 버전에 따라 어떤 대상이 없어도 나머지는 동작한다.
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class HardcodedPatches
    {
        private const string HarmonyId = "GG.HardcodedTranslator";

        static HardcodedPatches()
        {
            try
            {
                HardcodedDictionary.Load();
            }
            catch (Exception ex)
            {
                Log.Error("[HardcodedTranslator] 사전을 불러오지 못했습니다: " + ex);
                return;
            }
            if (!HardcodedDictionary.Active)
            {
                return;
            }

            Harmony harmony = new Harmony(HarmonyId);
            Prefix(harmony, AccessTools.Method(typeof(Widgets), nameof(Widgets.Label), new[] { typeof(Rect), typeof(string) }), nameof(LabelPrefix));
            Prefix(harmony, AccessTools.Method(typeof(Widgets), nameof(Widgets.LabelEllipses), new[] { typeof(Rect), typeof(string) }), nameof(LabelPrefix));
            Prefix(harmony, AccessTools.Method(typeof(Widgets), "ButtonTextWorker"), nameof(LabelPrefix));
            Prefix(harmony, AccessTools.Method(typeof(Widgets), nameof(Widgets.ButtonTextSubtle)), nameof(LabelPrefix));
            Prefix(harmony, AccessTools.Method(typeof(Text), nameof(Text.CalcSize), new[] { typeof(string) }), nameof(TextPrefix));
            Prefix(harmony, AccessTools.Method(typeof(Text), nameof(Text.CalcHeight), new[] { typeof(string), typeof(float) }), nameof(TextPrefix));
            Prefix(harmony, AccessTools.Method(typeof(Messages), nameof(Messages.Message), new[] { typeof(Message), typeof(bool) }), nameof(MessagePrefix));

            MethodInfo tip = AccessTools.PropertyGetter(typeof(ActiveTip), "FinalText");
            if (tip != null)
            {
                Patch(harmony, tip, null, new HarmonyMethod(typeof(HardcodedPatches), nameof(TipPostfix)));
            }
            else
            {
                Log.Warning("[HardcodedTranslator] 패치 대상 없음: ActiveTip.FinalText");
            }
        }

        private static void Prefix(Harmony harmony, MethodInfo target, string prefix)
        {
            if (target == null)
            {
                Log.Warning("[HardcodedTranslator] 패치 대상 없음: " + prefix);
                return;
            }
            Patch(harmony, target, new HarmonyMethod(typeof(HardcodedPatches), prefix), null);
        }

        private static void Patch(Harmony harmony, MethodInfo target, HarmonyMethod prefix, HarmonyMethod postfix)
        {
            try
            {
                harmony.Patch(target, prefix, postfix);
            }
            catch (Exception ex)
            {
                Log.Warning("[HardcodedTranslator] " + target.DeclaringType?.Name + "." + target.Name + " 패치 실패: " + ex.Message);
            }
        }

        private static void LabelPrefix(ref string label)
        {
            label = HardcodedDictionary.Apply(label);
        }

        private static void TextPrefix(ref string text)
        {
            text = HardcodedDictionary.Apply(text);
        }

        private static void MessagePrefix(Message msg)
        {
            if (msg != null)
            {
                msg.text = HardcodedDictionary.Apply(msg.text);
            }
        }

        private static void TipPostfix(ref string __result)
        {
            __result = HardcodedDictionary.Apply(__result);
        }
    }
}
