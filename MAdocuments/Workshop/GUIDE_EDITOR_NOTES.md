# 토론 공략 원고 검토 메모

2026-11-27. 창작마당 토론에 둘 한국어 공략 2편의 검토본이다. 게시하지 않았다.

## 파일과 게시 순서

1. `KO_GUIDE_PROGRESS.md` / `KO_GUIDE_PROGRESS_STEAM.txt`: 「진행이 막혔을 때 확인할 것」. 목표 확인, 현장 단말기 해킹, 전술 지휘 중계기, 보고 조작과 제보 시 필요한 정보.
2. `KO_GUIDE_CIPHER.md` / `KO_GUIDE_CIPHER_STEAM.txt`: 「2장 7편 암호 해독 — 힌트와 정답」. 조작법은 공개하고 힌트 2단계와 정답을 각각 spoiler로 가렸다.

공개 시 두 글 제목은 Steam 토론 제목란에 넣고, 본문 맨 위의 같은 제목은 생략해도 된다. 첫 글에서 언급한 두 번째 글 제목은 게시 후 실제 토론 링크로 연결할 수 있다. 아직 존재하지 않는 주소는 넣지 않았다.

Steam의 spoiler는 내용을 가리는 기능이며 높이를 줄이는 접기로 설명하지 않았다. 현재 Markdown은 검토용 원문이고, 가림 처리는 변환된 Steam 파일에 적용된다. `node MAdocuments/Workshop/build-steam-copy.cjs`로 설명문과 두 공략을 함께 재생성한다.

## 구현 근거

- `MaidnoidAdventures/Source/MaidnoidSignalKeypad.cs`: 인증값 EVAC, 표시 문자열 QEMVRATCPZKD, 0부터 센 인덱스 1·3·5·7만 hover 반응. 즉 왼쪽에서 2·4·6·8번째. 화면 알파벳 버튼 입력, 인증 실패 시 입력 초기화·재시도, 창 종료 시 입력 폐기. 별도 실패 횟수 잠금 없음.
- `MaidnoidAdventures/Source/MaidnoidOperationApproval.cs`: 플레이어 소속 인간형 비메카노이드 메크링크 보유자가 보고. 플레이어 정착지의 아군 아주르트레일을 대상으로 활성 보고 임무를 찾아 이동·예약 가능 여부 확인 후 보고 동작을 수행한다. 메크링크 아이템을 우클릭하라는 과거 기획 문구는 쓰지 않았다.
- `MaidnoidAdventures/Source/MaidnoidAzurChapterTwo.cs`: 보고 인증 성공 시 AzurAirspaceReportReady 기록과 보고 완료, 이후 보복전 진입 조건 개방. 보고 창을 여는 것 자체를 인증 완료로 설명하지 않았다.
- `MaidnoidAdventures/1.6/Defs/QuestScriptDefs/AzurChapterTwo.xml`: 2장 7편 「전선 보고」의 목표·조작법·방어 준비 안내와 다음 편 「제해권 사수」.
- `MaidnoidAdventures/1.6/Languages/Korean/Keyed/AzurChapterTwo.xml`: 실제 메뉴·창·버튼 이름, 틀려도 잠기지 않는다는 안내.
- `MaidnoidAdventures/1.6/Defs/ThingDefs/MissionObjectives.xml`: 암호화 현장 단말기의 지적 해킹, 전술 지휘 중계기의 예비 통로·파괴/해킹·지휘관과 양쪽 무력화 조건.
- `MaidnoidAdventures/Source/MaidnoidMissionObjectives.cs`: 해킹 목표 완료는 해당 단말기의 IsHacked로 판정. 적 전멸 조건으로 바꾸어 설명하지 않았다.
- `MaidnoidAdventures/1.6/Defs/QuestScriptDefs/SortieChapterExpansion.xml`: 「첫 순찰」의 작전 기한 없음, 단말기 해킹 후 전멸 없이 회수·철수 가능. 이 성질을 모든 임무에 일반화하지 않았다.

## 검증 범위

현재 소스·퀘스트 XML·한국어 표시문과 대조했다. 변환 후 태그 짝, spoiler 수(진행 안내 0·암호 글 3), 미변환 Markdown을 확인한다. 정답은 spoiler 밖에 노출되지 않는지 별도로 확인했다. 변환기를 공통 처리로 정리한 뒤 기존 창작마당 설명 BBCode의 SHA256이 변경 전후 같음을 확인했다.

이는 원고 검증이다. 실제 Steam 편집기 표시와 게임에서의 전 과정을 실행해 검증한 결과는 아니다. 코드·XML·DLL·모드 배열·배포본은 변경하지 않았다. 빌드·배포·게시 없음.
