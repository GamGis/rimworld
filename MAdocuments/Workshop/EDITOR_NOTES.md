# 한국어 창작마당 설명 검토 메모

2026-11-27. 사용자가 제공한 참고 페이지의 기능별 소개·설치·호환성·FAQ 구성과 제작 후기 원문을 바탕으로 작성한 초안이다. 창작마당에는 게시하지 않았다.

## 파일

- KO_DESCRIPTION.md: 읽고 수정할 한국어 본문.
- KO_STEAM_BBCODE.txt: 같은 내용의 Steam 붙여넣기용. 제작 후기만 spoiler 태그로 가렸다.
- build-steam-copy.cjs: 설명문과 토론 공략 2편을 Markdown에서 BBCode로 재생성.
- COPY_CHECK.json: 태그 짝·링크·길이·미변환 표기 검사.
- KO_GUIDE_PROGRESS.md / KO_GUIDE_CIPHER.md: 토론용 진행 안내·암호 해독 공략. 각각 `_STEAM.txt`가 붙여넣기용이며, 검토 근거는 GUIDE_EDITOR_NOTES.md에 기록했다.

Steam의 spoiler는 글을 가리는 표시다. 높이까지 줄이는 접기 기능으로 안내하지 않는다. 후기가 더 길어지면 별도 토론 글에 전문을 두고 본문 하단에서 연결할 수 있으나, 이번에는 외부 게시나 토론 생성은 하지 않았다.

## 현재 파일에서 확인한 사실

| 설명 | 근거 |
|---|---|
| 1.6·1.7, 기본 선행 4종, 독립 도감 비호환 | MaidnoidAdventures/About/About.xml |
| 일반·시나리오, 기본 일반, 새 저장 모드 고정 | Source/MaidnoidCampaignMode.cs, Korean/Keyed/CampaignSettings.xml |
| 시나리오 추가 애드온은 비비안·솔티·아주르·마리나·마그나 5종 | MaidnoidScenarioAvailability.RequiredMods |
| 원작 6개 모드 표시 이름·packageId·Workshop ID | 각 설치 모드의 About/About.xml 읽기 전용 확인 |
| 본편 0~6장과 일반 모드 확장 범위 | About.xml 및 ChapterZero/One/Two/FourFive/Six, ChapterP 소스 |
| 외전 24편 | 1.6/Defs/MaidnoidSideStoryDefs/SideStories.xml의 실제 Def 24개 |
| 외전 선택 3개·공통 완료, 다시보기 지원 | Source/MaidnoidSideStories.cs의 BuildChoices, ShowScene, Replay |
| 식사·산책·휴식 | Korean/Keyed/MaidnoidLeisure.xml |
| 호감·도감·연구·코어·함대 콘텐츠 | About.xml, MaidnoidAffinity/Leisure/Codex, VivianResearchCollaboration, SortieCoreRecovery, MarinaFleetProgression |
| RimTalk 선택 페르소나 연동 | Source/MaidnoidPersonas.cs, About.xml에 필수 의존 없음 |
| 별도 AI API 없는 본편·외전 | Keyed에 포함된 대사와 번역 키를 사용하는 대화 소스 |
| 제작 계기·명명·초안과 AI 사용·감사·엔딩 감상 | 사용자가 이 대화에 직접 제공한 후기 원문 |

외전의 선택에 따른 보상이 같다는 설명을 모든 시스템 선택에 확대하지 않았다. 일반 호감 대화나 임무 수락·진행 결정까지 무의미하다고 안내하지 않는다. 엔딩의 궤도 거처는 후기의 서사적 설명으로 두었으며, 엔딩 뒤 플레이 가능한 새 궤도 정착지 기능을 약속하지 않았다.

기획 문서·메모와 현재 파일을 구분했다. 과거 원고의 외전 18편 표기는 사용하지 않았고 실제 Def 24개를 셌다. 후반장·모든 분기·모드 조합의 게임 검증을 이 글 작성 작업으로 대신하지 않는다. 호환성이 검증되지 않은 CE·멀티플레이·중도 제거의 안전성을 보장하는 문구는 넣지 않았다.

카이라 저택·라미아·해양 기체 등 직전 작업의 MaidnoidWorks 콘텐츠를 MA의 추가 기능처럼 섞지 않았다. 제작 후기는 사용자의 초안 작성과 AI의 실제 대사·장면 작성 참여를 분명히 밝히며, AI 사용을 단순 교정으로 축소하지 않았다.

## 참고 페이지

- Hemophage Warcasket: https://steamcommunity.com/sharedfiles/filedetails/?id=3844425399 — 짧은 소개, 항목별 기능, 호환성, FAQ 구성을 확인했다.
- RimExodus Delta-V: https://steamcommunity.com/sharedfiles/filedetails/?id=3844207954 — 도입, 기능 구분, 설정·호환성·감사 구성을 확인했다.
- 사용자 두 번째 링크 3840581099는 웹 도구에서 본문을 가져오지 못했다. 내용을 확인한 것처럼 취급하지 않았다.
- Steam 공식 서식: https://steamcommunity.com/comment/Recommendation/formattinghelp — 제목·강조·링크·목록·spoiler 태그.

## 게시 전 확인

이번 결과는 한국어 설명 초안이다. 공개할 최종 모드 버전의 의존성과 기능, 본문에 둘 제작 후기의 분량, 실제 Steam 편집기 표시를 최종 확인한다. 게임 파일·About.xml·스토어 페이지·모드 배열은 변경하지 않았다. 빌드·배포·게임 실행도 하지 않았다.

