# 최적화 3차 — main 합류 뒤 조사 · 계획 (2026-12-11, 브랜치 `optimize`)

> 상태 (2026-12-11 갱신): 1장은 조사 때 추정. **측정 M0 · M1 · M2 끝, R1a · R1c 적용** — 결과 · 수치는 `Assets/Document/Optimization.md` 1.2i. 존 바닥 블록(1.2의 2번 · R2)은 측정해 보니 0개라 기각.
> 기준: `optimize`를 main `68a94a9`(PR #67)로 fast-forward한 직후. 앞 단계 기록은 `Assets/Document/Optimization.md` 1.2g(2차).

## 0. 한 줄 결론

main에서 **소품 · 벽 · 선반 · 트럭 · 상자 재질 37개가 `APC/MatCapToon`(외곽선 패스 3개)으로 바뀌었다** (`3c8daa2`, `685733e`, `5625ada`).
바닥을 뺀 거의 모든 물체가 **Forward + OutlineMask + OutlineHull = 한 물체에 3번** 그려진다(드로 · 정점 처리 약 3배). 2차 4.1(`APC/Flat` 한 패스)의 효과가 대부분 사라졌다고 본다 — **가장 먼저 잴 것**.

## 1. 질문별 답

### 1.1 에셋이 바뀌어 생긴 렌더링 비용

| 바뀐 것 | 비용 | 근거 |
|---|---|---|
| 소품 · 벽 재질 `APC/Flat` → `APC/MatCapToon` (37개) | 픽셀: MatCap 샘플 + 툰 단계 + 림 → Flat보다 무겁다. 게임 Light · 그림자는 여전히 안 씀 | `Assets/Shaders/Toon/APC_MatCapToon.shader` |
| **외곽선 Mask · Hull 패스 켬** | 외곽선 켠 재질 렌더러마다 드로 +2, 정점 처리 +2배. Hull은 뒷면 확장이라 겹쳐 그리기(overdraw)도 늘어남 | 꺼진 패스 목록: `M_Prop` · `M_Wall` · `M_OfficeWall` · `M_P4Wall` · `M_Shelf` · `M_Pallet` · `M_Truck*` · `M_Belt` · `M_Bin` 등은 `OutlineOuter`만 꺼짐. 바닥(`M_Ground` · `M_FloorOpen` · `M_Road` · `M_P4` 등)만 3개 모두 꺼짐 |
| 안쪽 선 LOD (25m 안이면 Mask 삼각형을 화면 밖으로) | 가까이선 Mask가 래스터는 안 하지만 **정점 셰이더와 드로는 그대로** 나간다 | `APC_Outline.hlsl` `OutlineInnerLineMaskVert` |
| `M_P4Wall` 주석은 "외곽선 끔"인데 실제로는 켜져 있음 | 사장실 P4 벽도 3번 그려짐 | `M_P4Wall.mat` disabledShaderPasses = `OutlineOuter`뿐 |
| uv3(부드러운 노멀) — 모든 소품 fbx에 정점당 12바이트 추가 | 정점 메모리 · 대역폭 약 +25% | `SmoothNormals` 주석의 `shortcut:` 그대로 |
| 외벽 런타임 합치기 뒤 `SmoothNormals.Bake` | 시작 · 해금 · 이동 때 정점마다 `List` 하나 + 람다(캡처) 할당 → GC 스파이크 | `SiteWalls.cs:242`, `SmoothNormals.cs` |

### 1.2 Batches 줄일 것

1. **외곽선 패스** (1.1) — 가장 큼. 방법은 3장 R1.
2. **존 바닥 `MaterialPropertyBlock`** — `InteractionZone.SetFloorColor`가 시작할 때(`:115`)부터 모든 존 바닥에 블록을 건다 → 블록 있는 렌더러는 **GPU Resident Drawer 인스턴싱 · SRP Batcher에서 빠져 하나씩** 그려진다. 존 수(옛 측정 약 193)만큼 드로. 방법은 3장 R2.
3. 그 밖에 블록을 쓰는 곳 (2차 때부터 남음): `StaffWorker.SetColor`(원판 없는 알바 몸), `Shelf` 아이콘, `Cargo` 테이프(모델 없는 옛 상자만), `StorageRepair`(고장 · 황금), `BeltGate`, `InboundTruck` 황금, `CharacterAnimator` 지붕 자르기(한 번 타면 내려도 블록이 남음 — 스킨이라 GRD 대상은 아니고 SRP Batcher만 영향).
4. 3D 방 안내판(`RoomSign`) · 상태 입간판의 TMP — 글자 1개 = 1드로, 수가 적어 낮은 순위.

### 1.3 상자가 많아진 것

- **그리기**: 상자 모델(`Brown/Blue/Green/Purple_Box.fbx`)은 렌더러 1개 · `M_Prop` 공유 → GRD가 종류별로 묶는다. 다만 **외곽선 때문에 3패스** → 상자 그리기 비용의 대부분이 외곽선. 선반 · 더미에 쌓인 상자는 서로 붙어 있어 외곽선이 거의 안 보이는 경우가 많다.
- **CPU (상자 수에 비례)**:
  - `ConveyorBelt.Update:433` — 벨트 위 상자마다 매 프레임 `DOTween.IsTweening(transform)`. 이 함수는 **살아 있는 트윈 전체를 훑는다** → 상자 수 × 트윈 수. 2차 문서 4장 8번에 있던 것, 아직 안 함.
  - `CarryStack.LateUpdate` — 든 상자마다 매 프레임 `Visual.position` · `rotation`을 쓴다(멈춰 있어도). 알바 수 × 든 상자 수만큼 Transform 변경 → GRD가 그 행렬을 매 프레임 다시 올림.
- 화물은 이미 풀(`CargoPool`) — 생성 비용 문제는 없음.

### 1.4 인스턴싱할 것

- GPU Resident Drawer는 켜져 있다(Mobile · PC 렌더 에셋 `m_GPUResidentDrawerMode: 1`, Forward+, BRG 변형 KeepAll). 새로 할 인스턴싱 작업보다 **인스턴싱을 막는 것 치우기**가 핵심 — 1.2의 2 · 3번 블록들.
- `RestTrash`(휴게실 쓰레기 최대 50) — 렌더러는 GRD가 묶지만 **`Instantiate` · `Destroy`로 만들고 지운다**(풀 없음). 버릴 때 한꺼번에 최대 10개 Destroy.
- GLES3 기기는 GRD가 자동으로 꺼짐 → 그때는 SRP Batcher만. 재질 `Enable GPU Instancing`은 모두 꺼져 있음(SRP Batcher와 같이 쓰면 무시되므로 문제 아님).

### 1.5 이전 계획이 잘 유지되는지

| 2차 항목 | 지금 | 판정 |
|---|---|---|
| 4.1 월드 재질 `APC/Flat` 통일 | **MatCapToon으로 되돌아감** + 외곽선 3패스 | ❌ 다시 재야 함 |
| GRD · Forward+ (M41-5) | 켜짐 | ✅ |
| D1 벽 합치기 · M1 `UploadMeshData(true)` | 유지 (`SiteWalls:243`, `ModuleFloor:73`, `SiteBackground:220`) | ✅ (합친 뒤 uv3 굽기 비용 추가) |
| R3 바닥 타일 합치기 + fbx Read/Write | P4 바닥(`Floor_inside` · `Floor_store` 등) Read/Write 켜짐 | ✅ |
| R5 구운 그림자 | 유지 | ✅ |
| S1 30fps 고정 | `GameManager`는 30. 단 **성능 패널(`PerformanceHUD`)을 처음 켜면 Awake에서 120으로 바꾼다**(Game 씬 `targetFPS: 120`, 저장값 없을 때) | ⚠️ 측정 함정 — 패널을 켜고 재면 120fps 기준이 됨 |
| 2차 문서 4장 남은 것 | `IsTweening` → bool, `GuideArrow` 별도 Canvas, 블록 → 공유 재질, 줌아웃 때 외곽선 끄기, LOD | 모두 아직 |
| 실기기 측정 | 2차 · GRD 모두 기기에서 안 잼 | ⏳ |

### 1.6 메시가 많은 게 문제인가

- **수(렌더러 수)**: GRD가 같은 메시 · 재질을 묶으므로 드로 수 자체보다 **패스 수 × 묶음 수**가 문제. 외곽선 때문에 묶음마다 ×3. 컬링 · Transform 갱신 CPU는 렌더러 수에 비례 — 움직이는 것(상자 · 쓰레기 · 흔들리는 안내판 · 매 프레임 옮기는 확장 발판 `SiteExpansion.MovePadToPiggy`)만 비용.
- **정점**: 2차에서 줌아웃 정점 98만 → 36만으로 줄였는데, 외곽선 패스가 소품 정점을 2번 더 처리한다. 화면 정점 지표는 늘어 보일 것.
- **메모리**: uv3 +12B/정점, Read/Write 켠 fbx 47개(알바 fbx 5개 약 1.3~1.8MB 파일은 스킨 합치기에 필요 — 유지).
- 결론: 메시 **개수**보다 **외곽선 패스**가 문제. 모듈 소품 합치기(2차 1.2c 2번)는 GRD 인스턴싱과 맞바꿈이라 외곽선 정리 뒤에 다시 잰다.

### 1.7 텍스처 중복으로 용량을 먹는 것

**빌드 RAM을 크게 먹는 중복은 없다.** 찾은 것:

| 무엇 | 빌드 · RAM 영향 | 할 일 |
|---|---|---|
| 알바 텍스처 psd · tga 같은 이름 쌍 6개 (`player_SBS2_body/head`, `worker_uniformT2_body/head`, `worker_mushroom_P`, `worker_minticecream_P`) — tga 5개는 참조 0 | 없음 (참조 안 되면 빌드에 안 들어감). 저장소 · 가져오기 시간만 | tga 지우기 (사용자 확인 뒤) |
| **`M_Char_worker_mushroom.mat`이 `worker_minticecream_P.psd`를 쓴다** | 버섯 코스튬이 민트 텍스처로 보일 수 있음 (버그 의심) | 화면 확인 필요 |
| `worker_minticecream_P.tga`를 `Worker/Materials/worker_minticecream_P.mat`(fbx에서 꺼낸 재질)이 참조 | 그 재질을 쓰는 곳이 없으면 영향 없음 | 확인 뒤 정리 |
| 아이콘 내용이 같은 것: `ScanTable` = `SortPallet{Blue,Brown,Green,Purple}`, `DecorSofa` = `Sofa`, `BossComputer` = `OfficeComputer` | 각 수십 KB | 아이콘 굽기(`ObjectIconBaker`) 결과가 같은 그림 — 버그인지 확인 |
| `Resources/Receipt.png` = `Art/Temp/UI_module.png` (UI_module 참조 0) | 없음 | UI_module 지우기 |
| `Resources/Camera.png` · `HUD_2DPiggy.png` 2752×1536 (2048로 줄어 들어감, ASTC) | 각 약 1~2MB. `Resources`라 **안 써도 빌드에 들어감** | 실제 크기만큼만 잘라 넣기 (낮은 순위) |
| 문서용 큰 그림이 `Assets` 안에: `Prop_old/오브젝트_모습_이름정리.png`(12143×15000), `Prop/_____오브젝트이름정리____.png`(10000×7452), `Assets/Screenshots/*`, `Document/LightBaking/*.jpg` | 빌드 없음. 에디터 가져오기 · Library 용량 | `Assets` 밖으로 옮기기 (사용자 확인 뒤) |
| TMP 글꼴 `TmoneyRoundWindRegular SDF` 4096² (파일 39MB) | 참조 0 → 빌드 없음 | 지우기 후보 |

### 1.8 RAM이 늘어나는 원인 (후보, 측정 전)

크기 추정 순. **확정은 Memory Profiler(설치됨, 1.2.1) 스냅샷으로.**

1. **Firebase SDK 4개(app · auth · firestore · analytics) + 뒤끝 SDK가 같이 빌드에 들어감** (`APC_FIREBASE` · `BACKND_SDK_INSTALLED` 둘 다 정의, Android). 메인 서버는 뒤끝인데 Firebase Android 라이브러리는 앱 시작 때 스스로 초기화(FirebaseInitProvider)하고 Analytics는 자동 수집을 시작한다 → 네이티브 메모리 · 시작 시간. **서브 서버를 빌드에 계속 넣을지 결정 필요**.
2. TMP 글꼴 아틀라스 2048² × 2 (2차 M3에서 줄인 그대로).
3. 메시: 외곽선용 uv3(+12B/정점), 런타임 합친 메시(바닥 · 배경 · 벽), Read/Write 알바 fbx.
4. 풀 미리 만들기(트럭 · 화물) — 의도된 것.
5. 매 프레임 GC 할당(4장 C3 · C4) — 관리 힙을 키운다.

### 1.9 CPU가 늘어나는 원인 (새로 들어온 코드)

| # | 어디 | 문제 | 크기 추정 |
|---|---|---|---|
| 1 | `ConveyorBelt.Update:433` | 상자마다 `DOTween.IsTweening` = 트윈 전체 훑기 | 상자 · 트윈 많을수록 제곱으로 |
| 2 | `SiteWalls.UpdateOfficeWalls` (매 LateUpdate) | `new int[]` + `Clone` + `FindIndex` 람다 할당, 몸 4점 × 방 × 벽 조각마다 `Renderer.bounds` 광선 검사 — 플레이어 · 카메라가 멈춰 있어도 | 방 3개 기준 수백 회/프레임 + GC |
| 3 | `CarryStack.LateUpdate` | 멈춰 있어도 든 상자 전부 위치 · 회전 쓰기 | 알바 × 상자 |
| 4 | `ForkliftKeyHud.LateUpdate:102` | 지게차가 있으면 매 프레임 `$"지게차(…)"` 문자열 할당 | GC 매 프레임 |
| 5 | `RestTrash.Update` (최대 50개) | 거리 검사 전에 매 프레임 `GetComponent<CarryStack>()` | 50회/프레임 |
| 6 | `RestStatusStand.Update` | 휴게실을 못 찾으면 매 프레임 `GetComponentInParent` + `GetComponentInChildren` | 입간판 수 |
| 7 | `SiteExpansion.Update` | 매 프레임 발판 위치를 다시 씀 | 작음 |
| 8 | `SmoothNormals.Bake` (외벽 합칠 때) | 정점마다 List + 람다 할당 | 해금 · 이동 순간 스파이크 |
| 9 | `RestTrash` 생성 · 버리기 | Instantiate / Destroy (풀 없음) | 순간 스파이크 |

## 2. 측정 (고치기 전에 먼저, Unity 필요)

조건: 2차와 같게 — `OptimizationProbe.PrepareStandard(40)` · 품질 `Mobile` · 같은 세이브(저장 막음) · 따라가기 / 최대 줌아웃 · 300프레임 · 성능 패널 · 디버그 창 닫음(**성능 패널을 열면 120fps로 바뀌는 것 주의**).

- [x] M0 기준선: 지금(HEAD) 따라가기 · 줌아웃 Batches · SetPass · 정점 · 메시 MB · PlayerLoop 평균/최대.
- [x] M1 외곽선 몫: 같은 프레임에서 `OutlinePasses` 넣기를 잠깐 막고(디버그 static 하나) 다시 잼 → 외곽선이 차지하는 Batches · 정점.
- [x] M2 존 바닥 블록 몫 (0개 — 기각): `SetFloorColor`를 막고 잼.
- [ ] M3 Memory Profiler 스냅샷 1장(에디터 Play) → 텍스처 · 메시 · 네이티브 상위 20개. 가능하면 기기 Development 빌드에서도.
- [ ] M4 Profiler 300프레임(Deep Profile 끔): 알바 40명 · 상자 많은 세이브에서 스크립트 상위 10개 — 1.9 표의 추정을 확인.

## 3. 작업 목록 (효과 큰 순, 측정 결과로 순서 조정)

### R — 렌더링

- [ ] **R1 외곽선 드로 줄이기** — 방법 중 사용자가 고른다 (4장 결정 1):
  - [x] R1a **줌아웃 때 외곽선 끄기** (관찰 테두리 Outer는 남김): `CameraRig` 거리가 기준을 넘으면 `OutlinePasses.Enqueue`가 Mask · Hull을 넣지 않음. 코드 몇 줄. 줌아웃 드로 약 −2/3. 캐릭터 외곽선도 같이 꺼짐(층 · 렌더링 레이어로 나누면 소품만 끌 수 있음).
  - R1b **Mask를 Forward 패스에 합치기**: MatCapToon Forward 패스가 스텐실을 직접 씀 → 모든 거리에서 렌더러당 드로 −1. 대신 소품의 '가까우면 안쪽 선'(25m LOD)이 사라짐. 캐릭터(`APC/Toon`)는 그대로.
  - [x] R1c **외곽선이 필요 없는 재질 끄기** — 실제 적용: 튤립(`FlatMaterialImport` v9 → `M_PropFloor`) · `M_Cash` · `M_Coins` · `M_CashBand` · `M_Tape`. 쌓인 상자 · 실내 벽은 안 함: 작은 것(`M_Cash` · `M_Coins` · `M_CashBand` · `M_Tape`), 쌓인 상자, 실내 벽 등 — 재질 `SetShaderPassEnabled`만, 코드 없음.
  - `M_P4Wall` 주석 · 실제 불일치 정리(켤지 끌지).
- [~] ~~**R2 존 바닥 블록 없애기**~~ 기각 (이 씬 `InteractionZone.floor` 0개): 쉬는 색(`idleColor`)일 때 `SetPropertyBlock(null)` + 재질 기본색을 쉬는 색으로(또는 쉬는 색별 공유 재질). 사람이 선 존만 블록 → 대부분의 바닥이 다시 인스턴싱.
- [ ] R3 남은 블록 정리: `StaffWorker.SetColor`(원판 없을 때만), `CharacterAnimator` 내린 뒤 블록 지우기, `Shelf` 아이콘 · `BeltGate` → 색별 공유 재질. 측정해서 몫이 큰 것만.
- [ ] R4 uv3를 Float16 x4로 (메모리 · 대역폭, `SmoothNormals` shortcut 그대로) — 외곽선을 유지하기로 하면.

### C — CPU · GC

- [x] **C1 `ConveyorBelt` 점프 중 표시를 bool로**: 벨트에 올리는 트윈 시작 · 끝에서 플래그 → `IsTweening` 호출 제거. (2차 4장 8번)
  - 적용(2026-12-12): 플래그 대신 `Cargo.BeltLandTime`(점프 끝 시각, `FeedAll`에서 넣음) — DOKill로 끝 콜백이 안 불려도 안 멈춤. `FeedAll` 목록도 정적 재사용. 측정 세이브엔 벨트가 0개라 효과는 못 잼.
- [x] **C2 `SiteWalls.UpdateOfficeWalls`**: 배열 재사용(필드), `FindIndex` 람다 → for, 카메라 · 플레이어 위치가 그대로면 건너뜀(또는 0.1초 간격).
  - 적용(2026-12-12): `officeWork` · `officeLinked` 필드, 위치 그대로면 건너뜀(0.1초 간격은 안 함). 방 5 · 조각 85에서 1회 35µs → 서 있을 때 0.8µs(움직일 땐 그대로). 뚫기 · 붙은 방 연결 Play 확인.
- [x] C3 `CarryStack.LateUpdate`: `lean` · `leanVelocity`가 0에 가깝고 앵커가 안 움직였고 상자 수가 그대로면 쓰기 건너뜀.
  - 적용(2026-12-12): `settled` — 멈추면 0 기울기를 한 번 쓰고 건너뜀, `TryAdd` · `TakeTopMatching`에서 풀림. Play 21초: 스택 36개 중 22개 건너뜀, 멈춘 스택 상자 오프셋 ≈ 0.
- [x] C4 `ForkliftKeyHud` 글자는 값이 바뀔 때만 (2차 4.6 · C10과 같은 방식).
  - 적용(2026-12-12): 라벨 · 남은 열쇠 · 열쇠 수가 바뀔 때만 `text` (가로 · 세로 라벨이 바뀌어도 다시 씀). Play에서 `지게차(0/4)` 확인.
- [x] C5 `RestTrash.Update`: 거리 검사 먼저 → `GetComponent`는 반경 안에서만 (또는 `RestArea`가 한 번에 검사). `RestStatusStand` 못 찾으면 N프레임마다만.
  - 적용(2026-12-12): 거리 먼저, 입간판은 못 찾으면 30프레임마다(처음 아이콘이 최대 0.5초 늦을 수 있음). 입간판 2개 모두 휴게실 찾음.
- [x] C6 `SmoothNormals.Bake`: 람다 · 정점마다 List 없이 (정점 수만큼 배열 + 정렬 또는 Dictionary<key, Vector3 합> 한 번).
  - 적용(2026-12-12): `Exists` 람다 → for, 결과 List → 배열, Dictionary 용량 미리. 위치마다 List는 남김. 정점 19,760개 메시 1회 5.3ms (가져오기 · 외벽 합칠 때만 불림).
- [x] C7 `RestTrash` 풀 (작은 `ObjectPool`, `CargoPool` 방식).
  - 적용(2026-12-12): 모델 → `Stack<RestTrash>` 정적 풀, 쓰레기통에 버리면 `Release`(끄고 넣음), `Spawn`이 꺼내 다시 씀. Play: 버린 쓰레기가 같은 ID로 다시 나옴.
- [x] C8 `SiteExpansion.MovePadToPiggy`는 저금통이 움직였을 때만.
  - 적용(2026-12-12): 계산한 자리가 지금 자리와 같으면 `position`을 안 씀. 측정 세이브는 확장이 끝나 발판이 없어 Play 확인 못 함.

### V — 줌아웃 정점 연구 (2026-12-12, 측정만)

조건: 에디터 · Mobile 렌더 에셋(그림자 · 깊이 텍스처 꺼짐) · 최대 줌아웃(`ZoomOutView`) · 시간 멈춤 · 알바 35명 지금 세이브. 메인 카메라만 = Batches 351 · **정점 49만** (외곽선 다 빼도 48.6만 — 외곽선은 이미 꺼짐. 1.2i의 25만보다 큰 건 세이브가 커져서).

화면 안 렌더러 511개 정점 순위:

| 묶음 | 정점 | 비율 | 메모 |
|---|---|---|---|
| 바닥 (모듈 `FloorArt_*` · 배경 판 · 방 `RoomFloor`) | 약 21.8만 | 45% | 도로 `FloorArt_M_PropFloor` 11.4만(BgRoad 11 · BgParking 6), 사이트 `FloorArt_M_P4` 5.8만(20), 배경 판 `BgFloorFar` 3만, 방 1.6만 |
| 선반 (`Shelf_*_1_Flat` + `*_Shelf`, 한 칸 = 두 메시 약 1,720) | 약 8.3만 | 17% | 중복 아님(틀 · 판), 아트 LOD 필요 |
| 캐릭터 (`CombinedSkin` 35 + 기타) | 6.3만 | 13% | 1명 약 1,700 |
| 나무 `tree_L` (청크 9) | 3.2만 | 7% | |
| 하차 · 상차 존 `Box_Interaction` 8 | 6,400 | | 1개 798 |
| 방 간판 리벳 `Sphere` 10 | 5,150 | | 유니티 기본 구 515정점 |

바닥 타일이 상자 모양이라 이어 붙이면 안 보이는 옆면이 정점의 대부분: `Floor_store` 20정점 중 윗면 4, `floor_road1` 82 중 4, `floor_road7` 20 중 4, `floor_road3` 40 중 16. 화면 안 바닥 모듈 42개 = 18.6만 → **윗면만 3.4만 (−82%)**. 도로 · 주차장이 2차 V2(`SiteBackground.SimplifyForFar`)에서 빠진 이유 = 차선 타일(`floor_road2~5`) 윗면이 팔레트 칸 2~3개라 "판 1장"이 안 됨 → 모듈 통째로 원본.

- [x] **V1 줌아웃 바닥 = 윗면 삼각형만** (예상 −15만 · 약 30%): `SimplifyForFar`의 "타일마다 판 1장"을 "타일 윗면 삼각형만(UV 그대로)"으로 넓혀 차선 타일도 받기 + 사이트 모듈 바닥(`FloorArt_M_P4`) · 방 `RoomFloor`에도 같은 멀리용 묶음. 줌아웃 때만 켜므로 가까이 모습(모서리 경사) 그대로.
  - 적용(2026-12-12): 새 `FloorTops`(위를 보는 삼각형만) · `SiteBackground`(차선 타일도) · `ModuleFloor`(사이트 모듈 `FloorFar_*`) · `RoomFloor`(윗면 메시). 같은 조건 정점 49.4만 → **36.4만(−26%)**, Batches 352 → 337, 화면 안 바닥 21.8만 → 7.9만, 메시 메모리 +3MB. 스크린샷 비교: 차선 · 주차선 · 연석 그대로, 주차장 인도의 어두운 줄무늬(타일 옆면)는 줌아웃에서 사라짐.
- [x] V2 (선택) 가려진 옆면은 늘 빼기 — 이웃 타일이 있는 변의 옆면만 지움, 가까이서도 손실 없음. 따라가기 화면 정점도 줄지만 V1보다 복잡.
  - 2026-12-12 M6으로 함: `FloorTops.CullHidden`(밑면 · 묻힌 옆면 · 탄젠트 · uv3) — 합친 바닥 정점 85.7만 → 38.5만, 메시 메모리 154 → 76MB, 따라가기 주차장 프레임 정점 약 24.8만 → 19.5만, 픽셀 차이 13.
- [ ] V3 리벳 `Sphere` → 낮은 다각형(약 −4,500, 모든 시점) — `RoomSignBuilder`.
- [ ] V4 (아트) 선반 · 나무 · 캐릭터 멀리용 낮은 다각형 — 아트 작업이 필요, 사용자 결정.

### M — 메모리 · 에셋 (사용자 확인 뒤)

- [ ] M1 Firebase를 Android 빌드에서 뺄지 결정 (4장 결정 2) → 빼면 `APC_FIREBASE` 정의 · 패키지 · `AndroidResolverDependencies` 정리.
- [ ] M2 안 쓰는 tga 5개 · `UI_module.png` · `TmoneyRoundWindRegular SDF` 지우기, 문서용 큰 그림 · 스크린샷 `Assets` 밖으로.
- [ ] M3 `M_Char_worker_mushroom` 텍스처 확인(버그면 고침), 같은 그림 아이콘 다시 굽기.
- [ ] M4 `Resources`의 큰 UI 그림 실제 크기로.
- [ ] M5 `PerformanceHUD` · `FpsCounter`의 `targetFPS` 기본을 30으로(또는 저장값 없으면 안 건드리기) — 측정 함정 없애기.

## 4. 사용자 결정이 필요한 것

1. **외곽선을 어디까지 줄일지** (R1a 줌아웃 끄기 / R1b Mask 합치기 = 가까이 안쪽 선 포기 / R1c 재질별 끄기). 셋을 같이 할 수도 있다. 추천: 측정(M1) 뒤 **R1a + R1c** 먼저(모습 변화가 줌아웃 · 작은 물체에만), R1b는 외곽선 몫이 그래도 크면.
2. **Firebase(서브 서버)를 Android 빌드에 계속 넣을지** — 메인이 뒤끝이면 빼는 것이 RAM · 시작 시간에 유리.
3. `M_P4Wall` 외곽선 — 주석(끔)과 실제(켬) 중 어느 쪽이 맞는지.
4. 버섯 코스튬 텍스처가 민트로 연결된 것이 의도인지.
5. 지울 파일 목록(1.7) 지워도 되는지.

## 5. 순서 제안

M0 · M1 · M2 측정 → (결정 1) R1 → R2 → C1 · C2 → 다시 M0 조건으로 측정 · `Optimization.md`에 1.2i(3차)로 기록 → C3~C8 · R3 → M(에셋) 정리 → 기기 APK 측정(허락 받고 빌드).
