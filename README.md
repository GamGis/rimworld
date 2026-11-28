# GamGi의 RimWorld 모드 개발 작업본

직접 제작하는 모드 **16종**의 현재 소스와 게임 콘텐츠를 모은 저장소입니다. 창작마당 공개 모드, 개발 중 프로젝트, 로컬 진단 도구를 구분해 두었습니다. 정리 기준일은 **2026-11-28**입니다.

아이디어와 기획은 직접 정리하고, 구현은 AI 도구에 맡겼습니다.

창작마당에 공개된 프로젝트만 보고 싶다면 [RimworldMods](https://github.com/GamGis/RimworldMods)를 이용해 주세요.

| 모드 | 상태 | 설명 |
|---|---|---|
| [Cozy Companions](CozyCompanions/) | [창작마당 공개](https://steamcommunity.com/sharedfiles/filedetails/?id=3729712337) | 개성 있는 마스코트 친구들과 고유 무드 오라·함께 지내는 시너지를 추가합니다. |
| [GG Load Diagnostics (로컬 진단·보정)](GGLoadDiagnostics/) | 로컬 진단용 | 개인 환경의 로딩 오류를 진단하고 호환 문제를 보정하는 로컬 도구입니다. |
| [Giver: Farewell n Reunion](GiverFarewellnReunion/) | 개발 중·미공개 | 기버의 유품과 부활·재회를 연결하는 Giver용 애드온입니다. |
| [Gravship Garden](GravshipGarden/) | [창작마당 공개](https://steamcommunity.com/sharedfiles/filedetails/?id=3761101347) | 중력부양선의 유효 하부구조 안에 토양·물을 조성하고 특수나무로 우주 정원을 꾸밉니다. |
| [하드코딩 번역 사전 (Hardcoded Translator)](HardcodedTranslator/) | 개발 중·미공개 | 다른 모드의 DLL에 직접 쓰인 UI 문구를 언어별 XML 사전으로 번역합니다. |
| [Harem Bed](HaremBed/) | 개발 중·미공개 | 다인용 침대에 첫 소유자의 연인들을 실제 소유자로 배정하는 침대 확장입니다. |
| [Maidnoid Adventures](MaidnoidAdventures/) | 개발 중·미공개 | 실버솔 메이드노이드의 이야기·관계·성장과 일반/시나리오 모드를 확장하는 개발 중 프로젝트입니다. |
| [Maidnoid Codex](MaidnoidCodex/) | [창작마당 공개](https://steamcommunity.com/sharedfiles/filedetails/?id=3782691364) | 설치된 실버솔 메이드노이드의 연구·배양·작업·대역폭 정보를 모아 보는 독립 도감입니다. |
| [Maidnoid Works](MaidnoidWorks/) | 개발 중·미공개 | 독자 기체와 제작사·부서, 고유 능력과 영입 임무를 추가하는 개발 중 프로젝트입니다. |
| [Mapwide Psychic Fields](MapwidePsychicArtifacts/) | 개발 중·미공개 | 정신 파동 장치와 정신 조화 장치의 효과 범위를 지도 전체로 확장합니다. |
| [Mechanoid Milk](MechanoidMilk/) | [창작마당 공개](https://steamcommunity.com/sharedfiles/filedetails/?id=3722129693) | 지원되는 메카노이드에게 기체별 효과를 가진 우유와 착유 시스템을 추가합니다. |
| [Mechanoid Baby](MechBaby/) | [창작마당 공개](https://steamcommunity.com/sharedfiles/filedetails/?id=3729711992) | 메카노이드의 인공 자궁·임신·출산과 가족 관계를 다루는 프레임워크입니다. |
| [Mechanoid Lovers](MechLovers/) | [창작마당 공개](https://steamcommunity.com/sharedfiles/filedetails/?id=3761101124) | 메카노이드와의 연애·결혼·성격·사회 관계를 확장합니다. |
| [Mechanoid Skill Growth](MechSkillGrowth/) | 개발 중·미공개 | 작업 메카노이드의 기술별 경험치·레벨 성장과 프로토콜 개조를 추가합니다. |
| [RimNeighbors](MoreRaces/) | 개발 중·미공개 | 여러 종족과 제노타입이 함께 사는 정착지의 교류·동료 손질·생활 설비를 확장합니다. |
| [Special Production Adjuster](ProductionAdjuster/) | [창작마당 공개](https://steamcommunity.com/sharedfiles/filedetails/?id=3761101455) | 각별한 동물과 인간형 종족의 생산량을 조절합니다. |

## 폴더 구성

각 모드 폴더는 `Source/`의 C# 프로젝트와 `About/`, `1.6/`, `1.7/`, `Textures/`, `Sounds/` 등 해당 모드의 콘텐츠를 함께 보관합니다. `LoadFolders.xml`과 각 모드의 `About/About.xml`에서 지원 버전과 선행 모드를 확인할 수 있습니다. `catalog.json`에는 동일한 목록과 창작마당 링크를 담았습니다.

`MAdocuments/`는 MA 설정·시나리오·창작마당 원고, `RIMWORLD_NOTES.md`는 엔진 조사 메모, `WORK_QUEUE.md`는 작업 계획, `archive/CHANGES.log`는 구현 이력입니다. `tools/`에는 개발 확인용 소스와 스크립트를 모았습니다. 개인 환경의 QA 설정·로그·세이브는 포함하지 않습니다.

## 이용과 빌드

일반 플레이에는 창작마당 배포본을 권장합니다. 개발 중·미공개 항목은 완성본이나 안정판으로 안내하지 않습니다. 저장소의 최신 작업 상태와 마지막 창작마당 업로드 사이에는 차이가 있을 수 있습니다.

C# 소스는 각 `Source/*.csproj`에서 빌드합니다. RimWorld 및 선택 모드의 참조 경로는 프로젝트와 `build-deploy.ps1`을 자신의 환경에 맞춰 확인해 주세요. 배포 스크립트는 로컬 게임 경로를 사용하며 게임 실행 중에는 복사를 건너뜁니다. 빌드만 하려면 `./build-deploy.ps1 모드폴더명 -NoDeploy`를 사용합니다.

Maidnoid Codex와 Maidnoid Adventures는 함께 사용하지 않습니다. MA는 자체 도감을 포함합니다. Maidnoid Works는 별도의 프로젝트입니다.

## 수록 범위와 권리

직접 제작한 프로젝트의 현재 파일을 수록합니다. 타인 모드의 개인용 포팅·재구성본, 원본 게임·외부 모드 참조 DLL, 계정 설정·인증 정보, 세이브·로그, 빌드 중간 파일, 대용량 그림 실험 원본과 과거 압축 배포 묶음은 제외했습니다. 실제 모드에서 사용하는 그림·소리와 자체 DLL은 포함합니다.

각 모드의 원작자 표기·크레딧·개별 라이선스를 유지합니다. 저장소 차원의 새 라이선스를 일괄 부여하지 않습니다.
