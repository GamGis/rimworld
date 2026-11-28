# 첫 구현 검증 — 2026-10-28

## 완료

- `build-deploy.ps1 MaidnoidWorks -NoDeploy` 후 로컬 배포까지 동일 스크립트로 수행. Release 1.6(net48)와 1.7(net10) 별도 DLL 빌드 성공.
- 초기 1.6 빌드에서 NU1900 경고2개(네트워크 제한으로 NuGet 취약성 메타데이터 조회 불가), 컴파일 오류0. 1.7 직접 빌드는 경고0/오류0. 취약성 조회를 완료했다는 의미는 아니다.
- XML15개 파싱·서식 정리, 한국어/영어 Keyed13개 일치.
- 실제 1.7 DLL 메타데이터와 JIT66개 메서드/생성자 확인. XML284필드/Def참조136개, ThingDef↔PawnKind↔프로필↔배양Recipe4세트, 방향16장, 영어 DefInjected 대상 확인. 도구: `tools/MaidnoidWorksCheck`.
- 원본 게임의 `Graphic_Multi`를 읽어 `_west`·`_east`가 모두 있으면 각 텍스처를 쓰는 경로를 확인. 4방향을 모두 공급했다. 원본 시안16개와 작업본 그림 SHA256일치.
- 게임 종료 확인 후 새 `Mods/MaidnoidWorks`에 설치. 콘텐츠31개와 DLL2개의 소스/빌드/배포 해시 일치. 배포본에 C# Source 폴더 없음. 약14.15MiB.
- About 필수 선행은 Biotech만이며 제품 DLL에 Harmony/MA/원작 메이드노이드 참조 없음. 자체 CompTick/전역 폰 스캔 없음.

DLL SHA256:

- 1.6: `4ED81C3DE1A4E94132C80A997B563E59AEBE8583CF67516E506ED3B3B8C4123F`
- 1.7: `107A64810F91553A95D5BD19E8943DA2870A267F72A9302FD87762C86613301C`

세부 배포 기록: `Source/DeploymentAudit.json`. 아트 출처/해시: `Source/ArtSources.json`, `Source/ArtManifest.json`.

## 아직 하지 않은 것

게임을 실행하지 않았고 모드 배열을 변경하지 않았다. 실제 Def 로드/기체 생성·배양·작업·충전·소생·저장/로드·명부 UI와 그림 정렬은 아직 미검증이다. 컴파일/JIT/메타데이터 검사를 인게임 통과로 표현하지 않는다. 1.6 게임 실행도 미검증이다.

`README.md`의 구체적 인게임 확인 순서를 사용한다. 개발자 생성 이름은 MW_Elma, MW_Rose, MW_Amber, MW_Neve다. 활성화는 모드 목록에서 Maidnoid Works를 선택한다. 기존 원작/MA 기체를 삭제하거나 변환하는 변경은 없다.

## 확장 시 확인

`MakerDef`→`DepartmentDef`→`MaidProfileDef` 순으로 소속을 연결하고 전용 기체·PawnKind·배양 레시피를 대응시킨다. 이름 표시를 바꿀 때 defName은 유지한다. 프로필의 sister 참조는 선택 사항이며 서로 다른 제작사 간에도 사용할 수 있다. 기존 게임의 PawnRelation이나 소유권을 덮어쓰지 않는다.

## 측면 이미지 교체 — 2026-11-05

- 사용자 승인: 앰버·로제·엘마·네브·모르타·엘루아. 네프라는 선 정리 후 재검토하므로 제외.
- 승인 PNG는 이미 1024×1024/투명 배경이므로 재축소·추가 테두리 없이 그대로 복사했다. 기존 4인방의 동서 8장을 교체했고, 모르타·엘루아 동서 4장을 향후 기체 등록용으로 추가했다.
- 모르타·엘루아의 ThingDef·PawnKindDef·레시피는 아직 없다. 추가된 4장은 준비된 그림이며 현재 게임에서 생성 가능한 기체가 늘어난 것은 아니다.
- 출처/해시 표는 23장으로 갱신했다. 원래 정면·후면, 칼드라, DLL과 XML은 변경하지 않았다. PNG 치수/투명도/승인 원본 해시 확인, 기존 XML 파싱 및 비대상 파일 해시 보존 확인.
- RimWorld 종료 확인 후 게임 폴더에 PNG 12장만 배포했고, 작업본/배포본 SHA256이 전부 일치했다. C# 변경 없음, 빌드 미실행. 기존 1.6/1.7 DLL도 변경하지 않았다.
- 백업/개별 해시/배포 결과: ArtConcepts/MaidnoidSeries/2026-11-05/SideLayered_v3/ApprovedSixDeployment.
- 실제 게임 실행/화면 확인은 하지 않았다. 다음: 기존 4인방의 동서 전환·배양 목록 오른쪽 아이콘, 정면/후면 유지 확인. 모르타·엘루아는 별도 구현 시 기체 등록과 나머지 방향을 연결한 후 확인한다.

## 2026-11-26 — MW 피격 목소리 제거

- 변경: 1.6/Defs/ThingDefs/Maids.xml 및 SeaMaids.xml. MW_WorkerBase/MW_Caldra/MW_Serrata/MW_Thalassa의 각 2개 성장 단계에서 soundWounded 8개 지정 제거. 사망음 목록 동일. 명시적 Inherit=False 목록 유지.
- 원인 확인: 설치된 1.7 Assembly-CSharp.dll의 DamageWorker_AddInjury.PlayWoundedVoiceSound가 LifeStageUtility.PlayNearestLifestageSound를 사용한다. 모든 해당 성장 단계의 soundWounded가 null이면 SoundDef를 재생하지 않는다. LifeStageAge의 해당 필드에 기본 사운드 초기화는 없다.
- 빌드: XML만 수정, C# 및 1.6/1.7 DLL 미변경으로 재빌드 불필요.
- 정적 확인: 모드 XML 43개 파싱 성공, 성장 단계 소유자 4종/총 8단계 피격 목소리 미지정, 사망음 목록 보존. 1.7은 LoadFolders의 1.6 공유 Defs를 사용하며 별도 덮어쓰기 없음.
- 배포: RimWorldWin64 종료 상태 재확인 후 이 XML 2개만 Mods/MaidnoidWorks/1.6/Defs/ThingDefs에 복사. 배포 전 두 파일은 원래 작업본과 동일했으며, 배포 후 변경본과 SHA256 동일.
- Maids.xml SHA256: EA2F06858B7A7DC2D568E6847EBE72899DB122235E70EA5A648519606DEF814D
- SeaMaids.xml SHA256: 134CD41AF520DE4A60A6744E896F37B7E5B7AABC7A7B6029C1F5091E28EB2C5B
- 근거·이전 XML·배포/검증 JSON: LocalQA/MW_HitSound_20261126.
- 인게임 미확인: 실제 게임 청취, 작업형/대형 피격, 기존 저장 재로드, 바닐라 메카 피격음 유지. 게임 자동 실행 및 저장 변경 없음.
