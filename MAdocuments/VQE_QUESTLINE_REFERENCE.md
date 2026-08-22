# VQE 퀘스트라인 구조 조사

상태: `REFERENCE`
조사일: 2026-07-25
목적: Caravan Adventures의 구형 플래그 체인 대신 Maidnoid Adventures에 적용할 현대적 퀘스트라인 골격을 고른다.

## 1. 조사 대상

| 워크샵 ID | 모드 | 패키지 ID | 체인 특징 |
|---|---|---|---|
| `3497226454` | Vanilla Quests Expanded - Deadlife | `vanillaquestsexpanded.deadlife` | 반복 임무와 고유 등장인물 |
| `3411401573` | Vanilla Quests Expanded - The Generator | `vanillaquestsexpanded.generator` | 선형 본편 뒤 반복 가능한 3개 후속 지점 |
| `3461526070` | Vanilla Quests Expanded - Cryptoforge | `vanillaquestsexpanded.cryptoforge` | 1장 뒤 2·3장 분기, 둘 다 성공해야 4장 개방 |
| `3618306875` | Vanilla Quests Expanded - Ancients | `vanillaquestsexpanded.ancients` | 긴 선행 체인, 단계별 지연, 일부 반복 임무 |

네 모드 모두 `OskarPotocki.VanillaFactionsExpanded.Core`를 필수 의존성으로 두고, 1.6에서는 `VEF.dll`의 `VEF.Storyteller` 퀘스트 체인을 사용한다. 따라서 이것은 Odyssey DLC 자체의 전용 퀘스트라인 API가 아니라, Vanilla Expanded Framework가 퀘스트 탭 위에 제공하는 체인 관리 계층이다.

## 2. 공통 구조

### 2.1 `QuestChainDef`

체인 하나는 `VEF.Storyteller.QuestChainDef`으로 선언한다.

- 체인 이름, 설명, 아이콘을 퀘스트 탭의 각 소속 퀘스트에 표시한다. VEF 1.6의 일반 플레이 UI는 장 전체를 그린 별도 타임라인이 아니라, 체인 아이콘과 설명 툴팁을 붙이는 방식이다.
- 필요하면 `workerClass`로 설명문이나 고유 데이터를 동적으로 바꾼다.
- `uniqueCharacters`에 `PawnKindDef`을 등록하면 체인 전용 인물을 한 번 생성하고 저장한다.

Deadlife는 `uniqueCharacters`를 이용해 장마다 같은 장군을 다시 등장시킨다. Generator는 `QuestChainWorker` 파생형으로 발명가 이름을 체인 설명에 주입한다.

### 2.2 `QuestChainExtension`

각 `QuestScriptDef`에는 `VEF.Storyteller.QuestChainExtension`을 붙인다.

주요 필드는 다음과 같다.

- `questChainDef`: 소속 체인
- `conditionSucceedQuests`: 모두 성공해야 하는 선행 퀘스트
- `conditionFailQuests`: 실패를 선행 조건으로 쓰는 분기
- `ticksSinceSucceed`, `ticksSinceFail`: 다음 장까지의 지연
- `isRepeatable`, `mtbDaysRepeat`: 반복 임무
- `grantAgainOnFailure`, `daysUntilGrantAgainOnFailure`: 실패 후 재제안
- `grantAgainOnSuccess`, `daysUntilGrantAgainOnSuccess`: 성공한 임무의 재발행
- `conditionMinDaysSinceStart`: 첫 발행 시점
- `requiredResearch`: 연구 게이트

Cryptoforge의 4장은 `Chapter1 -> (Chapter2 + Chapter3) -> Chapter4` 구조다. 마지막 장의 `conditionSucceedQuests`에 2장과 3장을 함께 넣어 분기 합류를 별도 상태 머신 없이 표현한다.

### 2.3 저장과 발행

VEF의 `GameComponent_QuestChains`가 다음 상태를 저장한다.

- 생성된 체인 퀘스트와 성공·실패 결과
- 미래에 발행할 퀘스트와 발행 틱
- 체인별 고유 인물

조건 재평가는 새 게임·로드·퀘스트 종료 시 이루어진다. 미래 퀘스트 목록은 60틱마다 확인하지만, 모든 폰이나 모든 월드 오브젝트를 매 틱 순회하지는 않는다. 퀘스트 생성·종료 Harmony 패치가 체인 기록을 한 곳으로 모은다.

### 2.4 콘텐츠 구현

VEF가 대신해 주는 것은 체인의 발행과 이력 관리다. 실제 현장 콘텐츠는 여전히 각 모드가 구현한다.

- `QuestNode_Root_*`: 슬레이트 구성, 세력과 타일 선정, 사이트 생성
- `QuestPart_*`: 현장 목표, 성공·실패 신호, 사이트 수명
- `SitePartDef`, `GenStep_*`: 전용 맵과 구조물

즉 퀘스트 체인과 전투·맵 생성은 분리되어 있다. MA에서도 이 경계를 유지해야 한다.

## 3. 모드별로 차용할 점

### Deadlife

- 같은 인물이 여러 장에 등장해야 할 때 `uniqueCharacters`와 체인 상태로 신원을 보존한다.
- 본편과 반복 소탕 임무를 같은 체인에 넣되 `isRepeatable`과 첫 발행 일수를 분리한다.

MA 적용: 셰퍼디 복구본이나 두 적대 세력의 대표 인물이 장을 넘겨 다시 등장한다면 유효하다. 다만 메이드노이드 본체는 이미 원본 모드의 저장·복구 규칙이 있으므로 VEF가 새 Pawn을 생성하게 하지 않고, MA 어댑터가 원본 개체를 연결해야 한다.

### The Generator

- 초반 4장은 선형으로 진행하고, 본편 완료 뒤 세 종류의 반복 사이트를 각자 다른 주기로 연다.
- `QuestChainWorker`는 체인 설명에 저장된 고유 이름을 넣는 표현 계층으로만 쓴다.

MA 적용: 0~5장 본편 뒤 아주르 유발기 소탕, 특수 파견 임무 같은 후속 작전을 별도 반복 채널로 여는 데 적합하다.

### Cryptoforge

- 하나의 장을 마친 뒤 두 퀘스트를 병렬 개방하고, 두 성공 결과를 마지막 장에서 다시 합친다.
- 실패 시 재제안 여부와 간격을 장마다 다르게 둔다.

MA 적용: 유니카 재건 선단과 신 셴롱 상회를 각각 추적한 뒤, 두 세력의 내분이 폭발하는 최종장으로 합류시키는 구조에 가장 잘 맞는다.

### Ancients

- 장 사이의 짧은 준비 시간, 긴 첫 등장 지연, 반복 가능한 연구 시설을 섞는다.
- 실패 후 재시도 가능한 장과 한 번만 열리는 장을 구분한다.

MA 적용: 본편을 몰아치지 않고 준비 시간을 주며, 실패가 곧 캠페인 영구 중단이 되지 않게 하는 기준으로 쓴다.

## 4. MA 적용안

### 4.1 권장 결론

시나리오 모드는 Caravan Adventures의 문자열 `storyFlags`를 복제하지 않고 **VEF QuestChainDef 방식으로 전환하는 편이 낫다.**

이유는 다음과 같다.

1. 선형·분기·합류·재제안 규칙이 XML에 드러나 기획과 구현을 함께 검토하기 쉽다.
2. 퀘스트 성공·실패 이력과 미래 발행 시간을 이미 저장한다.
3. 퀘스트 탭에서 각 장이 같은 체인임을 아이콘과 설명 툴팁으로 확인할 수 있다.
4. 장별 `QuestScriptDef`과 현장 코드를 독립적으로 만들 수 있어 Claude와 Codex의 동시 작업 경계가 선명하다.

대신 VEF를 Maidnoid Adventures의 **필수 의존성**으로 추가해야 한다. 시나리오가 이 모드의 핵심 기능인 만큼, VEF가 있을 때와 없을 때 서로 다른 두 캠페인 엔진을 유지하는 방식은 채택하지 않는다. 선택적 의존으로 만들면 발행·저장·UI 경로가 이중화되어 기술부채가 더 커진다.

이 의존성 추가는 실제 구현 착수 전에 `About.xml`, 로드 순서, 스팀 설명에 함께 공지한다.

### 4.2 상태 소유권

VEF와 MA가 같은 값을 중복 저장하지 않는다.

- **VEF 소유**: 어떤 퀘스트가 생성·성공·실패했는지, 다음 퀘스트 발행 시점, 체인 UI
- **`MaidnoidCampaignWorldComponent` 소유**: 일반/시나리오 모드, 장급 인격 해금, 원본 자동 합류 보류, 특수 메이드 획득 상태
- **기존 MA 컴포넌트 소유**: 코어, 연구 기록, 프로토콜 단계, 아주르 소탕 완료 상태

퀘스트 성공 시 전용 `QuestPart_MaidnoidCampaignMilestone`이 VEF의 정상적인 퀘스트 종료 신호를 따르면서 MA에 필요한 해금만 한 번 전달한다.

### 4.3 시나리오 모드 게이트

VEF는 체인에 등록된 첫 퀘스트를 새 게임이나 로드 때 자동으로 예약한다. 따라서 MA 퀘스트에는 별도 `MaidnoidScenarioQuestExtension`을 붙이고, VEF의 `TryScheduleQuest` 진입점에 좁은 Harmony Prefix를 둔다.

- MA 시나리오 저장이면 정상 진행
- 일반 모드나 기존 저장이면 MA 체인 퀘스트만 발행 거부
- 다른 VQE 체인에는 관여하지 않음
- VEF 타입·메서드가 예상과 다르면 MA 시나리오 시작을 막고 일반 모드는 계속 실행

이 패치는 퀘스트 보상을 바꾸는 해킹이 아니라, MA 전용 체인의 시작 자격만 판정한다.

### 4.4 권장 체인 모양

```text
0장 1~5편. 비비안 접촉과 초심자 과정
  -> 1장 1~4편. 내기의 패자 / 솔티 / 첫 현지 전선 / 전선 단결
  -> 2장 1편. 개척 항로 / 아주르
  -> 4장 1편. 유니카 재건 선단 추적
  -> 4장 2편. 신 셴롱 상회 추적
  -> 5장 1편. 두 유산의 파국

P. 중력구동기 항로 탐지 / 마리나·팬텀 (본선과 병렬)
```

4장 1편과 2편은 Cryptoforge처럼 병렬 개방하고, 둘 다 성공해야 5장을 연다. 최종장에서 두 세력은 붕괴 현장에서 회수한 셰퍼디 원본 코어와 몰락 기업의 유산을 놓고 서로 배신한다. 내분은 전황과 목표를 바꾸는 서사 장치일 뿐, 플레이어가 가만히 있어도 무료로 승리하거나 보상을 받게 만들지는 않는다.

## 5. 구현 전 확인 항목

- VEF 1.6의 실제 패키지 ID는 `OskarPotocki.VanillaFactionsExpanded.Core`다.
- `QuestChainExtension`의 선행 조건은 `conditionSucceedQuests`이며, 여러 항목은 AND로 평가된다.
- 실패 재제안은 `grantAgainOnFailure`와 일수 범위를 장마다 명시한다.
- MA 본편 퀘스트는 `isRepeatable=false`로 두고, 반복 콘텐츠만 별도 Def로 분리한다.
- 메이드노이드 본체나 원본 애드온 개체를 VEF `uniqueCharacters`로 새로 생성하지 않는다.
- 시나리오 모드 선택은 새 게임 시작 전에 확정되므로, 첫 체인 스케줄링 전에 저장 모드가 준비되어야 한다.
