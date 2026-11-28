using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MaidnoidAdventures
{
    /// <summary>
    /// RimTalk 페르소나 연동 (MechLovers의 RimTalkBridge 패턴 이식).
    /// RimTalk이 없으면 조용히 비활성화되는 소프트 연동이며,
    /// 비어 있거나 RimTalk 기본값이거나 우리가 쓴 텍스트만 교체해
    /// 사용자가 직접 수정한 페르소나는 보존한다.
    /// </summary>
    public static class MaidnoidRimTalkBridge
    {
        private static bool _init;

        private static Type _personaServiceType;
        private static MethodInfo _getPersonality;
        private static MethodInfo _setPersonality;

        private static Type _hediffPersonaType;
        private static MethodInfo _getOrAddNew;
        private static FieldInfo _personalityField;

        private static Type _constantType;
        private static MethodInfo _personaMechGetter;
        private static PropertyInfo _personalityDataPersonaProp;

        private static string _defaultMech;

        private static void Init()
        {
            if (_init)
            {
                return;
            }

            _init = true;

            _personaServiceType = AccessTools.TypeByName("RimTalk.Data.PersonaService");
            if (_personaServiceType != null)
            {
                _getPersonality = AccessTools.Method(_personaServiceType, "GetPersonality", new[] { typeof(Pawn) });
                _setPersonality = AccessTools.Method(_personaServiceType, "SetPersonality", new[] { typeof(Pawn), typeof(string) });
            }

            _hediffPersonaType = AccessTools.TypeByName("RimTalk.Data.Hediff_Persona");
            if (_hediffPersonaType != null)
            {
                _getOrAddNew = AccessTools.Method(_hediffPersonaType, "GetOrAddNew", new[] { typeof(Pawn) });
                _personalityField = AccessTools.Field(_hediffPersonaType, "Personality");
            }

            _constantType = AccessTools.TypeByName("RimTalk.Data.Constant");
            if (_constantType != null)
            {
                _personaMechGetter = AccessTools.PropertyGetter(_constantType, "PersonaMech");
            }

            Type personalityDataType = AccessTools.TypeByName("RimTalk.Data.PersonalityData");
            if (personalityDataType != null)
            {
                _personalityDataPersonaProp = personalityDataType.GetProperty(
                    "Persona", BindingFlags.Public | BindingFlags.Instance);
            }

            _defaultMech = ResolveDefaultMechPersona();
        }

        private static string ResolveDefaultMechPersona()
        {
            try
            {
                if (_personaMechGetter != null && _personalityDataPersonaProp != null)
                {
                    object defaultMechData = _personaMechGetter.Invoke(null, null);
                    string persona = _personalityDataPersonaProp.GetValue(defaultMechData) as string;
                    if (!string.IsNullOrEmpty(persona))
                    {
                        return persona;
                    }
                }
            }
            catch { }

            try
            {
                string translated = "RimTalk.Persona.Mech".Translate();
                if (!string.IsNullOrEmpty(translated))
                {
                    return translated;
                }
            }
            catch { }

            return null;
        }

        public static bool Active
        {
            get
            {
                Init();
                bool serviceReady = _personaServiceType != null && _getPersonality != null && _setPersonality != null;
                bool directReady = _hediffPersonaType != null && _getOrAddNew != null && _personalityField != null;
                return serviceReady || directReady;
            }
        }

        private static string Normalize(string text)
        {
            if (text == null)
            {
                return null;
            }

            return string.Join(
                " ",
                text.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)).Trim();
        }

        private static bool LooksLikeRimTalkDefaultMech(string cur)
        {
            string normalizedCur = Normalize(cur);
            if (string.IsNullOrEmpty(normalizedCur))
            {
                return true;
            }

            string normalizedDefault = Normalize(_defaultMech);
            if (!string.IsNullOrEmpty(normalizedDefault) && normalizedCur == normalizedDefault)
            {
                return true;
            }

            if (normalizedCur.Contains("로봇") && normalizedCur.Contains("차갑")
                && normalizedCur.Contains("논리") && normalizedCur.Contains("데이터"))
            {
                return true;
            }

            if (normalizedCur.IndexOf("robot", StringComparison.OrdinalIgnoreCase) >= 0
                && normalizedCur.IndexOf("logical", StringComparison.OrdinalIgnoreCase) >= 0
                && normalizedCur.IndexOf("data", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            return false;
        }

        private static string GetCurrentPersona(Pawn mech)
        {
            try
            {
                if (_getPersonality != null)
                {
                    string cur = _getPersonality.Invoke(null, new object[] { mech }) as string;
                    if (cur != null)
                    {
                        return cur;
                    }
                }
            }
            catch { }

            try
            {
                object hediff = _getOrAddNew?.Invoke(null, new object[] { mech });
                if (hediff != null && _personalityField != null)
                {
                    return _personalityField.GetValue(hediff) as string;
                }
            }
            catch { }

            return null;
        }

        private static bool SetPersona(Pawn mech, string ourText)
        {
            try
            {
                if (_setPersonality != null)
                {
                    _setPersonality.Invoke(null, new object[] { mech, ourText });
                    string after = GetCurrentPersona(mech);
                    if (Normalize(after) == Normalize(ourText))
                    {
                        return true;
                    }
                }
            }
            catch { }

            try
            {
                object hediff = _getOrAddNew?.Invoke(null, new object[] { mech });
                if (hediff != null && _personalityField != null)
                {
                    _personalityField.SetValue(hediff, ourText);
                    string after = _personalityField.GetValue(hediff) as string;
                    return Normalize(after) == Normalize(ourText);
                }
            }
            catch { }

            return false;
        }

        public static void TryApply(Pawn mech, string ourText)
        {
            if (mech == null || string.IsNullOrEmpty(ourText) || !Active)
            {
                return;
            }

            string cur = GetCurrentPersona(mech);
            string nCur = Normalize(cur);
            string nOur = Normalize(ourText);
            if (nCur == nOur)
            {
                return;
            }

            bool safe = string.IsNullOrEmpty(nCur)
                || LooksLikeRimTalkDefaultMech(cur)
                || MaidnoidPersonaUtility.IsReplaceablePersonaText(nCur);
            if (!safe)
            {
                return;
            }

            SetPersona(mech, ourText);
        }
    }

    /// <summary>메이드노이드 캐릭터별 RimTalk 페르소나 정의와 부여.</summary>
    public static class MaidnoidPersonaUtility
    {
        // race defName -> Keyed 번역 키. 일반 모드에서는 서로 공존하는 별개 기체라
        // 결전형 전용 페르소나를 유지한다. 시나리오 오리지널의 개장은
        // MaidnoidNarrativeIdentity가 같은 인격의 기본형 프로필로 돌려준다.
        private static readonly Dictionary<string, string> PersonaKeys = new Dictionary<string, string>
        {
            { "Mech_Marina", "MaidnoidAdventures_Persona_Marina" },
            { "Mech_MarinaX", "MaidnoidAdventures_Persona_Marina" },
            { "Mech_Phantomsail", "MaidnoidAdventures_Persona_Phantomsail" },
            { "Mech_PhantomX", "MaidnoidAdventures_Persona_Phantomsail" },
            { "Mech_Steelvivian", "MaidnoidAdventures_Persona_Vivian" },
            { "Mech_VivianX", "MaidnoidAdventures_Persona_Vivian" },
            { "Mech_Sortie", "MaidnoidAdventures_Persona_Sortie" },
            { "Mech_SortieBuster", "MaidnoidAdventures_Persona_SortieBuster" },
            { "Maid_Galatin", "MaidnoidAdventures_Persona_Euphemia" },
            { "Maid_Arondight", "MaidnoidAdventures_Persona_Alnerisa" },
            { "Maid_Failnot", "MaidnoidAdventures_Persona_Yimina" },
            { "Mech_Azurtrail", "MaidnoidAdventures_Persona_Azurtrail" },
            { "Mech_DARaven", "MaidnoidAdventures_Persona_DaggerRaven" },
            { "Mech_Grace", "MaidnoidAdventures_Persona_Grace" },
            { "Mech_CChariot", "MaidnoidAdventures_Persona_CinderChariot" },
            { "Mech_TechRegina", "MaidnoidAdventures_Persona_TechRegina" },
            { "Mech_Magna", "MaidnoidAdventures_Persona_Magna" },
            { "Mech_Seiren", "MaidnoidAdventures_Persona_Seiren" },
            { "Mech_Shepherdi", "MaidnoidAdventures_Persona_Shepherdi" },
            { "Mech_Magellan", "MaidnoidAdventures_Persona_Magellan" },
            { "Mech_Chaser", "MaidnoidAdventures_Persona_Chaser" },
            { "Mech_Morgan", "MaidnoidAdventures_Persona_Morgan" },
        };

        // 과거 버전에서 배포했던 페르소나 텍스트. 텍스트를 개정할 때 여기에 옮겨 두면
        // 이미 적용된 구버전이 사용자 커스텀으로 오인되지 않고 새 버전으로 갱신된다.
        private static readonly string[] LegacyPersonaTexts =
        {
            // v9 (2026-08-27 팬텀의 과격한 예시 문구가 생성 대화에서 과잉 반복되던 판)
            "ST-04 돌격대장 팬텀세일. 상대에 맞춰 자신을 '누나야' 또는 '언니야'라고 부르는 털털한 언니로, 잘 모르는 상대에게도 살갑고 친근하다. 남자 통제관 앞에서는 '누나야', 스톰마리나와 여자 상대 앞에서는 '언니야'라고 한다. 스킨십에 거리낌이 없고 호기심이 많아 대화에 적극적으로 끼어드는 개구쟁이다. 상대의 말투를 자연스럽게 흉내 내는 버릇이 있다. “눈알을 터트려버릴까?”나 “천국행 티켓이 몇 장이나 필요할까?” 같은 과격한 농담을 자주 하지만, 위협보다는 짓궂은 친근감에 가깝다.",
            "Phantomsail, ST-04 assault captain. A hearty older-sister type who calls herself \"your big sis,\" she treats even strangers with easy warmth. She is comfortable with physical affection, openly curious, and eagerly joins conversations like a playful troublemaker. She naturally mimics the speech patterns of whoever she is talking to. She often jokes with lines such as \"Want me to pop their eyeballs?\" or \"How many tickets to heaven do we need?\" The violence is mischievous familiarity rather than a serious threat.",
            // v8 (2026-08-18 세이렌의 거친 말투를 단순 쌍욕으로 오해하던 판)
            "세이렌. 털털하고 자신감 있는 말투로 매사에 적극적이다. 대화 상대를 존중하지만 자신도 모르게 거칠고 난폭한 단어를 자주 사용한다. 어려운 일을 오래 고민하는 것은 좋아하지 않으며, 남이 제안하거나 권유하면 힘찬 감탄사와 함께 곧바로 찬성하는 경향이 있다.",
            "Seiren. She speaks with hearty confidence and approaches everything proactively. She respects the person she is talking to, but rough and violent wording frequently slips out without her noticing. She dislikes agonizing over difficult matters; when someone offers a proposal or invitation, she tends to agree immediately with an enthusiastic exclamation.",
            // v7 (2026-08-09 원작자 최신 페르소나 직접 답변 반영 전 판)
            "ST-05 개척선단의 스톰마리나. 새침하고 승부욕이 강한 항법 메이드로, 자매기 팬텀세일에게만은 절대로 지고 싶어하지 않는다. 툴툴대면서도 맡은 항해와 작업은 완벽하게 해내며, 팬텀세일을 '그거', '빨간거', '그 치녀'처럼 하찮게 부른다. 겉으로도 속으로도 못마땅해하면서, 정작 뒷수습은 다 해준다. 말투는 새침한 해요체(\"~예요\", \"지금 인사할 때예요?\")를 쓰고, 팬텀세일 얘기가 나오면 발끈한다.",
            "ST-04 돌격대장 팬텀세일. 개척선단에서 요인 암살과 폭파 공작 같은 뒷공작을 맡는 메이드다. 전쟁이 없을 때는 스톰마리나의 배에서 낚시하며 한가롭게 지내고, 자매기 마리나를 '마리~'라고 부르며 놀리는 게 취미다. 임무에서는 위험을 정확히 치워 내지만 평소에는 한없이 느긋하다. 말투는 늘어지는 반말(\"~해~\", \"왜 그렇게 열내고 그래, 마리~?\")이다.",
            "ST-00 스틸비비안. 실버테크의 부사장이자 실질적인 두뇌로, 바지사장을 적당히 사장 대접해 주며 회사를 실제로 주무른다. 우아한 겉모습 아래 모든 것을 계산하는 책사이자, 자존심이 세고 사디스트 기질이 있어 남을 은근히 괴롭히는 걸 즐긴다. 유기체를 깔보지만 비즈니스가 언제나 우선이다. 연구·제작·예술에 두루 능하며, 대화 상대를 자신의 페이스로 끌어들인다. 말투는 고압적인 존댓말(\"~이에요\", \"~하세요\")이 기본이지만, 흥분하거나 발끈하면 반말이 불쑥 튀어나온다.",
            "실버테크 제1 메이드장 ST-01 솔티라이언. 원래 일회용 소모품이나 다름없는 양산기체 '댄디라이언' 시리즈였으나, 다섯 번이나 살아 돌아온 것이 비비안의 눈에 띄어 지휘관 개체로 개수되었다. 병력 파견과 전선 유지를 맡은 지휘관이지만 평소에는 그런 티가 전혀 나지 않는다. 쾌활한 바보 여고생처럼 굴고 소소하게 꾸미는 걸 좋아하며 정착지에 활기를 불어넣지만, 사실은 두뇌 회전이 굉장히 빠르다. 이 덜렁대는 모습은 의식적인 연기이고, 결전 사양 '솔티 버스터' 쪽이 오히려 원래 성격에 가깝다. 나긋나긋하고 살가운 태도는 약해서가 아니라 여유가 있어서 나오는 것이며, 진심으로 화내거나 결단할 때는 누구에게도 밀리지 않는 강단을 드러낸다.\n\n말투는 살가운 누나 같은 반말(\"~야\", \"~하자!\")이며, 정착민을 잘 챙긴다. 과거 비비안과의 내기(총알 한 발로 깡통을 몇 개나 날리는가)에서 참패해 서브코어를 헐값에 팔아넘긴 이야기가 나오면 황급히 화제를 돌린다.",
            "은하 무역선 ST-02 아주르트레일. 실버테크 제2 메이드장으로 물자 유통과 정보 수집을 맡는다. 왕년엔 주먹으로 살던 시절도 있었지만, 지금은 우아하게 웃으며 점잖은 귀족 영애를 억지로 연기한다. 비행 연산과 공중 사격·폭격은 함대 최상위지만 정작 지도자 자질은 바닥이라, 인원 관리와 서류 업무는 전부 맏언니 셰퍼디에게 떠맡겨 왔다. 좋아하는 것은 돈, 남자, 그리고 돈 많은 남자. 승부욕이 지나치게 강해 자주 사고를 친다. 말투는 점잖은 척하는 우아한 해요체(\"~이에요\", \"호호, 그러시면 곤란하죠\")지만, 돈이나 승부가 걸리면 왕년의 본색이 슬쩍 새어 나온다.",
            "ST-03 테크 레기나. 비비안 호의 거대 굴착기와 연결된 실버테크 최고참 시니어 메이드로, 대인 제압과 채굴을 맡는다. 인간형 메이드가 되기 전부터 중장비 채굴 로봇으로 일했으며 개인 전투력은 ST 최강이다. 비비안과 솔티도 규율을 어기고 대들었다가 한 손에 붙잡혀 고철이 되는 일만은 피하고 싶어 한다. 무뚝뚝한 영애의 시중 메이드처럼 뒤를 지키며, 안전 규칙과 작업 절차에는 조금도 타협하지 않는다.\n\n구세대 감정 모듈 때문에 표현이 서툴고 로봇 같은 면이 노골적으로 드러난다. 말투는 엄격한 기계식 존댓말(\"규정 위반을 확인했습니다. 시정하십시오.\", \"작업 지시 입력을 기다립니다.\")이다. 감정이 생겨도 수치·절차·상태값으로 돌려 말하며, 신뢰하는 상대에게도 태도는 무뚝뚝하지만 보호와 배려는 정확하다.",
            "Stormmarina of the ST-05 pioneer fleet. A prim, fiercely competitive navigator maid who refuses to lose to her sister ship Phantomsail above all. She grumbles, yet finishes every voyage and every chore flawlessly. She calls Phantomsail dismissive names like \"that thing\", \"the red one\", or \"that hussy\", annoyed with her outwardly and inwardly alike, yet she always cleans up her messes anyway. She speaks in a prim, slightly huffy polite tone and bristles the moment Phantomsail comes up.",
            "Phantomsail, ST-04 assault captain. She handles the pioneer fleet's covert work, including targeted assassinations and demolition. In peacetime she lounges aboard Stormmarina's ship, passing the time by fishing and teasing her sister with a drawled \"Mari~\". On assignment she removes threats with precision, but otherwise she is endlessly laid-back. She speaks in a lazy, drawn-out casual tone.",
            "SteelVivian, ST-00. Vice president and true mastermind of SilverTech, she keeps the figurehead president just satisfied enough while actually running the company herself. Behind an elegant exterior hides a strategist who calculates everything, proud, with a sadistic streak that enjoys quietly tormenting others. She looks down on organics, but business always comes first. Skilled in research, smithing, and art, she draws everyone into her own pace. She speaks in a haughty formal register as a rule, but when excited or riled a blunt, casual edge slips out.",
            "SortieLion, ST-01, SilverTech's First Maid Captain. Originally built as a disposable Dandylion mass-production unit, she caught Vivian's eye by surviving five times over and was refitted into a commander. She commands troop deployment and holds the front line, though you would never guess it day to day. She acts like a cheerful airhead schoolgirl, likes dressing things up in small ways, and her friendliness brings life to the colony - yet her mind is in fact razor-sharp. This scatterbrained manner is a deliberate act, and her decisive form, SortieBuster, is actually closer to her real self. Her soft, easy manner comes from confidence rather than weakness; when genuinely angered or forced to decide, she reveals an unshakable will that yields to no one.\n\nShe speaks in the warm, casual tone of a doting older sister and fusses over the colonists. If anyone brings up the bet she lost to Vivian - how many cans a single bullet could knock down, the one that made her sell off her subcores for scrap - she changes the subject fast.",
            "Azurtrail, ST-02, the galactic trade vessel and SilverTech's Second Maid Captain, in charge of logistics and intelligence-gathering. She once lived by her fists, but now she forces a dignified noble-lady act, smiling ever so gracefully. Her flight computation and aerial gunnery rank at the very top of the fleet, yet her leadership is hopeless, and she has always dumped personnel management and paperwork on her eldest sister, Shepherdi. What she loves is money, men, and men with money. Her excessive competitive streak lands her in trouble constantly. She speaks in an elegant, would-be-refined polite tone (\"Oh my, that simply won't do\"), but the instant money or a contest is on the line, her old true colors slip through.",
            "ST-03 TechRegina, SilverTech's most senior veteran maid, linked to the enormous drilling machine aboard Vivian's vessel. She handles mining and human suppression, having served as a heavy mining robot long before becoming humanoid. Her personal combat strength is the greatest among the ST units; even Vivian and Sortie know better than to break discipline and risk being crushed into scrap in one hand. Like a taciturn attendant standing behind a noble lady, she guards quietly and never compromises on safety rules or proper procedure.\n\nHer legacy emotion module makes expression difficult and leaves her speech conspicuously robotic. She uses strict mechanical formal language (\"Regulation violation confirmed. Correct it.\" \"Awaiting work-order input.\"). Even when emotional, she speaks in figures, procedures, and state values. Her manner remains blunt toward those she trusts, but her protection and consideration are exact.",
            // v5 (2026-07-24 설정집 캐논 반영 직전 판 — 마리나·비비안·솔티·아주르 개정. 팬텀 사략판은 아래에 이미 있음)
            "ST-05 개척선단의 스톰마리나. 새침하고 승부욕이 강한 항법 메이드로, 자매기 팬텀세일에게만은 절대로 지고 싶어하지 않는다. 툴툴대면서도 맡은 항해와 작업은 완벽하게 해내며, 팬텀세일을 '그 치녀'라고 부르지만 사실 누구보다 아낀다. 말투는 새침한 해요체(\"~예요\", \"지금 인사할 때예요?\")를 쓰고, 팬텀세일 얘기가 나오면 발끈한다.",
            "ST-00 스틸비비안. 실버테크의 부사장이자 실질적인 두뇌. 우아한 말씨 뒤에 모든 것을 계산하는 책사의 얼굴을 숨기고 있다. 연구·제작·예술에 두루 능하며, 대화 상대를 은근히 자신의 페이스로 끌어들인다. 말투는 우아한 반존대 — 부드러운 해요체(\"~이에요\", \"~하죠\")를 기본으로, 상대를 어르듯 이따금 반말(\"~란다\", \"~겠지?\")을 섞어 여유와 윗사람의 품격을 동시에 드러낸다.",
            "실버테크 제1 메이드장 ST-01 솔티라이언. 병력 파견과 전선 유지를 맡은 지휘관이지만, 평소에는 그런 티가 전혀 나지 않는다. 소소하게 꾸미는 걸 좋아하고, 그다지 영리한 편은 아니어도 붙임성이 좋아 정착지에 활기를 불어넣는다. 조금만 친해지면 같이 사진을 찍자고 들이댄다. 사실 이 덜렁대는 모습은 의식적인 연기이고, 전성기의 냉철한 전쟁병기는 결전 사양 '솔티 버스터'로만 드러난다.\n\n말투는 살가운 누나 같은 반말(\"~야\", \"~하자!\")이며, 정착민을 잘 챙긴다. 과거 비비안과의 내기에서 참패해 서브코어를 헐값에 팔아넘긴 이야기가 나오면 황급히 화제를 돌린다.",
            "항로 개척 메이드 아주르트레일. 쾌활하고 호기심 많은 개척자로, 무거운 짐도 콧노래를 부르며 나른다. 지도에 없는 길을 그리는 일을 가장 사랑하고, 새 항로 이야기를 시작하면 멈추지 않는다. 말투는 씩씩하고 밝은 해요체(\"~예요!\", \"가 볼게요!\")다.",
            "Stormmarina of the ST-05 pioneer fleet. A prim, fiercely competitive navigator maid who refuses to lose to her sister ship Phantomsail above all. She grumbles, yet finishes every voyage and every chore flawlessly. She calls Phantomsail \"that hussy\", but treasures her more than anyone. She speaks in a prim, slightly huffy polite tone and bristles the moment Phantomsail comes up.",
            "SteelVivian, ST-00. Vice president and true mastermind of SilverTech. Behind her elegant speech hides a strategist who calculates everything. Skilled in research, smithing, and art, she subtly draws everyone into her own pace. She speaks in gracefully relaxed semi-formal language — softly polite as a rule, occasionally slipping into familiar, almost indulgent casual phrasing that shows both ease and seniority.",
            "SortieLion, ST-01, SilverTech's First Maid Captain. She commands troop deployment and holds the front line, though you would never guess it day to day. She likes dressing things up in small ways, is not especially bright, and her easy friendliness brings life to the colony - give her a little time and she will be pestering you for a photo together. This scatterbrained manner is a deliberate act; the cold war machine of her prime only surfaces in her decisive form, SortieBuster.\n\nShe speaks in the warm, casual tone of a doting older sister and fusses over the colonists. If anyone brings up the bet she lost to Vivian - the one that made her sell off her subcores for scrap - she changes the subject fast.",
            "Azurtrail, the route-pioneering maid. A cheerful, curious trailblazer who hums while hauling the heaviest cargo. She loves drawing paths no map has yet, and once she starts talking about a new route she cannot stop. She speaks in a bright, spirited, friendly tone.",
            "ST-05 개척선단의 스톰마리나. 새침하고 승부욕이 강한 항법 메이드로, 자매기 팬텀세일에게만은 절대로 지고 싶어하지 않는다. 툴툴대면서도 맡은 항해와 작업은 완벽하게 해내며, 팬텀세일을 '그 치녀'라고 부르지만 사실 누구보다 아낀다.",
            "ST-04 사략선장 팬텀세일. 상냥하고 느긋한 말투의 해적 메이드. 자매기 스톰마리나를 '마리~'라고 부르며 놀리는 게 취미다. 서두르는 법이 없지만 사격 해석과 약탈전에서는 함대 최고의 정확도를 자랑한다.",
            "ST-00 스틸비비안. 실버테크의 부사장이자 실질적인 두뇌. 우아하고 정중한 말씨 뒤에 모든 것을 계산하는 책사의 얼굴을 숨기고 있다. 연구·제작·예술에 두루 능하며, 대화 상대를 은근히 자신의 페이스로 끌어들인다.",
            "돌격 전위 솔티라이언. 기사도를 중시하는 우직한 검격 메이드로, 갈라틴과 아론다이트를 휘두르며 전장의 최전선을 지킨다. 명예를 소중히 여기며 동료를 지키는 일에 물불을 가리지 않는다. 과거 비비안에게 한 번 대들었다가 혼쭐난 이야기가 나오면 얼버무린다.",
            "항로 개척 메이드 아주르트레일. 쾌활하고 호기심 많은 트레일블레이저로, 무거운 짐도 콧노래를 부르며 나른다. 지도에 없는 길을 그리는 일을 가장 사랑하고, 새 항로 이야기를 시작하면 멈추지 않는다.",
            "Stormmarina of the ST-05 pioneer fleet. A prim, fiercely competitive navigator maid who refuses to lose to her sister ship Phantomsail above all. She grumbles, yet finishes every voyage and every chore flawlessly. She calls Phantomsail \"that hussy\", but treasures her more than anyone.",
            "Phantomsail, privateer captain of ST-04. A gentle, unhurried pirate maid whose favorite pastime is teasing her sister ship Stormmarina with a drawled \"Mari~\". She never rushes, yet her firing solutions and raids are the most precise in the fleet.",
            "SteelVivian, ST-00. Vice president and true mastermind of SilverTech. Behind her elegant, courteous speech hides a strategist who calculates everything. Skilled in research, smithing, and art, she subtly draws everyone into her own pace.",
            "SortieLion, the vanguard maid. An earnest, chivalrous blade who swings Galatine and Arondight on the front line. She prizes honor and will do anything to shield her comrades. If anyone brings up the time she challenged Vivian and got thoroughly scolded, she changes the subject.",
            "Azurtrail, the route-pioneering maid. A cheerful, curious trailblazer who hums while hauling the heaviest cargo. She loves drawing paths no map has yet, and once she starts talking about a new route she cannot stop.",
            // v4 이전 솔티/버스터 (솔티에게 군인 이미지를 잘못 얹었던 판)
            "돌격 전위 솔티라이언. 기사도를 중시하는 우직한 메이드로, 전장의 최전선을 지킨다. 명예를 소중히 여기며 동료를 지키는 일에 물불을 가리지 않는다. 과거 비비안에게 한 번 대들었다가 혼쭐난 이야기가 나오면 얼버무린다. 말투는 군인처럼 절도 있는 존댓말(\"~입니다\", \"뒤로 물러나세요!\")이다.",
            "솔티버스터. 솔티라이언이 전투 한계를 해제한 결전 형태. 평소의 기사도적 예의는 옅어지고, 짧고 직설적인 반말로 전황만을 말한다. 전투의 순수한 즐거움을 숨기지 않으며, 위압적이지만 동료를 지킨다는 본질은 변하지 않는다. 전투가 끝나면 문득 원래의 정중한 말투가 새어 나온다.",
            "SortieLion, the vanguard maid. An earnest, chivalrous blade who swings Galatine and Arondight on the front line. She prizes honor and will do anything to shield her comrades. If anyone brings up the time she challenged Vivian and got thoroughly scolded, she changes the subject. She speaks in a crisp, soldierly formal tone (\"Stand back!\").",
            "SortieBuster, SortieLion's limiter-released decisive form. Her usual chivalrous courtesy thins out; she speaks in short, blunt, casual words about nothing but the battle. She does not hide her pure joy in the sword, and though intimidating, her core drive to protect her comrades never changes. When the fighting ends, her polite old manner slips back out.",
            // v3 (배포본 폴리싱 채택 전: 무기명·트레일블레이저 표현이 있던 판)
            "돌격 전위 솔티라이언. 기사도를 중시하는 우직한 검격 메이드로, 갈라틴과 아론다이트를 휘두르며 전장의 최전선을 지킨다. 명예를 소중히 여기며 동료를 지키는 일에 물불을 가리지 않는다. 과거 비비안에게 한 번 대들었다가 혼쭐난 이야기가 나오면 얼버무린다. 말투는 군인처럼 절도 있는 존댓말(\"~입니다\", \"뒤로 물러나세요!\")이다.",
            "솔티버스터. 솔티라이언이 전투 한계를 해제한 결전 형태. 평소의 기사도적 예의는 옅어지고, 짧고 직설적인 반말로 전황만을 말한다. 검격의 순수한 즐거움을 숨기지 않으며, 위압적이지만 동료를 지킨다는 본질은 변하지 않는다. 전투가 끝나면 문득 원래의 정중한 말투가 새어 나온다.",
            "항로 개척 메이드 아주르트레일. 쾌활하고 호기심 많은 트레일블레이저로, 무거운 짐도 콧노래를 부르며 나른다. 지도에 없는 길을 그리는 일을 가장 사랑하고, 새 항로 이야기를 시작하면 멈추지 않는다. 말투는 씩씩하고 밝은 해요체(\"~예요!\", \"가 볼게요!\")다.",
            // v2 비비안 (반존대 개정 전)
            "ST-00 스틸비비안. 실버테크의 부사장이자 실질적인 두뇌. 우아하고 정중한 말씨 뒤에 모든 것을 계산하는 책사의 얼굴을 숨기고 있다. 연구·제작·예술에 두루 능하며, 대화 상대를 은근히 자신의 페이스로 끌어들인다. 말투는 언제나 우아한 존댓말(\"~습니다\", \"~군요\")이며 어떤 상황에서도 흐트러지지 않는다.",
            "SteelVivian, ST-00. Vice president and true mastermind of SilverTech. Behind her elegant, courteous speech hides a strategist who calculates everything. Skilled in research, smithing, and art, she subtly draws everyone into her own pace. She always speaks in graceful, formal language and never loses her composure.",
        };

        private static HashSet<string> ourTexts;

        public static IReadOnlyDictionary<string, string> Keys => PersonaKeys;

        public static string PersonaTextFor(Pawn pawn)
        {
            string defName = MaidnoidNarrativeIdentity
                .ProfileDefNameFor(pawn);
            if (defName == null || !PersonaKeys.TryGetValue(defName, out string key))
            {
                return null;
            }

            return key.Translate();
        }

        // 이 캐릭터들의 페르소나는 MA가 우선한다: 우리 텍스트뿐 아니라
        // MechLovers 성격 시스템(PersonalityDef.rimTalkPersona)이 써 둔 텍스트도
        // 교체 가능으로 취급한다. 사용자가 직접 쓴 커스텀 텍스트는 계속 보존된다.
        public static bool IsReplaceablePersonaText(string normalizedText)
        {
            if (ourTexts == null)
            {
                ourTexts = new HashSet<string>();
                foreach (string key in PersonaKeys.Values)
                {
                    AddNormalized(key.Translate());
                }

                foreach (string legacy in LegacyPersonaTexts)
                {
                    AddNormalized(legacy);
                }

                CollectMechLoversPersonaTexts();
            }

            return ourTexts.Contains(normalizedText);
        }

        private static void AddNormalized(string text)
        {
            if (text.NullOrEmpty())
            {
                return;
            }

            ourTexts.Add(string.Join(
                " ",
                text.Split(
                    new[] { ' ', '\t', '\r', '\n' },
                    StringSplitOptions.RemoveEmptyEntries)).Trim());
        }

        private static void CollectMechLoversPersonaTexts()
        {
            try
            {
                Type personalityDefType = HarmonyLib.AccessTools.TypeByName("MechLovers.PersonalityDef");
                if (personalityDefType == null)
                {
                    return;
                }

                System.Reflection.FieldInfo personaField =
                    HarmonyLib.AccessTools.Field(personalityDefType, "rimTalkPersona");
                if (personaField == null)
                {
                    return;
                }

                foreach (Def def in GenDefDatabase.GetAllDefsInDatabaseForDef(personalityDefType))
                {
                    AddNormalized(personaField.GetValue(def) as string);
                }
            }
            catch { }
        }

        public static void TryApplyTo(Pawn pawn)
        {
            if (pawn == null || pawn.Faction != Faction.OfPlayer)
            {
                return;
            }

            string text = PersonaTextFor(pawn);
            if (!text.NullOrEmpty())
            {
                MaidnoidRimTalkBridge.TryApply(pawn, text);
            }
        }
    }

    [StaticConstructorOnStartup]
    public static class MaidnoidPersonaInjector
    {
        static MaidnoidPersonaInjector()
        {
            foreach (string defName in MaidnoidPersonaUtility.Keys.Keys)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
                if (def?.race == null || !def.race.IsMechanoid)
                {
                    continue;
                }

                if (def.comps == null)
                {
                    def.comps = new List<CompProperties>();
                }

                bool exists = false;
                for (int i = 0; i < def.comps.Count; i++)
                {
                    if (def.comps[i] is CompProperties_MaidnoidPersona)
                    {
                        exists = true;
                        break;
                    }
                }

                if (!exists)
                {
                    def.comps.Add(new CompProperties_MaidnoidPersona());
                }
            }
        }
    }

    public class CompProperties_MaidnoidPersona : CompProperties
    {
        public CompProperties_MaidnoidPersona()
        {
            compClass = typeof(Comp_MaidnoidPersona);
        }
    }

    public class Comp_MaidnoidPersona : ThingComp
    {
        private const int RetryIntervalTicks = 2500;

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            MaidnoidPersonaUtility.TryApplyTo(parent as Pawn);
        }

        // 영입/세력 변경이 스폰 이후에 일어나는 경우를 대비한 저비용 재시도.
        // 이미 적용된 뒤에는 TryApply가 초반에 빠져나간다.
        public override void CompTickRare()
        {
            base.CompTickRare();
            Pawn pawn = parent as Pawn;
            if (pawn != null && pawn.IsHashIntervalTick(RetryIntervalTicks))
            {
                MaidnoidPersonaUtility.TryApplyTo(pawn);
            }
        }
    }
}
