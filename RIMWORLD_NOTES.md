# RimWorld 엔진 함정 노트

작업하면서 **디컴파일로 직접 확인한** 것만 적는다. 추측은 넣지 않는다.

여기 있는 항목은 대부분 "며칠을 태운 뒤에야 알아낸 것"이다. 새 기능을 만들기 전에
관련 절을 먼저 훑으면 같은 곳에 두 번 빠지지 않는다.

각 항목은 `무엇이 함정인가` / `왜 그런가` / `어떻게 피하는가` 순서로 적는다.

---

## 1. 맵과 중력부양선

### `Map.IsPlayerHome` 는 제거된 맵에서도 true 를 반환한다

바닐라 구현이 이렇다.

```csharp
if (!wasSpawnedViaGravShipLanding && ...) return PlayerHasGravEngine(this);
return true;
```

`wasSpawnedViaGravShipLanding` 은 **맵에 저장되는 필드**다. 중력부양선으로 만든 맵은
게임에서 제거된 뒤에도 이 값이 남아 `IsPlayerHome` 이 계속 true 다.

**증상**: 캐시한 맵을 붙들고 있는 퀘스트가 죽은 맵에 습격을 소환하려다
`pathGrid` 가 null 이라 매 틱 NullReferenceException. 재조준도 안 되어 퀘스트가 영영 안 온다.

**해법**: 맵이 살아 있는지는 `Find.Maps` 포함 여부로만 확인할 수 있다.
MA 의 `MaidnoidMapValidity.Exists` 가 그 구현이다. 맵을 캐시하는 모든 곳에서 써야 한다.

이 함정은 두 번 물렸다. 한 번은 0-5 즉시 완료, 한 번은 전 챕터 퀘스트 정지.

### 발사 창에 안 뜨는 폰

콜로니스트는 `pawnsToBoard` 에 들어가지 않는다.
`RitualBehaviorWorker_GravshipLaunch.TryExecuteOn` 이 거기 넣는 것은
방문자(하선), 군락 동물, 군락 메카뿐이다. 콜로니스트는 **오직 의식 참가자로서만** 탑승한다.

참가자로만 잡히면 하던 작업은 강제로 끊긴다
(`RitualBehaviorWorker.TryExecuteOn` 의 `playerForced` 분기가 `EndCurrentJob(InterruptForced)`).
즉 작업 종류는 탑승을 막지 못한다. 누락은 곧 "참가자 목록에 없다"는 뜻이다.

### `AncientHatch` 지하 목표물은 포켓맵 생성 중에 옮긴다

Odyssey의 `MapPortal.GeneratePocketMap()`은 포켓맵을 만들기 직전에
`PocketMapUtility.currentlyGeneratingPortal = this`를 세우고, 생성이 끝나면 null로 되돌린다.
`AncientHatch.GetExtraGenSteps()`는 `AncientStockpile` GenStep을 돌려 실제 지하 `PocketMap`을 만든다.

**함정**: 사이트의 중요 물품은 퀘스트 생성 때 `SitePart.things`라는 `ThingOwner` 안에 있다.
지상 `GenStep_ItemStash`와 지하 상자 GenStep을 동시에 연결하면 같은 Thing의 소유자가 둘이 되거나,
지상에 먼저 배치되어 지하 상자가 비게 된다.

**해법**: 지하 전용 SitePart에는 지상 `GenStep_ItemStash`를 연결하지 않는다. 커스텀 해치가 base의
`AncientStockpile` 뒤에 목표 GenStep을 하나 더 yield하고, 그 GenStep이
`currentlyGeneratingPortal.Map.Parent`의 SitePart를 찾아 물품을 `Building_Crate`의 ThingOwner로
직접 transfer한다. 포켓맵의 원래 사이트는 `PocketMapParent.sourceMap.Parent`로 역추적한다.

### 독립 포켓맵은 생물군계·타일 공유·실패 회수를 함께 설계한다

`PocketMapUtility.GeneratePocketMap`이 만드는 `PocketMapParent.Tile`은 기본적으로
`PlanetTile.Invalid`다. `Map.FinalizeInit()`의 `MapPlantGrowthRateCalculator.BuildFor(map)`는
생물군계의 `AllWildPlants` 중 방목 동물이 먹을 수 있는 식물을 모은 뒤에만 각 식물의 60일치 온도와
일조량을 계산한다(1.6 DLL 디컴파일 확인). 따라서 일반 야외 생물군계를 넣으면 무효 타일이
`TileTemperaturesComp.RetrieveCachedData`까지 내려가 `IndexOutOfRangeException`이 난다.

**해법 A**: 실제 월드 기후를 재현해야 하는 독립 지도는 유효한 별도 타일 정책을 설계한다.
**해법 B**: 기억·시뮬레이션처럼 실제 기후가 필요 없는 포켓맵은 야생 식물과 동물이 전혀 없는 전용
`BiomeDef`를 써서 온도 샘플링 자체가 생기지 않게 하고, 부모 타일은 `Invalid`로 유지한다.

출발 지도와 같은 `sourceMap.Tile`을 빌리는 방식은 범용 해법이 아니다. Dubs Bad Hygiene처럼 같은
월드 타일의 모든 맵을 하나의 네트워크 후보로 묶는 모드는 출발 지도와 포켓맵을 같은 배관망으로
오인해 초기화 NRE를 낼 수 있다. 선택적 호환 패치는 무효 타일에 대한 그 모드의 교차 지도 갱신만
건너뛰고, 실제 타일의 배관 계산은 그대로 두어야 한다.

직접 만든 부모는 일반 월드 오브젝트 목록에 등록하지 않고, 생성 성공 뒤에만
`Find.World.pocketMaps`에 넣는다.

생성 예외도 별도로 회수해야 한다. `GenerateMap`은 `Current.Game.AddMap(map)`을 콘텐츠 생성보다 먼저
호출하므로, 메서드가 값을 반환하기 전에 예외가 나면 호출자의 `Map` 변수는 null인데 반쯤 생성된 맵은
`Find.Maps`에 남는다. 그러면 `MapDrawer`, `GlowGrid`, `FishShadowComponent` 같은 미완성 컴포넌트가
계속 틱하며 연쇄 NRE를 낸다. 호출 전에 `Find.Maps`를 스냅샷하고 실패 시 새 맵을
`DeinitAndRemoveMap`으로 제거하되, 미완성 deinit까지 실패하면 목록에서라도 반드시 떼어 낸다.

또한 `GenStep_RockChunks`를 패치하는 외부 모드는 `MapGenerator.PlayerStartSpot`이 이미 유효하다고
가정할 수 있다. 독립 generator에 RockChunks를 넣는다면 `FindPlayerStartSpot`도 포함해 더 낮은 order에서
먼저 실행되게 한다.

---

## 2. 메카노이드에 사람 기능 붙이기

메카는 humanlike 가 아니라서 바닐라 곳곳에서 막힌다. 관문 위치를 미리 알아 두면 좋다.

| 기능 | 막는 곳 | 비고 |
|---|---|---|
| 침대 | `RestUtility.CanUseBedEver` 맨 첫 줄 `IsMechanoid` | 다음 줄 `Humanlike != bed_humanlike` 에서 또 걸림 |
| 잡담 | `SocialInteractionUtility.CanInitiate/CanReceiveRandomInteraction` | 받는 쪽만 열면 대부분 동작 |
| 말 걸기 | `Pawn_InteractionsTracker` 자체가 없음 | `AddComponentsForSpawn` 이 `RaceProps.IsFlesh` 일 때만 생성. ML 은 추적기 없이 `MechInitiatedSocial` 로 우회 |
| 수유 | `ChildcareUtility.CanFeed` 의 `Humanlike` | 산모 쪽 검사는 **여기 한 곳뿐** |
| 젖 충전 | `HediffComp_Lactating.TryCharge` 가 `needs.food` 없으면 무동작 | 메카는 food need 가 없다 |
| 침대 누운 각도 | `PawnRenderer.BodyAngle` 의 `pawn.RaceProps.Humanlike` | 안 열면 침대와 어긋나 가로로 눕는다 |

### 새 차체의 나이 표시는 두 값을 함께 초기화한다

`Pawn_AgeTracker.AgeNumberString`은 생물학적 나이와 연대기 나이가 다르면 연대기 나이를 괄호 안에
함께 표시한다. 따라서 새로 생성한 차체를 0살로 보이게 하면서 `AgeBiologicalTicks`만 0으로 바꾸면
기존에 뽑힌 큰 나이가 괄호 안에 남는다.

**해법**: 생성 범위를 좁힌 뒤 `AgeBiologicalTicks`와 `AgeChronologicalTicks`를 모두 0으로 설정한다.
두 setter는 각각 성장·생애 단계와 출생 절대 틱을 다시 계산한다. 0살이 유효한지는 대상 종족의
`race.lifeStageAges` 첫 단계가 0부터 시작하는지도 확인해야 한다. 이미 저장된 폰을 일괄 보정하지 말고,
새 차체를 실제로 생성한 경로에서만 적용하면 기존 서사와 다른 생성 경로의 연령을 보존할 수 있다.

### HAR의 기본 이념 나이 곡선은 인간형 생애 단계를 전제한다

HAR 1.6의 `HarmonyPatches.IdeoCertaintyChangeFactorHelper(Pawn)`는 `ThingDef_AlienRace`에 전용 곡선이
없으면 `Pawn_AgeTracker.LifeStageMinAge(HumanlikeChild)`와 `HumanlikeAdult`를 바로 조회한다.
`LifeStageMinAge`는 대상 종족에 단계가 없을 때 오류를 남기고 0을 반환한다.

네미·큐렌처럼 사람처럼 이념을 가지지만 `AnimalAdult` 단계 하나만 쓰는 동물형 정착민은 이 경로에서
이념 갱신마다 오류가 반복된다. 종족 XML에 인간형 단계를 추가하면 현재 생애 단계와 행동을 바꿀 수 있으므로,
호환 모드에서 확인된 종족만 좁게 가로채 나이 보정 없는 성인 곡선 `(0, 1)`을 반환한다. 원본이나 HAR이
아동·성인 단계를 모두 제공하기 시작하면 호환 패치는 즉시 원본 계산으로 물러나야 한다.

### 종족별 기억 치환은 원본의 강제 단계가 새 Def 범위를 벗어날 수 있다

`PreceptComp_KnowsMemoryThought.Notify_MemberWitnessedAction`은 처형 사건의
`ExecutionThoughtStage`를 원본 ThoughtDef의 마지막 단계까지만 낮춘 뒤 기억에 저장한다. HAR과 RPEF의
`MemoryThoughtHandler.TryGainMemory` Prefix는 이후 종족별 ThoughtDef로 기억을 치환하면서 기존
`CurStageIndex`를 보존한다. 치환 Def의 단계 수가 원본보다 적으면 이 번호가 새 범위를 벗어난다.

실제 사례로 립스캔 처형은 4단계를 요청하고 바닐라 `KnowGuestExecuted`는 0~4의 다섯 단계지만,
AOC의 `KnowGuestExecuted_AOC`는 0~3의 네 단계뿐이다. AOC 폰에게 치환된 기억이 4단계를 유지하면
VEF의 `TryGainMemory` Postfix가 곧바로 `CurStage`를 읽다가 예외를 내고, 이미 저장된 기억은 이후 모든
기분 계산과 Euphoria 간격 처리에서도 같은 예외를 반복한다.

**해법**: 전역 `Thought.CurStage` 계산을 패치하지 않는다. 다른 기억 치환 Prefix가 끝난 뒤 원본
`TryGainMemory`에 들어가기 직전, 그리고 `PostLoadInit`에 저장 기억을 복원한 직후에만
`CurStageIndex < 0 || CurStageIndex >= stages.Count`인 기억을 검사한다. 깨진 경우 가장 가까운 유효
단계로 제한하면 정상 기억은 전혀 바뀌지 않고, 립스캔 단계 4는 AOC의 마지막 대응 단계 3으로 보존된다.

### 메카의 `relations` 는 감독관에 연결돼 있을 때만 존재한다

`PawnComponentsUtility` 가 관계 추적기를 만드는 조건은 둘뿐이다.

```csharp
if (pawn.RaceProps.IsFlesh) { ... pawn.relations = new Pawn_RelationsTracker(pawn); }
if (ModsConfig.BiotechActive && MechanitorUtility.IsPlayerOverseerSubject(pawn)) { ... }
```

즉 감독관에 연결되지 않은 아군 메카는 `relations` 가 **null** 이다.

이것이 위험한 이유는 상호작용 게이트를 열 때다. 바닐라는 Humanlike 게이트 덕분에
상호작용 상대에게 relations 가 반드시 있고, 그래서 모든 `InteractionWorker` 가
`recipient.relations.OpinionOf(...)` 를 **null 검사 없이** 쓴다. 바닐라도 다른 모드도 그렇다.

`CanReceiveRandomInteraction` 을 열어 추적기 없는 메카를 후보로 내보내면
`Pawn_InteractionsTracker.TryInteractRandomly` 가 **모든 InteractionDef 의 가중치를** 계산하면서
그 워커들에서 매 틱 NullReferenceException 이 난다.
모노린 레이스(ASEL)의 `InteractionWorker_Propagation` 에서 실제로 터졌다.
우리 모드가 아니라 남의 모드 스택으로 나오기 때문에 원인을 찾기 어렵다.

**교훈**: 바닐라 게이트를 열 때는 그 게이트가 하류에 무엇을 보장하고 있었는지 확인한다.
Humanlike 게이트는 "사람이다"만 뜻하지 않는다. relations, needs.mood, story 같은
트래커가 전부 있다는 보장이기도 하다. 게이트를 열면 그 보장이 함께 사라진다.

### 메카 관계의 임신 접근 방식은 전역 사랑 관계 판정을 열지 않는다

`LovePartnerRelationUtility.IsLovePartnerRelation`은 바닐라의 연인·약혼자·배우자 Def만 인정한다.
커스텀 메카 연인을 여기에 전역으로 추가하면 관계 탭 아이콘뿐 아니라 이별·질투·바람·무드 코드도
메카를 사랑 상대자로 받게 되고, 그 하류는 양쪽의 humanlike 트래커를 전제로 할 수 있다.

관계 탭의 임신 접근 방식만 필요하면 `SocialCardUtility.RecacheEntryInt`에서 해당 커스텀 관계 행의
`pregnancyApproach` 캐시만 채우고, `DrawPregnancyApproach`도 그 행에서만 전용 판정을 사용한다.
값은 `Pawn_RelationsTracker.GetPregnancyApproachForPartner`와 `SetPregnancyApproach`를 이용하면
바닐라의 대칭 저장 및 Scribe 경로를 그대로 쓸 수 있다. 전역 `IsLovePartnerRelation`이나
`PregnancyUtility.CanEverProduceChild`의 결과는 바꾸지 않는다.

### 침대는 소유권이 아니라 위치와 자세로 판정한다

`Building_Bed.GetCurOccupant(slot)` 과 `RestUtility.CurrentBed` 는 소유자 목록을 보지 않는다.
해당 수면 칸에 서 있는 폰의 자세가 `InBed()` 면 점유자로 인정한다.

그래서 **바닐라 침대 시스템을 뚫지 않고도** 메카를 눕힐 수 있다.
수면 칸으로 보내고 `pawn.jobs.posture` 를 눕는 값으로 유지하면 끝이다.
렌더러도 침대에 누운 모습으로 그린다. ML 충전 침대가 이 방식이다.

바닐라 수면 시스템을 여는 쪽은 위험하다. 메카에는 `needs.rest` 가 아예 없어서
`CanUseBedEver`, `CompAssignableToPawn_Bed`, `JobDriver_LayDown` 을 전부 손봐야 한다.

### 수면 칸은 소유자 목록의 인덱스로 배정된다

`Building_Bed.IsOwner(p, out slot)` 이 `AssignedPawnsForReading.IndexOf(p)` 를 그대로 수면 칸으로 쓴다.
즉 **소유자 목록의 순서가 곧 칸 번호**다.

빈 칸을 찾을 때 지금 누워 있는 폰만 보면 안 된다. 소유자가 일하러 나가 있으면 그 칸이 비어 보인다.
거기에 다른 폰을 눕히면 소유자가 돌아왔을 때 같은 칸에 겹쳐 눕는다.
겹치면 `GetCurOccupant` 가 한 폰만 돌려주므로 다른 폰의 `CurrentBed()` 가 null 이 되고,
그 폰은 침대와 어긋난 각도로 그려진다. 증상이 두 겹으로 나타난다.

빈 칸 판정에는 `CompAssignableToPawn.AssignedPawnsForReading.Count` 만큼을 예약된 것으로 보고 건너뛴다.

### `CurrentBed()` 는 폰이 그 칸에 정확히 서 있어야 침대를 돌려준다

`RestUtility.CurrentBed` 는 마지막에 `GetCurOccupant(j) == p` 인 칸을 찾고,
못 찾으면 침대가 발밑에 있어도 **null 을 반환한다**.

`CurrentBed()` 가 null 이면 렌더러가 침대 정렬을 포기하고 바닥 눕기 각도로 그린다.
"누웠는데 침대와 어긋나 보인다" 는 증상은 대부분 이것이다.

### 비인간형은 침대 안쪽 몸 위치 보정도 받지 못한다

`PawnRenderer.GetBodyPos`의 침대 분기는 `CurrentBed()`가 있어도 `pawn.RaceProps.Humanlike`가 아니면
실행되지 않는다. 사람형은 `BaseHeadOffsetAt(South).z + bodyType.bedOffset + bed_pawnDrawOffset`만큼
침대가 바라보는 방향으로 이동하지만, 메카는 수면 칸 중심에 그대로 남아 큰 그래픽의 머리가 침대 밖으로
튀어나와 보일 수 있다.

메카에 `story`를 임시로 만들거나 전역 렌더 패치를 추가하지 않는다. 전용 침대 잡의
`JobDriver.ForcedBodyOffset`에서 실제로 해당 침대에 누운 동안만 `bed.Rotation.FacingCell` 방향으로
보정한다. 이 값은 `Pawn_DrawTracker.DrawPos`에 합산되므로 본체와 폰에 붙은 충전 모트가 함께 이동하고,
이동 중이거나 일어난 뒤에는 자동으로 0이 된다.

### 충전 상태를 세우면 자세가 무너진다

`PawnUtility.GetPosture` 가 `p.IsCharging()` 이면 자세를 **무조건 Standing 으로** 되돌린다.
`IsCharging()` 은 `needs.energy.currentCharger != null` 이다.

메카를 눕히면서 충전시키려면 `currentCharger` 를 설정하면 안 된다. 세우는 순간 침대에 서 있는 그림이 된다.

### `Graphic_PawnBodySilhouette`는 침대의 폰에게 `story`가 있다고 가정한다

`Mote_MechCharging`을 비롯한 몸 실루엣 모트는 `Graphic_PawnBodySilhouette.DrawWorker`를 쓴다.
이 그래픽은 연결된 폰의 `CurrentBed()`가 null이 아니면 침대 정렬 오프셋을 계산하면서
`pawn.story.bodyType.bedOffset`을 null 검사 없이 읽는다. 바닐라 메카는 침대에 눕지 않으므로 드러나지 않지만,
침대에 누운 메카는 `story`가 없어 매 프레임 `NullReferenceException`이 난다.

`PawnRenderer.BaseHeadOffsetAt`도 안전한 공통 렌더 함수가 아니다. 내부 첫 줄에서 다시
`pawn.story.bodyType.headOffset`을 읽으므로, `bedOffset`만 null-safe로 바꾸고 이 메서드를 남기면 같은
NRE가 한 단계 뒤에서 재발한다. VEF가 이 메서드에 postfix를 붙인 환경에서도 예외는 postfix보다 앞선
바닐라 본문에서 먼저 발생한다.

또한 바닐라 몸 실루엣은 마지막 그리기 직전에 침대의 `bed_showSleeperBody`를 따른다.
`BasicBedBase`는 이 값이 false라서, 충전 침대 전용 그래픽이 해당 조건까지 그대로 복제하면 오류 없이
아무 효과도 그리지 않는다. 이 값은 본체를 침구 아래 숨길지 정하는 정책이다. 충전 에너지 오버레이는
본체와 별개이므로 전용 모트에서 몸체 Mesh를 무조건 그린다.

**해법**: 바닐라 `Graphic_PawnBodySilhouette`를 침대의 메카에 직접 쓰지 않는다. 단순 연출이면
`Graphic_MoteWithAgeSecs` 같은 독립 그래픽으로 교체한다. 원래 몸 실루엣이 꼭 필요하면 전역 Prefix로
다른 모드의 효과까지 막지 말고, 해당 모트 전용 `Graphic_Mote`가 비인간형 몸체 렌더 경로만 소유하게
한다. 메카의 `Pawn.DrawPos`를 몸체 기준점으로 그대로 쓰고 사람용 `bedOffset`과 `BaseHeadOffsetAt`은
둘 다 호출하지 않는다. `bed_showSleeperBody`도 충전 오버레이에는 적용하지 않고, 바닐라의 색·셰이더·
머티리얼 속성은 그대로 유지한다.

### 예약 maxPawns 는 바닐라와 정확히 맞춰야 한다

`ReservationManager` 는 같은 대상의 기존 예약과 `maxPawns` 가 **정확히 같지 않으면 거부**한다.
침대라면 `JobDriver_LayDown` 과 같은 형태(maxPawns = `SleepingSlotsCount`, stackCount 0)를 써야
정착민 예약과 충돌하지 않는다. HaremBed 에서 2 vs 8 불일치로 한 번 겪었다.

### `LayDown`의 침대 유효성 검사는 매 틱 전체 경로를 돈다

`Toils_LayDown.LayDown(..., hasBed: true)`는 `FailOnBedNoLongerUsable`을 붙이고, 이것이 매 틱
`RestUtility.CanUseBedNow` 전체를 다시 실행한다. 그 안에는 이념, 소유권, `CurrentBed`,
`AnyUnoccupiedSleepingSlot` 등이 들어 있다. 침대 관련 Harmony postfix가 칸 스캔이나 관계 판정을
추가했다면 비용이 누워 있는 인원수만큼 반복된다.

하렘 침대처럼 별도 전역 실패 조건으로 소멸·금지·기능 해제를 즉시 잡는 잡은, 나머지 드문 상태 변화만
긴 해시 간격으로 전체 재검증할 수 있다. 현재 HaremBed는 사용자의 성능 우선 결정에 따라 게임 내
6시간(15,000틱)을 쓴다. 점유자 수를 여러 경로에서 쓸 때도 각각 스캔하지 말고 침대별
틱 캐시 하나를 공유한다. HaremBed에서 `CurOccupants`만 캐시했을 때 30%가 20%로만 줄었고,
`AnyUnoccupiedSleepingSlot`의 독립 스캔과 매 틱 `CanUseBedNow`가 남은 원인이었다.

---

## 3. 잡과 씽크트리

### 잡 기버는 잡을 시작하면 안 된다

`ThinkNode_JobGiver.TryGiveJob` 은 잡을 **고르는** 단계에서 불린다.
여기서 `pawn.jobs.StartJob(...)` 을 부르면 `curJob` 이 채워지고,
곧바로 `Pawn_JobTracker` 가 자기가 고른 잡을 `JobCondition.None` 으로 시작하면서
`starting job ... while already having job ...` 경고가 뜬다.

잡 기버는 `Job` 을 **반환만** 해야 한다. 부수 효과가 필요하면 comp tick 이나 GameComponent 로 뺀다.

### 그 경고의 "from JobGiver" 가 비어 있는 것은 단서가 아니다

경고문은 `newJob.jobGiver` 를 찍는데 `StartJob` 은 그 필드에 아무것도 대입하지 않는다.
새로 만든 잡은 항상 비어 있다. 이걸 쫓으면 헛수고다.

### 씽크트리 패치

`PatchOperationInsert` 는 `order` 기본값이 **Prepend** 이고, xpath 가 잡은 **모든 노드**를 순회한다.
같은 클래스가 트리에 여러 번 나오면 한 번의 Operation 으로 전부에 들어간다.

DLC 조건은 `PatchOperationFindMod` 대신 `MayRequire` 를 쓴다.
FindMod 는 모드 **이름**으로 찾는데 Biotech 의 About.xml 에는 `<name>` 이 없다.
`MayRequire="Ludeon.RimWorld.Biotech"` 는 packageId 를 보므로 확실하다.

### `FollowClose`는 멈춘 대상을 계속 기다려 주는 동행 잡이 아니다

`JobDriver_FollowClose`는 추종자가 반경 안에 있고 대상 폰이 현재 이동하지 않으면
`NearDestinationOrNotMoving`에서 즉시 `Succeeded`로 끝난다. 목적지에서 잠깐 멈추는 순간에도 같은
판정이 난다. 따라서 산책처럼 여러 경유지와 멈춤이 있는 연출에 붙이면, 출발 전에 잡이 끝나거나
첫 경유지에서 동행이 해산될 수 있다.

여러 단계 동안 동행을 유지해야 하면 활동 잡의 생존 여부를 직접 확인하는 전용 동행 JobDriver가
소유해야 한다. 일정 간격으로 거리를 보정하되, 대상이 멈췄다는 이유만으로 성공 처리하지 않는다.

### 그룹 활동은 목적지 이동과 실제 참가 판정을 별도로 가져야 한다

동행자에게만 목적지 이동 toil을 주고 주최자의 JobDriver가 곧바로 `Wait`에 들어가면, 동행자는 체스판이나
작업대에 모이지만 주최자는 잡을 받은 자리 또는 문 앞에 남는다. 종료 시 저장된 참가자 목록만 보고 보상을
주면 실제로 만나지 않은 폰도 참여한 것으로 처리된다.

정적 그룹 활동은 주최자도 먼저 목적지로 이동하고, 각 동행자에게 그 폰이 실제로 도달할 수 있는 고유 칸을
배정한 뒤 합류 단계를 따로 둔다. 완료 판정은 저장된 초대 명단이 아니라 같은 지도·근거리·시야 안에서 전용
참가 잡을 여전히 수행하는 폰으로 다시 만든다. 핵심 상대가 이탈하면 활동을 취소하고, 추가 참가자 이탈은
그 참가자만 제외해야 한 사람의 작업 변경이 전체 약속을 취소하지 않는다. 동행 잡의 `expiryInterval`에는
활동 시간뿐 아니라 먼 거리에서 오는 합류 유예도 포함한다.

주최 잡에는 `AddFinishAction`으로 참가 잡 정리를 등록한다. 그래야 허가구역 위반, 경로 실패,
`TryTakeOrderedJob` 예약 행동, 소집처럼 어느 toil에서 끝났는지 알 수 없는 종료도 같은 경계에서 정리된다.
일일 사용 틱과 보상은 완료 toil에서만 기록하고 finish action에서는 절대 갱신하지 않아야, 중단 직후의
재시도가 저장 상태와 실제 UI 모두에서 일치한다.

### `TryTakeOrderedJob`을 자동 행동에 쓰면 `casualInterruptible`을 우회한다

`Pawn_JobTracker.TryTakeOrderedJob`은 호출자가 넘긴 값과 관계없이 시작할 잡의 `playerForced`를 true로
바꾼다. 따라서 자동 충전 comp처럼 이 API로 다른 폰에게 `Wait_Combat`를 발급하면, 그 폰의 현재 JobDef가
`casualInterruptible=false`여도 플레이어 명령처럼 처리되어 약속·의식·동행 잡을 끊을 수 있다.

선택 모드 호환에서는 전역으로 `TryTakeOrderedJob`을 막지 않는다. 문제를 일으키는 자동 잡 Def와 현재
소유 잡을 함께 확인해 좁게 거절하고, 실제 소집·직접 작업 명령은 통과시킨다. 일반 WorkGiver는 `forced=false`
일 때만 활동 중 후보에서 빠지게 하고 `forced=true`인 수동 우선 작업은 허용한다.

### 동행 속도는 `locomotionUrgencySameAs`로 맞출 수 있다

`Pawn_PathFollower.CostToMoveIntoCell`은 현재 JobDriver의 `locomotionUrgencySameAs`가 가리키는 폰이
더 느리면 그 폰의 이동 비용을 사용한다. 두 폰의 `locomotionUrgency`를 같게 두고 빠른 쪽 드라이버가
느린 쪽을 참조하면, 전역 헤디프나 이동속도 패치 없이 해당 잡 안에서만 보폭을 맞출 수 있다.

참조를 서로에게 거는 순환은 만들지 않는다. 여러 동행자가 있으면 원시 `TicksPerMoveCardinal`이 가장
큰 폰 하나를 빠른 쪽의 기준으로 고르고, 경유지마다 참가자 근접 여부를 확인해 이탈 누적을 막는다.

### 식탁의 `InteractionCell`은 식사 좌석이 아니다

테이블 건물의 `InteractionCell`로 이동시키면 폰이 식탁 앞 바닥에 서 있을 뿐이다. 실제 식사 목적지는
`building.isSittable`인 의자/스툴의 빈 점유 칸 중, 인접 칸에 `SurfaceType.Eat` 표면이 있는 자리로
골라야 한다. 해당 칸은 `ReserveSittableOrSpot`으로 예약한 뒤 이동하고,
`Toils_Ingest.FindAdjacentEatSurface`로 바라볼 식탁 칸을 정한다.

---

## 4. Def 와 번역

### `WorkGiverDef.gerund`는 진행 상태가 아니라 우선 작업 메뉴 문구다

바닐라 우클릭 작업 메뉴는 `PrioritizeGeneric`의 첫 자리에 `WorkGiverDef.gerund`를 넣는다. 한국어
번역은 `우선 {1}{0}`으로 대상과 동작 사이에 공백도 조사를 넣을 자리도 없으므로, `gerund`가
`(을)를 착유하기`, `에서 연구 협력 기록 작성하기`처럼 조사와 명령형을 함께 소유해야 한다. 조사 없이
`착유하기`만 쓰면 `비비안착유하기`처럼 붙고, `착유하는 중`, `기록 작성 중`으로 쓰면 실제 작업 전의
명령이 진행형으로 표시된다. 실제 진행 상태는 `JobDef.reportString`이나 제작법의 `jobString`이
맡으므로 그쪽의 `...하는 중` 문구는 유지한다.

### 필수 기술 보철은 시작 헤디프를 대체하지 않는다

`PawnKindDef.techHediffsRequired`와 `startingHediffs`는 서로 독립적으로 적용된다. 진짜 메크링크를
`techHediffsRequired`에 넣은 PawnKind가 일반 지휘관 부모를 흉내 내며 폐쇄형 지휘 임플란트도
`startingHediffs`에 적으면, 생성된 폰의 뇌에 두 장치가 모두 붙는다.

역할이 대체 관계인 보철은 특수 PawnKind에서 불필요한 `startingHediffs`를 명시적으로 빼야 한다. 이미
생성된 저장은 두 Hediff가 실제로 함께 있을 때만 열등한 쪽을 로드 후 제거한다. UI 라벨만 숨기면 시체에서
두 보상을 모두 추출하거나 지휘 판정이 중복되는 실제 상태가 남으므로 해결이 아니다.

### 커스텀 인물 이름 풀은 짧은 이름 기준으로 고갈된다

`PawnBioAndNameGenerator.NameResolvedFrom`은 후보 `NameTriple.UsedThisGame`을 검사한다.
이 검사는 전체 이름만 비교하지 않고 `ConfusinglySimilarTo`를 통해 같은 별칭(`Nick`)도 중복으로 본다.
명시적 별칭이 없는 두 단어 이름은 `NameTriple.Nick`이 성이나 이름 중 하나를 짧은 이름으로 고르므로,
성 8개·이름 8개의 규칙 팩은 64개 조합보다 훨씬 먼저 실질 후보가 고갈된다.

`NameGenerator.GenerateName`은 150회 재시도 뒤에도 새 이름을 찾지 못하면 오류를 남기고 마지막 중복 후보를
그대로 반환한다. 적대 세력처럼 한 번에 많은 폰을 만들고 장기 저장에서 반복 사용하는 문화는 성·이름 풀을
충분히 크게 잡아야 한다. DefInjected는 인덱스 경로이므로 후보를 늘릴 때 기존 항목 사이에 끼우지 말고
목록 뒤에 추가해 번역 인덱스를 보존한다.

### `ThingPlaceMode.Near`는 접근 가능성을 보장하지 않는다

`GenPlace.TryPlaceThing(thing, map.Center, map, ThingPlaceMode.Near)`는 중앙 근처에 놓을 수 있는 칸을 찾을 뿐,
플레이어 폰이 그 칸까지 갈 수 있는지는 검사하지 않는다. 중앙에 봉인된 고대 유적이 있으면 퀘스트 보상이
그 안에 생성될 수 있다.

전리품·퀘스트 보상은 반장, 시체, 회수 작업을 수행한 플레이어 폰처럼 이미 접근 가능한 대상의 위치를
기준점으로 사용한다. 기존 저장을 고칠 때는 `PathEndMode.OnCell`로 실제 도달 가능성을 확인하고,
한 번만 재배치했다는 저장 필드를 남겨 플레이어가 나중에 의도적으로 봉인한 물건을 반복 이동시키지 않는다.

### DefInjected 는 인덱스 경로를 쓴다

퀘스트 번역이 `root.nodes.10.node.nodes.0.text` 같은 형태다.
**`root` 에 노드를 하나만 추가해도 그 뒤의 모든 번역 경로가 밀린다.**
설명 문자열만 고치거나, 노드를 건드릴 때는 번역 경로를 함께 갱신해야 한다.
이 드리프트는 두 번 발생했다.

### RulePackDef 는 목록 통째로 번역된다

`rulesStrings` 는 인덱스별이 아니라 리스트 전체가 하나의 번역 단위다.
바닐라 룰팩에 항목을 패치로 밀어 넣으면 한국어에서는 그 목록이 통째로 덮여 사라진다.

### 네임스페이스가 있는 Def

DefInjected 폴더 이름에 네임스페이스를 포함해야 한다. 예: `VEF.Storyteller.QuestChainDef`.

### comps 를 붙이려면 thingClass 를 확인한다

`ThingWithComps` 가 아니면 comp 가 아예 동작하지 않는다.
`ResourceBase`, `BodyPartBase` 는 둘 다 명시돼 있으니 안전하다.
추상 부모에 comp 를 붙이면 자식 전부가 상속하므로 def 를 여러 개 고칠 필요가 없다.

### 침대를 새로 만들 때 부모는 `BasicBedBase` 여야 한다

`BedWithQualityBase` 를 부모로 쓰면 건설 커서를 드는 순간 게임 UI 가 통째로 사라지고
매 프레임 NullReferenceException 이 쏟아진다.

원인 사슬이다.

1. `BedBase` 가 `placeWorkers` 에 `PlaceWorker_ShowFacilitiesConnections` 를 물려준다.
2. 그 PlaceWorker 는 `def.HasComp(typeof(CompAffectedByFacilities))` 로 분기한다.
3. 없으면 `CompFacility.DrawPlaceMouseAttachmentsToPotentialThingsToLinkTo` 로 간다.
4. 거기 첫 줄이 `myDef.GetCompProperties<CompProperties_Facility>()` 인데 null 이다.
5. 바로 다음 줄 `compProperties.linkableBuildings.Count` 에서 NRE.
6. OnGUI 라 매 프레임 반복된다.

바닐라 침대(Bed, DoubleBed, RoyalBed)가 전부 `BasicBedBase` 를 쓰는 이유가 이것이다.
`BasicBedBase` 에만 `CompProperties_AffectedByFacilities` 가 있어 2번에서 안전한 분기를 탄다.
`BedWithQualityBase` 와 `SansComfortBedBase` 에는 없다.

덤으로 `stuffCategories`(금속/목재/석재)와 안락함도 `BasicBedBase` 계열에서 온다.
잘못된 부모를 쓰면 재료 선택 자체가 뜨지 않는 증상도 같이 나온다.

교훈은 부모 def 를 고를 때 **가장 가까운 추상 부모가 아니라 실제 바닐라 물건이 쓰는 부모**를
보라는 것이다. 이름이 그럴듯한 중간 추상 def 는 필요한 comp 가 빠져 있을 수 있다.

### comp 를 나중에 추가하면 기존 세이브의 그 물건이 매 틱 터진다

이미 지어 둔 건물에 comp 를 새로 붙이면, 그 건물의 저장 데이터에는 해당 comp 의 노드가 없다.
`Scribe_Deep.Look(ref field, ...)` 은 노드를 못 찾으면 **필드를 null 로 덮어쓴다**.
생성자에서 초기화해 두었더라도 로드가 그 값을 지운다.

`CompThingContainer` 가 대표적이다. 생성자가 `innerContainer` 를 만들지만
로드 시 null 이 되고, `CompTick` 첫 줄 `innerContainer.DoTick()` 에서
매 틱 NullReferenceException 이 난다. 게임을 켜자마자 로그가 무한히 쏟아진다.

**대응**
- 새 comp 는 가능하면 기존 물건에 소급되지 않게 새 def 로 낸다.
- 소급이 필요하면 `PostSpawnSetup(respawningAfterLoad)` 에서 null 을 직접 복구한다.
- 그 comp 가 꼭 필요하지 않다면 아예 넣지 않는 편이 안전하다.

**폐기물 컴포넌트는 특히 조심한다.** `CompProperties_WasteProducer` 는 컨테이너를 제공하지 않아
`CompProperties_ThingContainer` 와 반드시 짝으로 붙여야 한다. 한쪽만 붙이면
`WorkGiver_EmptyWasteContainer` 가 `ArgumentNullException(source)` 을 던진다.
ML 충전 침대에서 한쪽만 붙였다가 한 번, 나중에 짝을 채웠다가 위의 세이브 문제로 또 한 번 터졌다.

### 한 책의 독서 효과들은 서로 다른 Scribe 라벨을 소유해야 한다

`CompReadable.PostExposeData` 는 책의 `outcomeDoers`를 같은 XML 부모 아래에서 차례로 저장하고
불러온다. 그런데 바닐라 `ReadingOutcomeDoerGainResearch`와
`BookOutcomeDoerGainSkillExp`는 내부 사전을 둘 다 `"values"`라는 라벨로 저장한다.
두 효과를 한 책에 그대로 조합하면 저장 파일에 `<values>`가 두 번 생기고, 로드할 때 뒤의 기술
효과도 먼저 나온 연구 사전을 읽는다. 그 결과 연구 `defName`을 `SkillDef`로 해석해
`Could not load reference to RimWorld.SkillDef`와 `Null key while loading dictionary`가 함께 나온다.

서로 다른 효과가 같은 부모에서 직렬화되는 구조라면 각 효과가 소유하는 라벨을 먼저 확인한다.
충돌한다면 전역 Harmony 패치로 바닐라 책 전체를 바꾸지 말고, 우리 책의 한 효과만 전용 doer로
교체해 고유 라벨을 쓴다. 기존 저장 호환이 필요하면 먼저 저장된 효과의 순서는 유지하고, 고정 기술
효과처럼 원래 값을 품질에서 재계산할 수 있는 값은 새 노드가 없는 구세이브에서 안전하게 복원한다.

### `Corpse` 를 상속하면 시체 def 를 가정하는 추상 조회를 전부 방어해야 한다

`ThingDef.IsCorpse` 는 `thingClass` 가 `Corpse` 이거나 **그 하위 클래스**면 true 다.
클래스 이름에 Corpse 가 없어도 상속만 하면 걸린다.

그러면 `PawnOrCorpseStatUtility.TryGetPawnOrCorpseStat` 의 이 분기를 탄다.

```csharp
if (thingDef.IsCorpse)
{
    stat = pawnDefStatGetter(thingDef.ingestible.sourceDef);
}
```

자원 아이템 계열 def 에는 `<ingestible>` 이 없으므로 여기서 NullReferenceException 이 난다.
바닐라가 자동 생성하는 시체 def 는 생성기가 `ingestible.sourceDef` 를 채우기 때문에
이 함정은 **손으로 쓴 Corpse 파생 def 에서만** 나타난다.

**언제 터지나**: `FoodRestrictionDatabase` 생성자다. `MakeNewFoodRestriction` 이

```csharp
DefDatabase<ThingDef>.AllDefs.Where(x => x.GetStatValueAbstract(StatDefOf.Nutrition) > 0f)
```

로 **모든 ThingDef** 의 영양가를 계산한다. `StatPart_BodySize` 가 Nutrition 에 붙어 있어
def 하나만 잘못돼도 **새 게임과 불러오기마다** 예외가 뜬다.
스택이 남의 모드 최적화 트랜스파일러를 함께 찍어서 원인이 밖에 있는 것처럼 보인다.

**소비처마다 태도가 다르다.** `.IsCorpse` 를 읽는 바닐라 36곳을 확인한 결과
`BillUtility`, `Widgets`, `SpecialThingFilterWorker_CorpsesLarge` 는 스스로
`ingestible?.sourceDef` 를 널 검사한다. 그래서 "엔진이 허용하는 상태"로 착각하기 쉽다.

**하지만 지원되는 상태는 아니다.** 아래 표의 `ThingDef.ConfigErrors` 가 로드마다 먼저 터지므로
그 def 는 애초에 검사를 통과하지 못한다. 일부 소비처가 널을 견딘다는 것과
엔진이 그 형태를 지원한다는 것은 다르다. 결론은 하나다. **채워야 한다.**

**미방어 지점은 세 곳이다.**

| 지점 | 조건 | 하모니로 막히나 |
|---|---|---|
| `ThingDef.ConfigErrors` | 항상 | **아니오** |
| `PawnOrCorpseStatUtility.TryGetPawnOrCorpseStat` | 항상 | 예 |
| `FoodRestrictionDatabase.CreateIdeologyFoodRestrictions` | Ideology 활성 시 | 예 |

**첫 번째는 하모니로 막을 수 없다.** `DefDatabase.ErrorCheckAllDefs` 는
`PlayDataLoader.DoPlayLoad` 안에서 돌고, 그것은 `StaticConstructorOnStartup` 보다 **먼저**다.
패치가 걸리기 전에 이미 실행되므로 **def 단계에서 해결하는 것 외에 방법이 없다.**

이것이 이 함정의 핵심이다. 런타임 패치로 증상을 쫓으면 로드 시점 지점은 영원히 남는다.

**`<ingestible>` 을 채우는 것이 정답이다.** 단 빈 노드로는 안 된다.
`IngestibleProperties.ConfigErrors` 가 `GetStatValueAbstract(Nutrition)` 을 다시 부르므로
`sourceDef` 가 null 이면 `x => x.race.baseBodySize` 안에서 똑같이 터진다.
최소 형태는 이렇다.

```xml
<ingestible>
  <foodType>Corpse</foodType>                    <!-- Meat 비트를 넣지 않는다 -->
  <preferability>NeverForNutrition</preferability><!-- 영양가 0 이면 이 값이어야 한다 -->
  <sourceDef>실제로 존재하는 종족 def</sourceDef>
</ingestible>
```

`foodType` 에 `Meat` 를 넣지 않으면 `GetMeatSourceCategory` 가 sourceDef 를 보기 전에
`NotMeat` 으로 빠지므로, sourceDef 로 무엇을 쓰든 식인 판정에 끼지 않는다.

**한 곳만 막으면 오류 위치가 옮겨질 뿐이다.** 두 번째는 `!UnacceptableCarnivore(def)` 가
유일한 통로이므로 거기서 막는다. 그 메서드의 소비처는 둘뿐이고
나머지 하나(`SpecialThingFilterWorker_Vegetarian.CanEverMatch`)는 실제 판정에서
ingestible 을 요구하므로 눈에 보이는 영향이 없다.

**`ThingDef.IsCorpse` 를 통째로 false 로 만드는 것은 답이 아니다.**
`ThingSetMakerUtility`(무작위 전리품 후보)와 `DamageWorker`(폭발 피해 계수)가 함께 바뀐다.

### `Tradeability.Sellable` 은 상인이 못 판다

```csharp
TraderCanSell => tradeability == Buyable || All
PlayerCanSell => tradeability == Sellable || All
```

`Sellable` 은 "플레이어가 팔 수만 있다"는 뜻이다.
상점에 뜨게 하려면 `All` 로 바꿔야 한다. tradeTags 만 붙이면 영영 안 뜬다.

`ExoticMisc` 는 변방 정착지, 변방 상단, 외래품 궤도 상선, 제국 상인이 모두 취급한다.
특정 상인만 기다리게 하고 싶지 않을 때 좋은 선택지다.

### `GenStep_ScatterThings.count` 는 총 개수다

스택 수가 아니다. `CountDividedIntoStacks` 로 나뉜다.
`nearMapCenter` 를 안 붙이면 맵 구석에 떨어져 플레이어가 못 찾는다.
전초 기지는 `map.Center` 근처에 생성되므로 보통 이 옵션이 필요하다.
놓인 물건은 `SetForbidden(true)` 상태가 된다.

### 커스텀 전초기지는 자동 임무 설명에서 `Outpost`로 정규화해야 한다

`SitePartWorker_Outpost`를 쓴다고 해서 `[allSitePartsDescriptions]`가 자동으로
전초기지 문장을 고르는 것은 아니다. `QuestGen_Sites.GenerateSite`는 워커의 실제 타입이 아니라
`Notify_GeneratedByQuestGen`이 넣은 `sitePart` 상수, 즉 `SitePartDef.defName`으로
`Util_GenerateSite.singleSitePartRules`를 고른다.

커스텀 defName은 `sitePart==Outpost`에 맞지 않아 최후 규칙 `root->[label]`로 떨어진다.
한국어에서는 결과가 `사이트 이름...`처럼 보여 적의 종류와 예상 인원도 사라진다.

**대응**
- 커스텀 전초기지용 `SitePartWorker_Outpost` 파생형을 하나 두고, base 호출 뒤
  `outExtraDescriptionConstants["sitePart"] = "Outpost"`로 정규화한다.
- 그러면 바닐라가 계산한 `enemiesCount`와 `enemiesLabel`을 그대로 유지하면서
  `적 종류 n명이 지키고 있는 전초기지` 번역 규칙을 재사용한다.
- 개별 퀘스트마다 같은 설명 문장을 복사하지 않는다.

### `GenStep_Power`는 발전기 배치를 보장하지 않는다

1.6 `GenStep_Power.Generate`는 실행 당시 지도에 있는 전력 사용자만 검사한다.
따라서 단말기·조명 같은 건물을 나중 단계에서 생성하면 전력망 대상에서 빠진다.
전력 생성기는 각 사용자에서 반경 8칸 안의 지붕 없는 빈 자리에 태양광 발전기를
놓으려 하며, 적합한 자리가 없으면 배터리만 남거나 전력원 없이 종료할 수 있다.
고정형 거점에서는 모든 설비와 회수품 배치 뒤 전력 단계를 실행하고, 전력원을
검사해 실패한 경우에만 빈 야외 공간에 발전기를 보충한 뒤 바닐라 전선 연결을
재실행해야 한다. 이때 이미 발전기가 있는 전력망에는 중복 생성하지 않는다.

### 메카노이드 소생 RecipeDef만으로 커스텀 Bill을 고를 수 없다

`BillUtility.MakeNewBill`은 `RecipeDef.mechResurrection`이 true면 무조건
`new Bill_ResurrectMech(recipe, precept)`를 만든다. `RecipeDef`에는 임의의 billClass를 지정하는
필드가 없다. 오리지널 시체처럼 빌 단위 재료 제한이 필요하면 해당 레시피의 ModExtension을 확인하는
`MakeNewBill` 패치에서 파생 Bill을 반환해야 한다. 일반 소생 레시피는 그대로 통과시킨다.

`Building_MechGestator.Notify_FormingCompleted`의 순서는 `activeBill.CreateProducts()` 다음
`innerContainer.ClearAndDestroyContents()`다. 소생 레시피는 먼저 시체 안의 동일 Pawn을 살리고 나서
시체 컨테이너를 파괴한다. 시체 파괴를 영구 소실 신호로 쓸 때는 `InnerPawn.Dead`를 다시 검사해야
정상 소생 직후의 시체 정리를 소실로 오인하지 않는다.

`Corpse.Destroy`는 `InnerPawn`을 로컬에 보관한 뒤 내부 컨테이너를 비우고, 장비·인벤토리·건강의
시체 파괴 통지를 처리한다. 파괴된 폰을 계속 저장해야 한다면 postfix에서 죽은 폰을
`WorldPawns.PassToWorld(..., KeepForever)`로 먼저 보존해야 한다. 폭발 중 같은 셀에 대체 아이템을
즉시 생성하면 현재 피해 열거에 다시 잡힐 수 있으므로 다음 `WorldComponentTick`에 배치한다. 복구할
때는 월드 폰에서 제거한 뒤 새 컨테이너에 넣어 참조 소유자를 하나로 유지한다.

### 완성된 배양 폰은 반출 작업 전에 이미 전역 폰 검색에 잡힌다

`Bill_Mech.BillTick`이 마지막 배양 주기를 끝내면 먼저 `FormingState.Formed`로 바꾸고
`Building_MechGestator.Notify_FormingCompleted()`를 호출한다. 이 메서드는 완성 폰을 생성해 배양기
`innerContainer`에 넣는다. 이후 메카나이터가 수행하는 마지막 300틱 `DoBill`이 폰을 꺼내고 빌을
초기화한다.

따라서 고유 개체 중복 검사에서 `PawnsFinder.All_AliveOrDead`만 보면, 배양기 안의 완성 폰을 이미
보유한 개체로 세어 바로 그 폰을 꺼낼 현재 빌까지 차단할 수 있다. 새 빌과 `Gathering` 단계에는
중복 제한을 적용하되, 해당 작업대의 `ActiveBill`이며 상태가 `Preparing`, `Forming`, `Formed`인
`Bill_Autonomous`는 이미 확정된 생산 실행으로 보고 끝까지 허용한다. 단순히 모든 `currentBill`을
허용하면 대기열의 두 번째 고유 개체 빌까지 열리므로 활성 빌 소유권도 함께 확인한다.

### 자율 작업대 재료 검색은 내부 컨테이너를 후보에 포함해야 한다

`Bill_Autonomous.AppendCurrentIngredientCount`가 표시하는 `투입량 / 필요량`의 첫 값은
`Building_WorkTableAutonomous.innerContainer.TotalStackCountOfDef`다. 바닐라
`WorkGiver_DoBill.TryFindBestIngredientsHelper`는 자율 작업대의 `innerContainer`에 이미 들어간
물건을 후보에 먼저 넣고 재료 충족 여부를 검사한다. 따라서 운반 작업이 끊겨도 이미 투입한 양을
다시 가져오지 않는다.

Bill Ingredient Source (Storage) 1.4.2 (`Lk.billingredientsource`)는 저장소 출처를 선택했을 때
`TryFindBestBillIngredients`를 Prefix로 대체하지만, 저장소 물건만 후보에 넣고 자율 작업대의
`innerContainer`를 누락한다. 배양 재료 운반이 중단되어 재검색되면 이미 들어간 양을 보지 못해 전체
요구량을 다시 운반할 수 있다. 저장소 출처를 미선택 상태로 두어 바닐라 반경 검색을 사용하면 우회된다.
호환 패치를 만들 때는 외부 DLL을 수정하지 않고, 자율 작업대에서 내부 컨테이너를 후보에 합치는 좁은
어댑터만 둔다. MA의 `BillIngredientSourceCompatibility`는 해당 모드의 최종 바닐라 선택기 호출
직전에만 이 목록을 보충하며, 선택 저장소의 범위·거리·예약 판정은 바꾸지 않는다.

### 다인 사랑나누기는 원래 Lovin 한 쌍을 교체하지 않는다

바닐라 `JobDriver_Lovin`은 첫 폰이 시작될 때 상대에게 두 번째 `JobDefOf.Lovin` 잡을 직접 시작한다.
이 두 잡이 `GotSomeLovin`, 재사용 대기시간, 임신과 심령 유대를 소유한다. 커스텀 그룹 잡으로 전부
갈아끼우면 다른 연애 모드가 `JobDefOf.Lovin`을 보고 붙인 동작까지 사라진다.

안전한 시작 경계는 `Pawn_JobTracker.StartJob`에서 두 번째 Lovin 잡이 시작된 직후다. 새 잡의 A가
첫 폰이고 첫 폰의 현재 Lovin 잡 A가 새 잡 소유자인지 상호 확인하면 최초 JobGiver 호출과 구분된다.
원래 한 쌍은 그대로 두고 추가 참가자만 동기화 잡에 넣으며, 참가 보상은 첫 `GotSomeLovin` 발생 때
한 번만 지급한다.

### 운반할 물건의 `Despawned` 실패 조건은 집기 전 toil에만 붙인다

`Toils_Haul.StartCarryThing`은 물건을 폰의 운반 컨테이너로 옮기고 같은 물건으로 잡 대상을
갱신한다. 이때 물건은 정상적으로 지도에서 디스폰된다. JobDriver 전체에
`FailOnDespawnedNullOrForbidden(targetIndex)`를 붙이면 물건을 성공적으로 집은 직후부터 그 잡이
자기 실패 조건을 만족해 조용히 종료된다.

운반 대상의 디스폰·금지 검사는 `GotoThing(...).FailOnDespawnedNullOrForbidden(...)`처럼 집으러
가는 toil에만 붙인다. 집은 뒤에는 운반 컨테이너의 `CarriedThing`이 null·파괴되었는지를 검사한다.
고정된 상대나 좌석처럼 끝까지 지도에 남아야 하는 대상만 JobDriver 전체에서 디스폰을 감시한다.

### 외부 종족 PawnKind를 다른 세력 편제에 빌리면 제노타입 출처도 바뀐다

`PawnGenerator.XenotypesAvailableFor`는 `PawnKindDef`만 보지 않고 생성 요청의 `FactionDef`도 함께
사용한다. 종족 모드의 전투 PawnKind를 유니카 같은 다른 세력 `PawnGroupMaker`에 그대로 넣으면,
그 종족의 원래 설정 대신 대상 세력의 인간 제노타입 분포가 적용될 수 있다.

외부 전투종을 빌릴 때는 원본 `FactionDef`를 PawnKind별로 기억하고, 실제 생성 요청이 대상 세력이며
그 PawnKind가 빌려온 종류일 때만 원본 세력·PawnKind 조합의 분포를 복사한다. 전역 제노타입 판정을
바꾸거나 외부 모드 Def를 수정하지 않는다. 여러 종족 모드의 수에 따라 편입 비율이 불어나지 않게
외부 종족 전체 상한을 먼저 고정하고, 그 안에서 종족별 몫을 나눈다. 사용 가능한 최저 병종부터
전투력이 매우 높은 종족은 그 몫을 감쇠해야, 고급 장비 종족 하나가 선택 가중치를 독점하지 않는다.
평균 가중치만으로는 연속 추첨을 막지 못하므로, 고전투력 외부 용병의 편제당 상한은
`PawnGroupMakerUtility.PawnGenOptionValid`에서 대상 세력·빌려온 PawnKind 조합에만 적용한다.

### 폰 장비 생성 시점에는 아직 맵과 스폰 위치가 없다

`PawnWeaponGenerator.TryGenerateWeaponFor`는 폰이 맵에 배치되기 전에
`Pawn_EquipmentTracker.AddEquipment`를 호출한다. 이 경로를 패치한 코드가 `pawn.Map`,
`pawn.DrawPos`, 전투 문구나 모트를 곧바로 사용하면 폰 한 명의 생성뿐 아니라 이를 감싼
`PawnGroupMakerUtility.GeneratePawns` 전체가 예외로 중단될 수 있다. 현장에는 별도 경로로
보장한 대장 한 명만 남고, 퀘스트 설명의 예상 호위 인원과 실제 맵이 크게 어긋나는 형태로 보인다.

장비·의복 이동 자체가 생성 중에도 필요한 동작이면 그 기능을 차단하지 않는다. 화면 효과만
`pawn.Spawned && pawn.Map != null`일 때 허용한다. 선택 모드 호환 패치는 타입과 정확한 메서드
시그니처를 런타임에 확인하고, 대상 모드가 없을 때는 아무 일도 하지 않아야 한다.

### 강하 포드 생성 성공은 폰의 지도 도착이 아니다

`PawnsArrivalModeWorker_EdgeDropGroups.Arrive`는 폰을 즉시 지도에 Spawn하지 않는다.
`DropPodUtility.DropThingsNear`에 넘겨 강하 포드의 `ThingOwner` 안으로 옮기며, 포드가 착지하고
열린 뒤에야 폰의 `Spawned`가 true가 된다. 바닐라 습격은 이 비동기 구간과 무관한 습격 편지를
즉시 보내지만, 실제 등장과 맞물린 퀘스트 대사·세력 관계·승리 판정은 같은 방식으로 처리하면
병력이 보이기 전에 발생한다.

강하 자체의 성공과 서사 단계의 시작을 분리한다. 강하 대상 폰 참조와 중간 단계를 저장하고,
필수 폰이 `Spawned && pawn.Map == targetMap`이 된 뒤에만 관계 전환, 편지, 전투 종료 유예를
시작한다. 중간 enum 단계는 기존 세이브의 정수값을 보존하도록 enum 끝에 추가한다.

강하 직후 해당 웨이브를 식별해야 한다면 `map.mapPawns.AllPawnsSpawned`의 전후 차집합을 쓰지
않는다. 포드 안의 폰까지 포함하도록 `ThingOwnerUtility.GetAllThingsRecursively`로 지도와 지도 자식
보관함을 함께 훑어야 한다. 사건 실행은 성공했는데 새 `Spawned` 폰이 0명이라는 이유로 실패·재시도를
예약하면, 포드가 열리기도 전에 같은 습격을 일정 간격으로 무한 재발주하게 된다. 추적한 폰의 생존
판정도 `pawn.Spawned`만 보지 말고 `MapHeld` 또는 `ThingOwnerUtility.GetRootMap`으로 포드 안에서
여전히 목표 지도에 있는지 확인한다.

### `MapPawns.AllPawnsSpawned`는 지도 Thing 전수 검색이 아니다

`MapPawns.AllPawnsSpawned`는 이름과 달리 지도에 Spawn된 Pawn Thing을 매번 다시 찾지 않는다.
내부의 `pawnsSpawned` 등록 목록을 그대로 반환한다. `MapPawns.RegisterPawn`은 스폰 당시
`pawn.mindState.Active == false`면 등록 자체를 건너뛰므로, 외부 생성·비활성화·생포 경로가 얽힌 폰은
지도에 실제로 있고 `pawn.Spawned == true`여도 `AllPawnsSpawned`와
`PrisonersOfColonySpawned` 양쪽에서 모두 빠질 수 있다.

실제 지도 위 Pawn의 존재가 기준인 복구성 UI나 진단 경로에서는
`map.listerThings.ThingsInGroup(ThingRequestGroup.Pawn)`을 훑고 `thing is Pawn`, `pawn.Spawned`,
`pawn.Map == map`을 다시 확인한다. 전투·틱 로직의 빈번한 전수 검색에는 이 우회를 남용하지 말고,
가능하면 폰 생성·상태 전환 시 `map.mapPawns.UpdateRegistryForPawn(pawn)`으로 등록 생명주기를 고친다.

---

### 하부구조 위 같은 지형을 다시 깔아도 원래 지면은 별도 층이다

`TerrainGrid.SetFoundation`은 `topGrid`를 바꾸지 않는다. 따라서 자연 `Soil` 위에
`Substructure`를 지은 뒤 다시 `Soil`을 시공할 때, `TopTerrainAt`으로 읽은 이전 지형과 새 지형의
Def가 둘 다 `Soil`이어도 의미는 다르다. 이전 것은 철거 뒤 돌려줘야 할 자연 지면이고 새 것은
새로 시공한 층이다. 두 Def가 같다는 이유로 이전 지형 보존을 생략하거나 `Sand`로 대체하지 않는다.

하부구조 위의 비-layerable 지형을 별도 시공층처럼 다룰 때는 시공 직전 `topGrid`를
`underGrid`에 보존한다. 그러면 `RemoveTopLayer`가 먼저 원래 지면을 `topGrid`로 되돌리고
`underGrid`를 비우며, 이후 `RemoveFoundation`은 하부구조만 지워 원래 지면을 그대로 노출한다.
원래 지형을 정말 얻지 못한 예외 경로의 대체값은 `Sand` 고정보다
`MapGeneratorDef.defaultUnderGridTerrain`을 우선한다.

### 중력선 출항은 `underGrid`를 원지도에 남긴다

`GravshipUtility.GenerateGravship`은 함선 지형을 복사한 뒤 각 유효 하부구조 칸에
`TerrainGrid.RemoveGravshipTerrainUnsafe`를 호출한다. 이 메서드는 `underGrid ?? topGrid`를
원지도의 바닥으로 남긴다. 따라서 하부구조 위 지형을 다시 시공할 때 직전 시공층을 `underGrid`에
넣으면, 출항 순간 그 지형이 함선 모양 자국으로 남는다.

GG처럼 비-layerable 지형을 시공층으로 쓰는 경우에는 새 지형을 깔기 전 기존 `underGrid`가 있으면
그 값을 계속 보존해야 한다. 궤도 지도에서 과거 저장에 이미 GG 토양/물이 under로 들어갔다면,
출항 직전에 주변 `topGrid`의 비-GG 지형을 찾아 원래 우주·소행성 바닥으로 복구한다. 행성의 자연
토양은 GG 토양과 같은 Def일 수 있으므로 이 구세이브 교정은 궤도 지도에만 적용한다.

### 메카 작업 종류는 Pawn이 아니라 종족 ThingDef에 저장된다

메카가 수행할 수 있는 작업은 개별 Pawn 상태가 아니라 `ThingDef.race.mechEnabledWorkTypes`에 있고,
기본 우선순위도 `ThingDef.race.mechWorkTypePriorities`에 있다. 런타임에 이 목록을 바꾸면 같은 종족 Def를
쓰는 모든 기체에 적용된다. 특정 오리지널 한 기체만 작업을 되돌리는 용도로는 쓸 수 없다.

기본형에서 결전형으로 바뀔 때 기존 역할을 보존하려면 결전형 작업을 고정 목록으로 덮어쓰지 않는다.
Def 로드 뒤 기본형 목록에서 빠진 항목만 결전형에 합치고, 결전형이 새로 얻은 작업은 그대로 둔다.
작업 탭·도감이 첫 기체 스폰보다 먼저 열릴 수 있으므로 이 합치기는 Pawn 스폰 조정보다 Def 초기화
시점에 한 번 수행하는 편이 안전하다. 원본 기본 우선순위가 따로 있는 작업만 그 우선순위도 복사한다.

### 외부 모드의 고유 슬롯 불리언만으로 지급 완료를 판정하지 않는다

SortieLion의 `SortieGameComponent.uniqueAvailableByDefName`은 다음 추첨 가능 여부이지, 해당 Pawn이
실제로 지도에 도착했다는 영수증이 아니다. 포드 생성·후처리 중 예외가 났던 과거 저장에서는 Pawn과
추적 ID가 모두 없는데도 값만 `false`로 남을 수 있다. 이 값을 지급 완료로 해석하면 이후 확정 파견이
영구히 건너뛰어진다.

확정 지급을 덧붙이는 모드는 실제 배치가 확인된 뒤 자기 소유의 저장 명단을 기록한다. 구버전 저장을
이관할 때도 슬롯 불리언이나 도감 발견 목록을 사용하지 않고, 실제 살아 있거나 사망 상태로 남은 Pawn만
완료로 옮긴다. 착륙 실패가 순서 중간 한 기체에만 생길 수 있으므로 뒤 기체가 존재한다고 앞 기체까지
받았다고 역추론하지 않는다. 미지급으로 확인된 닫힌 슬롯은 다음 확정 파견 직전에만 되연다.

### 깨진 Tale은 제작 완료와 난수 상태를 함께 끊을 수 있다

`TaleTextGenerator.GenerateTextFromTale`은 시작하자마자 `Rand.PushState()`를 호출하지만,
이후 이야기 규칙 열거와 문법 해석을 `try/finally`로 감싸지 않고 마지막에만 `Rand.PopState()`를 호출한다.
저장에서 `Tale_SinglePawn.pawnData`나 `Tale_DoublePawn.firstPawnData`가 복원되지 않은 기록이 선택되면
`SpecialTextGenerationRules`에서 널 참조가 나고 `PopState`까지 도달하지 못한다.

이 예외가 `CompQuality.SetQuality` → `CompArt.InitializeArt` 경로에서 나면 재료와 미완성품은 이미
소비됐지만 완성품을 바닥이나 저장소에 넘기기 전이라 제작품이 사라진다. 품질이 붙는 건설물도 같은
예술명 생성 경로를 타면 완성 처리가 중단될 수 있다. 직후의 `Random state stack is not empty` 경고는
원인이 아니라 `Root.Update`가 남은 난수 상태를 발견해 정리하면서 내는 후속 경고다.

보호할 때 완성품 생성 전체나 품질 계산을 삼키지 않는다. 원본이 `PushState`를 호출하기 전에 Tale의
텍스트 규칙을 별도 열거하고, 자료 손상으로 널 참조가 나는 기록만 같은 시드와 추가 규칙을 사용한
taleless 생성으로 보낸다. 그러면 정상 Tale은 원래 경로를 그대로 타고, 깨진 기록만 바닐라 무기록
작품 이름·설명으로 대체되며 원본의 `PushState`/`PopState` 쌍도 정상적으로 닫힌다.

### 실제 한 칸 이동 비용과 경로 탐색 비용은 별도다

`Pawn_PathFollower.CostToMoveIntoCell`은 이미 선택된 다음 칸으로 이동할 때 걸리는 시간을 계산한다.
여기를 사후 패치해 늪·강·건물 비용을 없애도, `PathFinder`는 앞서 `PathGridJob`이 만든 비용 격자로
경로를 선택하므로 원래 비용을 피해 우회할 수 있다. VEF의 `HediffComp_Floating`이 이 경우다.

폰별로 경로 선택까지 바꾸려면 `PathGridJob.pathGridDirect`에 별도 비용 격자를 제공한다. 이때
`PathFinder.MapGridRequest`의 캐시 키도 일반 폰과 분리해야 한다. 같은 키를 쓰면 한 틱에 예약된
일반 폰과 특수 폰이 먼저 만들어진 격자를 공유해 서로의 경로 규칙이 섞인다. `PathRequest`의
`IPathGridCustomizer`를 안정적인 표식 겸 캐시 키로 사용할 수 있으며, 원래 customizer가 있으면
그 offset grid를 전달하는 래퍼로 보존한다.

1.6의 경로 탐색은 비동기 작업이다. 지도 변경 알림에서 `NativeArray`를 즉시 고치지 말고 관리형 dirty
목록만 기록한 뒤, 다음 `ParameterizeGridJob`에서 이전 작업이 정리된 시점에 갱신한다. 허가 구역,
avoid grid, 화재·지속 위험, 진영 비용과 문·충돌 비용은 `pathGridDirect`와 별도 입력이므로, 이동 비용만
없앨 목적이라면 이 입력들을 그대로 둔다.

### Hediff 표시 여부와 능력치 적용 여부는 별도다

건강 탭은 `Hediff.Visible`이 `false`인 상태를 목록에서 제외하지만, `StatWorker`는 폰의
`hediffSet.hediffs` 전체를 순회하며 현재 단계의 `statOffsets`와 `statFactors`를 읽고
`Visible`을 확인하지 않는다. 따라서 장기 보상이나 회선 Hediff를 삭제하거나 하나의 거대한
효과 Hediff로 합치지 않고, 원본 효과를 그대로 둔 채 목록 표시만 요약 기록으로 접을 수 있다.

요약 기록이 없는 폰의 원본 Hediff까지 숨기면 정보가 통째로 사라질 수 있다. 표시 패치는 해당
폰에 대응하는 요약 기록 Hediff가 실제로 붙어 있을 때만 원본 줄을 숨기고, 부상·재사용 대기시간·
긴급 정지처럼 즉시 알아야 하는 일시 상태는 요약 대상에 넣지 않는다.

### `LordJob_DefendBase`의 세 번째 인수는 반경이 아니라 공격 전환 지연이다

1.6의 생성자 `LordJob_DefendBase(Faction, IntVec3, int, bool)`에서 세 번째 `int`는
`delayBeforeAssault`다. 기본값 `25000`은 10시간 뒤 `LordToil_AssaultColony`로 넘어가게 하는
틱 수이며, 200~300으로 줄이면 수비 반경이 좁아지는 것이 아니라 거의 즉시 거점을 버리고 돌격한다.

실제 `DefendBase` DutyDef은 적 획득 25칸, 표적 유지 30칸, 평상시 배회 12칸과 기본 욕구 행동
16칸을 별도로 사용한다. 넓거나 구획이 나뉜 기지를 하나의 `baseCenter`로만 방어시키면 병력이 중앙에
모이므로, 구조화 거점은 하나의 Lord를 유지한 채 여러 `PawnDuty` 초점을 나눠 주는 LordToil이 적합하다.
그래야 명명된 장교를 기존 Lord에 추가하는 임무 로직과 전면 공격 전환 조건을 보존할 수 있다.

## 5. 텍스처

- 2x2 침대 규격은 **256x256**. 생성은 512 로 하고 줄이는 편이 결과가 낫다.
- `Graphic_Multi` 의 4방향은 **한 장을 회전한 것**이다. 실제 배포 모드 텍스처를
  픽셀 비교해 확인했다. `_north` = `_south` 180도, `_east` = `_south` 반시계 90도, 차이 0픽셀.
  `_west` 가 없으면 엔진이 east 를 뒤집어 대체한다.
- 회전을 전제로 그린다면 **방향성 있는 그림자를 넣으면 안 된다**. 돌리면 광원이 따라 돈다.
- 재료 색은 **곱연산**이라 어둡게만 만든다. 마스크 흰색 영역의 베이스가 거의 흰색이어야
  목재나 강철이 제대로 읽힌다. 중간 회색이면 전부 탁하게 나온다.
- 마스크는 베이스에서 영역을 따서 만든다. 생성 모델에 맡기면 픽셀이 안 맞는다.
- 색이 같아 구분이 안 되는 부품은 **두께로 가른다**. 원판 침식으로 핵을 만들고
  핵이 남은 연결 요소만 복원하면(형태학적 재구성) 얇은 장식만 걸러진다.
- ThingDef에 전용 `uiIconPath`가 없으면 `GenUI.IconDrawScale`은 `uiIconScale`에
  `graphicData.drawSize / ThingDef.Size`를 다시 곱한다. 따라서 지도 그림만 키우려고
  `drawSize`를 올리면 목록 아이콘도 함께 커져 작은 행에서 잘릴 수 있다. 지도와 UI 크기를
  분리하려면 전용 `uiIconPath`를 쓰거나 `uiIconScale`을 역수로 보정한다.

---

## 6. 도구와 환경

- `ilspycmd` 경로: `/c/Users/pc/.dotnet/tools/ilspycmd`.
  `-p -o <dir> <dll>` 로 프로젝트 전체를 풀 수 있다. 워크샵 모드 분석에 그대로 쓴다.
- **PowerShell 5.1 은 BOM 없는 UTF-8 을 CP949 로 읽는다.**
  한국어 주석이 다음 줄을 삼켜 코드가 조용히 사라질 수 있다.
  `build-deploy.ps1` 의 `.md` 차단 필터가 이렇게 죽어 있었다. 스크립트에는 BOM 을 넣는다.
- 같은 사고가 C# 에서도 났다. 줄바꿈이 사라져 `// 주석 ... faction: mech.Faction,` 이 되면서
  인자가 통째로 주석 처리됐다. 신생아가 세력 없이 태어나 입양 대상이 됐다.
  줄이 비정상적으로 긴 주석을 보면 의심한다.

---

## 7. 확인 습관

- Harmony 패치를 만들었으면 **등록됐는지 확인한다.** ML 의 사회 상호작용 패치 4개가
  작성만 되고 등록되지 않아 한 번도 적용된 적이 없었다. `PatchAll` 을 쓰는지,
  특성이 붙어 있는지, 수동 등록부에 있는지 셋 중 하나는 반드시 맞아야 한다.
- 패치 대상 시그니처는 디컴파일로 대조한다. 이름만 맞고 오버로드가 다른 경우가 있다.
- 창작마당에 올린 버전과 로컬 빌드가 다를 수 있다.
  사용자 제보를 해석하기 전에 **공개판 어셈블리를 디컴파일해 실제 동작을 확인한다.**
  성격 자동 부여 건에서 이걸 안 해서 원인을 한 번 잘못 짚었다.
- Def 를 늘렸으면 짝이 맞는지 스크립트로 교차 대조한다.
  성격 7종 중 4종에 hediff 가 없어 "성격이 없는 기체"로 보인 일이 있다.
## 하렘 침대 물리 슬롯

- A many-owner bed cannot map physical sleeping slots with `pawn.thingIDNumber % SleepingSlotsCount`. Pawn IDs are stable, but several owners can share the same remainder and all pile onto one side.
- Use the pawn's index in `Building_Bed.OwnersForReading`, normalized by the physical slot count. This distributes the first two owners across the two visible sides and only begins intentional stacking with the third owner. Keep pawn ID only as a short fallback while assignment lists are being updated.

## 크레딧 엔딩과 재개 지점

- RimWorld 1.6의 `GameVictoryUtility.ShowCredits(string, SongDef, bool, float)`는 사용자 정의 크레딧과
  엔딩 음악을 받아 크레딧 화면을 열 수 있다. 세 번째 인수를 `true`로 주면 종료 뒤 메인 메뉴로 돌아간다.
- 엔딩 직전 재개 지점은 `Current.Game.autosaver.DoAutosave()`로 남길 수 있다. 완료 상태를 저장하기 전에
  호출해 마지막 확인 장면 상태를 저장하면, 크레딧 뒤 자동 저장을 불러와 마지막 장면부터 다시 선택할 수 있다.

## 예외 목록형 영구 적대와 퀘스트 우호도 보상

- `FactionDef.permanentEnemyToEveryoneExcept`는 `Faction.GetInitialGoodwill`과
  `Faction.CanChangeGoodwillFor`에서 정상적으로 영구 적대를 만든다. 따라서 상대 악역 세력 하나만 예외로
  두면 플레이어와는 화해 불가, 악역끼리는 임시 동맹인 관계를 만들 수 있다.
- 그러나 `Faction.CanEverGiveGoodwillRewards`와 `QuestGen_Rewards.GiveRewards`의 사전 필터는
  `permanentEnemy`만 보고 예외 목록을 확인하지 않는다. 이 상태에서는 실제 우호도 변경은 실패하면서도
  퀘스트 보상 선택지에 우호도가 생성될 수 있다. 예외 목록형 영구 적대 세력은 보상 생성 진입점에서
  `allowGoodwill=false`로 제한하고, 공용 보상 생성용 속성도 해당 세력에 한해서 false로 보정한다.
## `CompHackable.defence` is saved per instance

RimWorld 1.6 `CompHackable.PostSpawnSetup` copies `CompProperties_Hackable.defence`
into the comp only when the parent is first spawned. `PostExposeData` then saves and
loads that instance field as `defence`. Lowering only the XML value therefore affects
newly spawned hackables but not ones already present in a save.

For a save-safe reduction, migrate the existing comp after `base.ExposeData()` during
`PostLoadInit`. Preserve raw progress as `ProgressPercent * defence` before changing
the instance value. If the preserved progress already meets the new threshold, call
`Hack(0f, null, true)` so the normal completion signals and `IHackable.OnHacked`
behavior run without a duplicate player-facing message. Do not mutate the private
progress field or mark the object hacked by reflection.

## VEF quest chains do not periodically rediscover missed successors

VEF 1.6 `GameComponent_QuestChains.QuestCompleted` calls `TryScheduleQuests()`
once when a quest ends, and `LoadedGame` / `StartedNewGame` call it once during
initialization. Its regular `GameComponentTick` only tries entries already in
`futureQuests`; it does not search for newly eligible quests.

If an additional mod gate rejects the successor during that one completion
callback, no `FutureQuestInfo` is saved and the chain can remain stuck until the
next load. A recovery loop must be bounded and scoped to the owning chain rather
than calling VEF's global `TryScheduleQuests()` for every mod. Re-run the owning
chain's `TryScheduleQuest` candidates at a modest interval, while preserving the
framework's prerequisite checks and normal arrival delay.

## 해킹 단말기는 본체뿐 아니라 상호작용 칸도 배치 검사해야 한다

Core `AncientTerminalBase`는 `hasInteractionCell=true`이고 회전에 따라
`interactionCellOffset`을 적용한다. `JobDriver_Hack`은 이 칸으로 이동하지만,
`CompHackable`의 메뉴 사전 검사는 `PathEndMode.Touch`라서 메뉴/작업의 접근 판정이
서로 다를 수 있다. GenStep에서 단말 본체만 `Standable`인지 검사하면 전면 칸이
벽이나 다른 건물에 막힌 채 생성될 수 있다. 회전을 포함해 작업 칸을 확인하고,
지도 생성 이후 추가 GenStep이 막을 수 있으므로 완성된 지도에서도 검사해야 한다.

## 2026-09-26: 확률형 개체별 사망 보상은 `ThingComp.GetAdditionalLeavings`가 안전한 지점

- `Pawn.Kill`은 시체를 놓은 뒤, 아직 원래 Pawn과 Comp가 남아 있을 때
  `GenLeaving.DoLeavingsFor(..., DestroyMode.KillFinalize)`를 호출한다.
- `GenLeaving`은 Def의 `killedLeavingsPlayerHostile`을 모은 뒤
  `ThingWithComps.GetAdditionalLeavings(mode)`를 같은 보상 목록에 합친다. 따라서 전용
  `ThingComp.GetAdditionalLeavings`를 사용하면 바닐라 보스 칩처럼 시체 주변 배치·금지 상태·
  `KilledLeavingsLeft` 퀘스트 신호를 그대로 따른다.
- 이 구간은 `Rand.PushState(diedThing.thingIDNumber)` 안에서 실행되므로 확률 판정은 개체 ID에
  대해 결정적이다. 부활 후 재처치까지 명시적으로 한 번만 허용하려면 Comp에 판정 완료 bool을
  Scribe하고, 실제 `KillFinalize`에서 판정하기 전에 true로 바꿔야 한다.
- `ThingWithComps.Kill`의 `ThingComp.Notify_Killed`는 기본 Kill이 모두 끝난 다음 호출된다.
  단순 보상 생성에는 별도 Harmony 패치보다 `GetAdditionalLeavings`가 좁고 호환성이 좋다.

## 2026-10-17: 1.7 메카 이름 복구 조건의 평가 순서

- 현재 1.7 `BackCompatibilityConverter_Universal.PostExposeData`는 메카 이름 복구 블록에서
  `Faction.OfPlayer`를 읽은 다음 `Scribe.mode == PostLoadInit`를 검사한다. SRM 컴포넌트가
  월드 준비 전 메카 Pawn을 deep-load하면 앞의 세력 조회에서 예외가 날 수 있다.
- 이름 생성 자체는 이미 PostLoadInit 전용이다. 해당 블록 앞에 같은 단계 검사를 먼저
  추가하면 기존 변환 처리는 유지하면서 조기 세력 조회만 피할 수 있다. 변환 함수 전체나
  Pawn.ExposeData를 건너뛰면 안 된다.
- 현재 엔진 IL 715개에 가드 3개만 추가, 기존 명령 보존 확인. 실제 helper와 Harmony를
  이용한 80개 모델 검사는 통과했으나, 사용자 저장의 실제 재로드는 아직 미확인이다.
  구현·재현·범위: `archive/port-cleanup-20261017/REVIEW.md`.

## 2026-10-18: 1.7 강제 재생 음악은 전투 전환·fade를 우회한다

- `MusicManagerPlay.ForcePlaySong`은 `songWasForced=true`로 설정한다. MusicUpdate는 강제 곡이면
  매 프레임 state를 Normal, fadeoutFactor를1로 되돌리므로 StartFadeout만 호출해도 fade가 유지되지 않는다.
  일반 DangerMusicMode 전환도 `!songWasForced`인 곡에만 적용된다.
- 소유권이 확인된 특정 모드 곡을 반환할 때만 해당 강제 플래그를 해제하고 StartFadeout을 호출한다.
  현재 곡/음악 소유자가 바뀌면 건드리지 않는다. private API는 타입·서명을 확인하고 좁게 바인딩한다.
- Giver 차 음악에서2초 fade+ScheduleNewSong을 사용. 실제 엔진 메타데이터/JIT 및 fixture 검사는 통과했으나
  실제 시청각 확인은 별도다. `archive/giver-tea-music-20261018/REVIEW.md` 참고.

## 2026-10-19: 유효 하부구조·시공 완료·수역 초기화 순서

- 코어의 AllConnectedSubstructure는 단순 연결 목록이다. 파란 유효 영역은 footprint와 지지 한도를 적용한
  ValidSubstructure이며 SectionLayer_GravshipMask도 그 목록을 사용한다. 판정에는 NoRegen getter를 사용해
  불필요한 렌더 레이어 재생성을 피할 수 있다. 두 목록 모두 산지붕 검사는 없으므로 별도 조건이 필요하다.
- Frame.CompleteConstruction은 직접 SetTerrain을 호출한다. PlaceWorker만 바꾸면 예약 이후 코어 단절이나
  지붕 변경을 막지 못한다. 배치/작업 가능/완공 직전이 같은 정책을 써야 한다.
- WaterBodyTracker는 새1칸 수역에 Initialize를 호출한 다음 cells.Add(root)를 한다. 따라서 물고기 상한의
  선내 판정에서 무조건 cells.Count==Size를 요구하면 최초 초기화만 놓친다. size1/count0은 root로 검사하고,
  그 외 불완전한 목록은 거부해야 자연 수역 전체를 잘못 강화하지 않는다.
- `archive/gg-connected-garden-20261019/REVIEW.md`: 실제 엔진 디컴파일/JIT 및239개 모델 검사 근거.

## 2026-10-22: 지붕 Scribe 콜백과 첫 강제 음악 재생

- RoofGrid.ExposeData는 LoadingVars에서 각 칸을 SetRoof로 복원한다. SetRoof postfix에서
  map.GetComponent나 map의 grid 상태를 완성된 것으로 가정하면 Scribe_Deep 도중 실패할 수 있다.
  ReBuild는 CompGlassWall.PostSpawnSetup에서 초기 BuildCellsCache를 이미 호출한다. 해당 모드의
  지붕콜백만 LoadingVars 중 생략하고 native후처리를 재사용하면 새틱/새캐시소유자를 만들 필요가 없다.
- MusicManagerPlay.PlaySong은 audioSource가 이미 있다고 가정한다. 첫 MusicUpdate가
  InitializeMusicManager를 거쳐 소스를 만든다. 시작브리핑처럼 초기 프레임에 강제재생하려면
  기존 MusicUpdate 경로를 거친 뒤 요청하고, cosmetic 실패가 이야기에 전파되지 않게 경계를 둔다.
- 1.6 참조로 song.clip를 직접 읽으면 옛 UnityEngine.AudioModule 참조가 새DLL에 추가된다.
  현재1.7에는 해당옛어셈블리가 없어 실제JIT가 실패할 수 있다. 런타임 SongDef 필드를 object로
  검사하면 그하드참조없이 빈클립을 거를 수 있다. 정적 멤버 감사뿐 아니라 실제JIT도 확인해야 한다.
- 실제Harmony콜백/2027모델/JIT7 근거와 인게임 미확인 경계: archive/ma-load-boundaries-20261022/REVIEW.md.

## 2026-10-22: 첫 전원 재연결보다 늦은 native 조명 초기화

- 현재1.7 Map.FinalizeInit은 PowerNetManager.UpdatePowerNetsAndConnections_First 뒤에
  Thing.PostMapInit을 순회한다. CompGlower.PostMapInit → RefreshGlower → UpdateLit이 초기 조명을 재계산한다.
- 전원 Comp의 PowerOn setter는 CompGlower.ReceiveCompSignal → UpdateLit(parent.Map)을 동기 호출한다.
  다른 모드가 첫 재연결 중 임시로 전원을 끄면 지도/기기 상태가 덜 준비된 시점에 이 호출이 올 수 있다.
- RN 선택 Logical Floors 보완은 지도초기화+해당 재연결 스코프의 조명 호출만 native후처리로 미룬다.
  native후처리 순서가 바뀌면 적용을 거부한다. PowerOn setter나 재연결 자체/일반 조명/예외 전체를 생략하면 안 된다.
- 실제엔진 null-map 전환재현/래퍼3개/JIT8 및 fixture8406 검사 통과. 실제저장 원인null/기기와 시각결과는 미확인.
  근거: archive/rn-floor-lighting-20261022/REVIEW.md.

## 2026-10-22: 원본을 대체하는 prefix는 다른 모드의 선행 scope를 우회할 수 있다

- Pumpkin Flight는 SpawnBuildingAsPossible의로드처리를자체prefix에서수행하고false를반환한다.
  DDLF의bool/out-state prefix보다먼저실행하면층0에서위층가구를검사하고, 뒤의statefulprefix도건너뛸수있다.
  실제진단213상층배치중14환급에서모두저장층1/2·조회층0, 직접환급호출자가Pumpkin임을확인했다.
- 충돌시원본native메서드앞에만패치를더붙이는것보다실제대체prefix를감싸그의존모드의canonical진입정책을
  재사용하면바뀐순서에도그정책안에서판정시킬수있다. DDLF계단보류false도전파해야환급을다시하지않는다.
- reflection Invoke의out값은예외시copy-back에의존하지말것. optional실제scope타입으로설치때닫은typeddelegate는
  canonical에서scope를획득한뒤throw해도호출자변수에남아정리할수있다. 원래예외를cleanup실패로덮지않는다.
- 근거/747모델/실제bridgeJIT/인게임대기: archive/rn-pumpkin-floor-loading-20261022/REVIEW.md.

### 1.7에서 지도 위 물건을 `TryStartCarry(Thing)`로 바로 넣으면 소유권 이전이 안 된다

1.7.4985의 `Pawn_CarryTracker`를 디컴파일하고 실제 QA에서 확인했다. 인자1개 오버로드는
`innerContainer.TryAdd(item)`만 호출한다. 아직 Spawn된 아이템은 `Map` 소유 컨테이너에 남아 있으므로
`already in another container` 경고와 함께 집기가 실패한다. 수량 오버로드
`TryStartCarry(item, count, reserve)`는 먼저 `item.SplitOff(count)`로 실제 지도 소유권을 분리한다.
지도 위 물건을 직접 집는 도구/어댑터는 이 경로를 쓰거나 정식 운반 잡의 Toils_Haul을 사용한다.
원본 코어를 새로 만들어 우회하면 같은 물건을 추적하는 퀘스트 참조가 깨지므로 금지한다.

### MA의 Harmony 속성만으로는 패치가 등록되지 않는다 (2026-10-26)

MA는 `MaidnoidAdventuresBootstrap`에서 기능별 `TryInstall`을 호출하며 `PatchAll`을 쓰지 않는다.
따라서 `[HarmonyPatch]` 클래스만 추가하면 해당 기능은 실행되지 않는다. 실제1.7 후반 QA에서
원본 셰퍼디가 정상 배양·반출되고 감독 관계도 생겼지만 `gestatedShepherdi`가 null인 채로 남아
원본 복구·최종 해금이 이어지지 않았다. 해당 배양 완료 패치를 기존 부트스트랩에 명시적으로
등록하자 원본 등록·세 가지 해금·6장 완료·귀환 크레딧·완료 상태 저장 복원이 실제 통과했다.
다른 클래스까지 일괄 PatchAll로 바꾸지 말고 기존 기능별 예외 격리/누락 타깃 가드를 유지한다.
