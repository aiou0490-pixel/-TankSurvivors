# Tank Survivors

강남대학교 게임프로그래밍 기말 프로젝트 · Unity 6000.3.11f1 · Windows 64비트

전차를 움직이면서 포탑을 별도로 조준하는 3인칭 생존 게임입니다. 적을 격파해 전차를 강화하고, 단계마다 전장을 선택해 세 단계의 작전과 최종 보스전을 완료하면 승리합니다.

## 실행 방법

- **게임 플레이** — 과제용 Windows 빌드의 압축을 풀고 실행 파일과 데이터 폴더를 같은 위치에 둡니다. 게임을 실행한 뒤 전차를 선택하고 **캠페인 시작**을 누릅니다. 첫 안내 화면에서 Enter를 누르면 출발합니다.
- **코드 검토** — 이 저장소는 C# 소스, 씬, 프로젝트 설정과 기본 재질을 포함합니다. 외부 모델, 원본 음원, 일부 환경 리소스와 조립된 프리팹은 포함하지 않습니다. 저장소만 복제하면 일부 씬의 참조가 누락되므로 제출 빌드와 같은 화면을 바로 재현할 수 없습니다.

## 기본 조작

| 입력 | 기능 |
| --- | --- |
| ↑ ↓ / ← → | 전진·후진 / 차체 좌우 회전 |
| A D / W S | 포탑 좌우 회전 / 상하 조준 |
| F 길게 누르기 / Space | 연속 발사 / 전차 고유 스킬 |
| Shift / R | 돌진 / 전투 중 돌진 자동 조준 전환 |
| 1~3 / R | 강화 선택 / 강화 화면에서 다시 뽑기 |
| H / Esc | 도움말과 일시정지 / 일시정지 메뉴 |
| 결과 화면에서 R | 현재 단계 재도전 |

## 주요 구현과 확인 방법

| 기능 | 대표 코드 | 확인할 동작 |
| --- | --- | --- |
| 돌진과 자동 조준 | [Driving](Assets/TankSurvivors/Scripts/Battle/Player/TankSurvivalGame.Driving.cs) | 돌진당 발사 기회는 5회이며 일반 적은 한 대당 1회, 보스는 최대 3회 선택합니다. |
| 조작 안내 | [Pause](Assets/TankSurvivors/Scripts/Battle/Player/TankSurvivalGame.Pause.cs) | H로 도움말을 열면 전투가 멈추고 닫으면 이전 속도로 복귀합니다. |
| 기록 회수 | [FieldUI](Assets/TankSurvivors/Scripts/Battle/Progression/TankSurvivalGame.FieldUI.cs) | 파란 화살표가 다음 상자를 가리키며 세 번째 상자를 회수하면 사라집니다. |
| 지원차 수리 | [Field](Assets/TankSurvivors/Scripts/Battle/Progression/TankSurvivalGame.Field.cs) | 실제로 증가한 체력만 표시합니다. |
| 충돌 효과음 | [Collisions](Assets/TankSurvivors/Scripts/Battle/Combat/TankSurvivalGame.Collisions.cs) · [TankAudio](Assets/TankSurvivors/Scripts/Battle/Effects/TankAudio.cs) | 돌진으로 여러 대에 동시에 부딪히면 충돌음을 한 번 재생합니다. |
| 캠페인과 저장 | [TankCampaign](Assets/TankSurvivors/Scripts/Battle/Progression/TankCampaign.cs) · [TankSave](Assets/TankSurvivors/Scripts/Battle/Progression/TankSave.cs) | 단계별 경로 선택과 체크포인트 복원을 처리합니다. |
| 전장 제작 | [TankMapBuilder](Assets/TankSurvivors/Editor/TankMapBuilder.cs) | 군사 공항, 도심, 정유 시설의 구조물 생성과 배치 과정을 확인할 수 있습니다. |

## 에디터에서 자료 준비하기

1. Unity Hub에서 저장소 루트를 Unity 6000.3.11f1로 엽니다. [패키지 목록](Packages/manifest.json)에 등록된 URP, Input System, glTFast 등을 복원합니다. Git 주소로 등록된 패키지를 받으려면 Git이 필요합니다.
2. 아래 자료는 각 배포처에서 이용 권한을 확인한 뒤 가져옵니다. 원본 프로젝트에 접근할 수 있으면 모델·프리팹·재질을 기존 `.meta`와 함께 같은 프로젝트 상대 경로에 복원합니다.
3. 외부 원본만 다시 받으면 팀이 조립한 프리팹과 연결 정보가 자동으로 복구되지 않습니다. 원본 프리팹이 없으면 대체 프리팹을 구성하고 씬과 Inspector에서 누락된 참조를 다시 연결해야 합니다.
4. [메인 메뉴](Assets/Scenes/TankMainMenu.unity)에서 전차 선택 화면을 확인한 뒤 [훈련장](Assets/Scenes/TankTrainingRange.unity)과 캠페인에서 이동, 스킬, 전투, 재도전을 확인합니다.

### 배경과 차량

- [SimplePoly City](https://assetstore.unity.com/packages/3d/environments/simplepoly-city-low-poly-assets-58899)와 [Cartoon Military Model Pack](https://assetstore.unity.com/packages/3d/vehicles/cartoon-military-model-pack-70946)은 도심 및 군사 시설에 사용했습니다. Tiny Teacup Studio의 Military Base Pack은 격납고와 컨테이너에 사용했습니다.
- 전차와 배경의 조립 경로는 `Assets/TankSurvivors/` 아래의 `PlayerModel`, `EnemyModels`, `BossModels`, `Environment`, `Materials`입니다. 메인 메뉴에는 `ToramaruPlayer.prefab`과 `HifumiCrusaderPlayer.prefab` 등이 필요합니다.
- 아래 다섯 모델의 제작자와 출처는 파일 내 메타데이터를 기준으로 정리했습니다. 표시된 라이선스는 [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)입니다.

- A-Time · [Black Market](https://sketchfab.com/3d-models/blue-archive-vehicle-black-market-7a80715b3154467084c01d83cdb52e31)
- A-Time · [Renkawa Cherino](https://sketchfab.com/3d-models/blue-archive-vehicle-renkawa-cherino-e10e38dda531420585931de8171e5c03)
- A-Time · [Kaiser PMC Crusader](https://sketchfab.com/3d-models/blue-archive-vehicle-kaiser-pmc-crusader-3ac583a92f9c4b1aa5e4e6f000e97fe6)
- Kolos Studios · [low poly military truck](https://sketchfab.com/3d-models/low-poly-military-truck-9fd961a22cb84b9383570869b2f0efa9)
- artikora · [Projet Aaron - Rock Wall collection](https://sketchfab.com/3d-models/projet-aaron-rock-wall-collection-587dc66ec17e4c3da88bc2714b23452f)

### 음악과 효과음

- `Assets/TankSurvivors/Resources/TankAudio/`에 메뉴 음악 `Decisions.mp3`와 단계별 음악 `StageTrack1.mp3`, `StageTrack2.mp3`, `StageTrack3.mp3`를 배치합니다. 메뉴와 1·2단계에 사용한 곡은 Kevin MacLeod의 [Decisions](https://incompetech.com/music/royalty-free/index.html?Search=Search&isrc=USUAN1100756), [Clash Defiant](https://incompetech.com/music/royalty-free/index.html?isrc=USUAN1600003), [Aggressor](https://incompetech.com/music/royalty-free/index.html?Search=Search&isrc=USUAN1700051)입니다.
- 같은 폴더에 효과음 `Engine.wav`, `BombHurt.mp3`, `Ricochet.wav`, `HelicopterLoop.mp3`, `DashImpact.mp3`를 배치합니다. `Cannon.wav`와 `EnemyCannon.wav`의 원래 경로는 `Assets/Resources/TankAudio/`입니다. 원본이 없으면 사용 가능한 대체 음원을 같은 리소스 이름으로 등록합니다.
