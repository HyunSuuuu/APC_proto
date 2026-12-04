# 렌더링 원인 가르기 (트럭 rig · 배치 · Present 스파이크) 계획

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** `GfxDeviceD3D12.WaitForLastPresentation` 스파이크와 Batches 약 1,000~1,200이 **트럭 애니(rig)** 때문인지, **트럭 렌더러 수** 때문인지, **에디터 · Present 대기** 같은 다른 원인인지를 A/B 측정으로 가른다.

**Architecture:** 브랜치 `rendering-test`, 씬 `Assets/Scenes/RenderingTest.unity`(Game 씬 복사본 + Static 실험)에서만 잰다. 트럭은 코드 한 곳(`TruckRig`)에 디버그용 static 모드 하나를 두고, RenderingTest 씬에만 놓는 `RenderingProbe` 컴포넌트가 Awake에서 그 모드를 정한다. 모드마다 Play를 따로 해서 같은 조건으로 잰다 (런타임 토글 없음 — 디버그 IMGUI 창 자체가 2.3ms를 먹으므로 측정 중에는 닫아 둔다, Optimization.md 3절).

**Tech Stack:** Unity 6000.3.26f1 · URP(SRP Batcher 켬, Dynamic Batching 끔, GPU Resident Drawer 끔, 메인 라이트 그림자 끔) · D3D12(에디터)

**Spec:** 이 대화의 사용자 요청 + `Assets/Document/Optimization.md` 1.2 · 2 · 3절

## Global Constraints

- Game 씬은 건드리지 않는다. 실험은 RenderingTest 씬에서만 (Game 씬에서는 Static 실험을 되돌려 둠, 2026-12-04).
- 측정 중: Deep Profile 끔, 디버그 창(F2 · DEBUG) 닫음, Scene 뷰 닫음, Game 뷰 Stats · Gizmos 끔.
- APK · PC 빌드는 **사용자가 시킬 때만** (Task 4의 빌드 단계는 허락 받고 진행).
- 트럭 디버그 모드는 기본값 `Normal`이어야 한다 — Game 씬 · 빌드 동작이 바뀌면 안 된다.

## 지금까지 확인된 사실 (2026-12-04)

- 트럭 "rig" = **Animator 애니가 아니라 코드**(`Logistics/TruckRig.cs`): 문 2개 · 바퀴를 `LateUpdate`에서 `localRotation`으로 돌린다. 스킨 메시 아님(fbx에 Skin · Deformer 없음).
- 트럭 fbx(`Art/Model/Prop/*_Truck.fbx`)는 Rig = **Generic**(`animationType: 2`)이지만 **Play 중 트럭 모델에 Animator 0개** (Task 1 확인) → 트럭에 Animator 애니는 없다.
- 트럭 1대 = 렌더러 6개(모델 5 + 번호 글자 `CountLabel` 1) · 정점 약 5,400. **화면 트럭 2~5대 ≈ 렌더러 12~30개, 씬 전체 켜진 렌더러 1,318개** (Task 1, RenderingTest 시작 세이브) → 트럭은 Batches의 몇 %뿐일 것.
- 프리팹 기본 모델은 큐브가 아니라 `Prop_old/Truck.fbx`이고 첫 `SetModel`에서 지워진다 → `Plain`은 코드로 만든 큐브 1개(M_Prop)로 바꾼다.
- Static은 SRP Batcher가 켜져 있으면 Batches를 거의 못 줄인다 (2026-11-30 배경 측정: 126 → 126). SRP Batcher는 **SetPass**를 줄이지 Batches를 줄이지 않는다. 그래서 1,200 → 900에 그친 것과 맞는다.
- Static을 켜면 정적 배칭이 메시를 합쳐 위치를 굳힌다 → 모듈을 옮겨도 `Parking`이 따라오지 않는 것은 이것 때문 (Optimization.md 2절 "정적 배칭 · Static 쓰지 않음").
- `MaterialPropertyBlock`을 쓰는 렌더러(상자 `Cargo` · 알바 `StaffWorker` · 황금 트럭 · 선반 아이콘 · 벨트)는 SRP Batcher에서 빠져 하나씩 그려진다 — 같은 물체가 많아도 Batches가 안 줄어드는 유력 후보.

## Review Focus

1. 모드 `Plain`에서 트럭이 문 열림을 기다리다 멈추는 것 — `DoorsOpen`이 참이 돼야 하차 · 상차가 진행된다 (Task 1 Step 4에서 하차 1회 완료 확인).
2. 모드 `NoRig`에서 문이 열린 채 떠나거나 닫힌 채 하차하는 것 — 문은 즉시 목표 각도로 붙고 `DoorsOpen` · `DoorsClosed`가 그대로 동작해야 한다.
3. 풀에서 다시 나온 트럭 — 모드가 `Plain`이면 두 번째 운행에도 큐브 모델 그대로여야 한다.
4. Game 씬 — `RenderingProbe`가 없으면 모드 `Normal`, 기존과 같아야 한다.
5. 측정 조건 차이 — 모드끼리 트럭 수 · 카메라 위치 · 게임 속도가 다르면 비교 무효. 측정 표에 트럭 수를 같이 적는다.

---

### Task 1: 트럭 디버그 모드 + RenderingProbe — 완료 2026-12-04 (커밋 전)

**Files:**
- Modify: `Assets/Scripts/Logistics/TruckRig.cs` (`SetModel`, `CreateModel`, `LateUpdate`)
- Create: `Assets/Scripts/Debugging/RenderingProbe.cs`
- Modify: `Assets/Scenes/RenderingTest.unity` (빈 GameObject `RenderingProbe` 추가 — Unity 에디터에서)

**Interfaces:**
- Produces: `public enum TruckRig.DebugMode { Normal, NoRig, Plain, Hidden }`, `public static TruckRig.DebugMode TruckRig.DebugView` (기본 `Normal`)
- Produces: `RenderingProbe` — `[SerializeField] TruckRig.DebugMode truckMode`, `Awake()`에서 `TruckRig.DebugView = truckMode`, `OnDestroy()`에서 `Normal`로 되돌림

모드 뜻:

| 모드 | 모델 | 문 · 바퀴 | Animator | 렌더러 |
|---|---|---|---|---|
| `Normal` | 색 트럭 fbx | 매 프레임 돌림 | 있음 | 켬 |
| `NoRig` | 색 트럭 fbx | 바퀴 안 돌림, 문은 목표 각도로 즉시 | `CreateModel`에서 `Destroy` | 켬 |
| `Plain` | 큐브 1개 (`PlainTemplate`, 2.5 × 3 × 7m, M_Prop) | 부품 없음 | 없음 | 켬 |
| `Hidden` | 색 트럭 fbx | `Normal`과 같음 | 있음 | 모델만 `forceRenderingOff = true` (번호 글자는 남음) |

- [x] **Step 1: `TruckRig`에 모드 추가** — `NoRig` · `Plain` · `Hidden`일 때만 다르게, `Normal`은 지금 코드 그대로.
  - `SetModel`: `Debug == Plain`이면 모델을 바꾸지 않고, 아직 묶인 모델이 없을 때만 `Bind(modelRoot.childCount > 0 ? modelRoot.GetChild(0).gameObject : gameObject)` 후 return (안 묶으면 `LateUpdate`가 `model == null`로 빠져 문이 영영 안 열림 → 하차가 멈춤).
  - `CreateModel`: `NoRig`면 만든 모델의 `Animator`를 모두 `Destroy`. `Hidden`이면 모든 `Renderer.forceRenderingOff = true`.
  - `LateUpdate`: `NoRig`면 바퀴 계산을 건너뛰고 `door = doorTarget; ApplyDoors();`(값이 바뀔 때만).
- [x] **Step 2: `RenderingProbe.cs` 작성** (위 Interfaces 그대로, 10줄 안팎). `namespace APC.Debugging`.
- [x] **Step 3: RenderingTest 씬에 `RenderingProbe` 오브젝트 추가 후 저장.** Game 씬에는 넣지 않는다.
- [x] **Step 4: Play 확인** — 모드 4개 각각: 하차 트럭 1대 · 상차 트럭 1대가 주차 → 하차/상차 → 출발까지 끝나는지. 기대: 4개 모두 멈추지 않음. `Plain`은 큐브 트럭, `Hidden`은 트럭이 안 보임.
- [x] **Step 5: `Normal` Play에서 트럭 1대 선택 → 모델 루트에 `Animator`가 있는지 Inspector로 확인**해 측정 표 머리에 적는다.
- [ ] **Step 6: 커밋** — `TruckRig.cs`, `RenderingProbe.cs(.meta)`, `RenderingTest.unity(.meta)`.

### Task 2: 같은 조건으로 4모드 측정 — 완료 2026-12-04 (결과 Optimization.md 1.2d)

**Files:**
- Modify: `Assets/Document/Optimization.md` (0절 아래 또는 1.2c에 결과 표 한 개)

- [x] **Step 1: 측정 조건 고정** — RenderingTest, 세이브 같은 것(측정 전 세이브 파일 백업 → 매 모드 같은 세이브로 시작), 게임 속도 ×1, 카메라 = 하차 · 상차 구역이 보이는 기본 줌 1곳 + 최대 줌아웃 1곳.
- [x] **Step 2 (바뀜: Profiler 창 대신 `RenderingProbe`의 ProfilerRecorder 자동 측정 — 창 부하 없이 같은 방식으로 4번)** ~~Profiler를 `Standalone Process`로 연다~~ (Window › Analysis › Profiler 대신 "Profiler (Standalone Process)") — 에디터 자체 부하가 같은 프로세스 기록에 섞이지 않게.
- [x] **Step 3: 모드마다 Play 60초 대기 후 600프레임 기록**하고 아래 표를 채운다.

| 모드 | 화면 트럭 수 | Batches | SetPass | Verts | CPU 평균 ms | `WaitForLastPresentation` 10ms 넘는 프레임 수 · 최대 ms | GPU 모듈 Other ms |
|---|---|---|---|---|---|---|---|
| Normal | | | | | | | |
| NoRig | | | | | | | |
| Plain | | | | | | | |
| Hidden | | | | | | | |

- [x] **Step 4: 판정**
  - `NoRig` ≈ `Normal` → 문 · 바퀴 · Animator(애니) 원인 아님.
  - `Plain` · `Hidden`에서 Batches가 (트럭 수 × 약 6)만큼 줄고 스파이크는 그대로 → 트럭은 드로 수에만 기여, 스파이크 원인 아님.
  - `Hidden`에서도 스파이크가 그대로 → 트럭 무관 → Task 3 · 4로.
  - `Hidden`에서 스파이크가 사라짐 → 트럭 메시(정점 5,400 × 대수)가 원인 → 저폴리 / LOD가 해결책(별도 작업).
- [x] **Step 5: 결과 표를 `Optimization.md`에 적고 커밋.**


**결과 요약**: Batches 492 / 492 / 475 / 471, 스파이크(10ms 초과) 2 / 1 / 2 / 1 — 트럭 · 애니 원인 아님. Present 대기 = 전부 `WaitForGPU`. 단 Lv.1 세이브 · 최대 줌아웃이라 사용자 화면(1,200 Batches)과 조건이 다름.

### Task 3: Batches가 왜 안 줄어드는지 (Frame Debugger) — 완료 2026-12-04 (결과 Optimization.md 1.2e)

- [x] **Step 1: `Normal` 모드, Task 2와 같은 카메라에서 Window › Analysis › Frame Debugger 켬.**
- [x] **Step 2: `RenderLoop.Draw` 아래 `SRP Batch` 항목의 "Why this draw call can't be batched with the previous one"을 모아 상위 원인 5개와 드로 수를 적는다.** 기대 후보: "MaterialPropertyBlock" (상자 · 알바 · 황금 트럭), "different material"(fbx 내장 재질), 외곽선 3패스, TMP 글자.
- [x] **Step 3: 물체 종류별 드로 수**(상자 · 알바 · 트럭 · 선반 · 모듈 소품 · 바닥 · UI)를 표로 `Optimization.md` 1.2c에 붙인다.
- [x] **Step 4: Static 비교** — RenderingTest(Static 켬) vs Game(Static 끔)을 같은 카메라로 Batches만 비교해 적는다. Static은 Parking 버그 때문에 쓰지 않는 것이 기본. 차이가 크면 "움직이지 않는 것(배경 · 도로)만 Batching Static" 또는 `CombineTiles` 방식 확대를 따로 검토 (여기서 고치지 않음).

**결과 요약** (Frame Debugger는 SRP Batch 단위라 원인 문구가 안 나와, 화면 안 렌더러를 모듈 · 이름 · 재질로 셈):
- 화면 드로 691 중 432 = 사무실 · 사장실 · 인사실 바닥 타일. `Floor.fbx` Read/Write 꺼짐 → `ModuleFloor.Combine`이 건너뜀. **켜서 고침**: Game 씬 Batches 1,364 → 501 (Static 켠 RenderingTest 506과 같음, Parking 버그 없음).
- 에디터는 PC 렌더 에셋(SSAO · Depth-Normal 프리패스 · CopyColor) → 같은 화면 Mobile 에셋이면 Batches 285 · 정점 절반. GPU "Other" 스파이크 후보.
- `MaterialPropertyBlock` 렌더러는 화면에 3개뿐(Lv.1 세이브) — 이 조건에서는 원인 아님.

### Task 4: `WaitForLastPresentation` 스파이크가 에디터 탓인지 — Step 1 · 2 완료 2026-12-04 (결과 Optimization.md 1.2f)

- [x] **Step 1: Task 2 `Normal` 기록에서 Timeline 뷰로 스파이크 프레임 1개를 열어 Render Thread의 `Gfx.PresentFrame` · `Gfx.WaitForPresentOnGfxThread` 길이와 Main Thread `EditorLoop` 길이를 적는다.** `EditorLoop`가 같이 튀면 에디터 원인 (Optimization.md 3절: 에디터 스파이크는 게임 문제 아님).
- [x] **Step 2 (바뀜: VSync 대신 PC ↔ Mobile 렌더 에셋 · Profiler 창 열고 닫기 A/B): Game 뷰 VSync 끔 · Play Focused로 다시 600프레임.** 스파이크 수가 줄면 Present/VSync 대기.
- [ ] **Step 3 (사용자 허락 후): PC Development 빌드(Autoconnect Profiler)로 `Normal` 600프레임.** 빌드에서 스파이크가 없으면 에디터 전용 문제로 닫는다. 있으면 기기(APK)로 확인 — 역시 허락 후.
- [ ] **Step 4: 결론 한 줄을 `Optimization.md` 3절에 추가하고 CheckList 인수인계를 갱신, 커밋.**

**결과 요약**: 같은 화면 GPU PC 에셋 29.7ms · Mobile 10.0ms, 게임 CPU 2.3ms. 에디터 스파이크 = PC 에셋(SSAO · 프리패스)의 GPU 대기. 잦은 스파이크는 재현 안 됨. Static은 사용자 결정으로 안 씀(바닥 · 안 오브젝트 모두 회전) — RenderingTest에서도 뺌. Step 3(PC 빌드)은 **안 함 (사용자 2026-12-04)**.
