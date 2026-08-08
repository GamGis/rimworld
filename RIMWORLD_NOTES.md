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

---

## 2. 메카노이드에 사람 기능 붙이기

메카는 humanlike 가 아니라서 바닐라 곳곳에서 막힌다. 관문 위치를 미리 알아 두면 좋다.

| 기능 | 막는 곳 | 비고 |
|---|---|---|
| 침대 | `RestUtility.CanUseBedEver` 맨 첫 줄 `IsMechanoid` | 다음 줄 `Humanlike != bed_humanlike` 에서 또 걸림 |
| 잡담 | `SocialInteractionUtility.CanInitiate/CanReceiveRandomInteraction` | 받는 쪽만 열면 대부분 동작 |
| 말 걸기 | `Pawn_InteractionsTracker` 자체가 없음 | `AddComponentsForSpawn` 이 `RaceProps.IsFlesh` 일 때만 생성 |
| 수유 | `ChildcareUtility.CanFeed` 의 `Humanlike` | 산모 쪽 검사는 **여기 한 곳뿐** |
| 젖 충전 | `HediffComp_Lactating.TryCharge` 가 `needs.food` 없으면 무동작 | 메카는 food need 가 없다 |
| 침대 누운 각도 | `PawnRenderer.BodyAngle` 의 `pawn.RaceProps.Humanlike` | 안 열면 침대와 어긋나 가로로 눕는다 |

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

### 충전 상태를 세우면 자세가 무너진다

`PawnUtility.GetPosture` 가 `p.IsCharging()` 이면 자세를 **무조건 Standing 으로** 되돌린다.
`IsCharging()` 은 `needs.energy.currentCharger != null` 이다.

메카를 눕히면서 충전시키려면 `currentCharger` 를 설정하면 안 된다. 세우는 순간 침대에 서 있는 그림이 된다.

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

---

## 4. Def 와 번역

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

---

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
