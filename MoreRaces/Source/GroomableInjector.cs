using System.Collections.Generic;
using System.Linq;
using Verse;

namespace SpeciesDiversity
{
    /// <summary>
    /// 설치된 종족에만 GroomableExtension을 주입한다.
    /// 지원 목록은 GroomingProfileDef XML이 소유하므로 종족 추가에 DLL 수정이 필요 없다.
    /// </summary>
    [StaticConstructorOnStartup]
    public static class GroomableInjector
    {
        static GroomableInjector()
        {
            Dictionary<string, HashSet<GroomType>> mappings =
                new Dictionary<string, HashSet<GroomType>>();

            List<GroomingProfileDef> profiles =
                DefDatabase<GroomingProfileDef>.AllDefsListForReading;
            for (int index = 0; index < profiles.Count; index++)
            {
                GroomingProfileDef profile = profiles[index];
                if (profile.raceDefName.NullOrEmpty()
                    || profile.groomingTypes == null
                    || profile.groomingTypes.Count == 0)
                {
                    continue;
                }

                HashSet<GroomType> types;
                if (!mappings.TryGetValue(profile.raceDefName, out types))
                {
                    types = new HashSet<GroomType>();
                    mappings.Add(profile.raceDefName, types);
                }

                types.UnionWith(profile.groomingTypes);
            }

            int injected = 0;
            int merged = 0;
            int absent = 0;
            foreach (KeyValuePair<string, HashSet<GroomType>> mapping in mappings)
            {
                ThingDef race = DefDatabase<ThingDef>.GetNamedSilentFail(mapping.Key);
                if (race == null)
                {
                    absent++;
                    continue;
                }

                GroomableExtension extension =
                    race.GetModExtension<GroomableExtension>();
                if (extension == null)
                {
                    if (race.modExtensions == null)
                    {
                        race.modExtensions = new List<DefModExtension>();
                    }

                    extension = new GroomableExtension
                    {
                        groomTypes = mapping.Value.OrderBy(type => (int)type).ToList()
                    };
                    extension.groomType = extension.groomTypes[0];
                    race.modExtensions.Add(extension);
                    injected++;
                }
                else
                {
                    extension.AddTypes(mapping.Value);
                    merged++;
                }
            }

            Log.Message(
                "[Species Diversity] 손질 프로필 적용: "
                + injected + "개 주입, " + merged + "개 병합, "
                + absent + "개 미설치 종족 건너뜀");
        }
    }
}
