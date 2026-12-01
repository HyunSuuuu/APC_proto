# ECS 준비 — 원리 · 진행 계획 (브랜치 `proto-optimize`)

> 작성 2026-12-01. 근거 수치는 [Optimization.md](Optimization.md) 0장 · 4장.

## 0. 결론 — 프로토타입에서는 **보류** (2026-12-01, 사용자 결정)

- 이유:
  - 기획 알바 수는 2~8명이다(`LevelTable`, Lv.10 이후 공식 `임시`). 200명은 부하 테스트일 뿐이고, ECS는 수백 개 이상일 때 이득이 난다.
  - 알바 0명에서도 이미 33ms다. 지금 병목은 렌더링(드로 · 배경 · 소품)이고, ECS(E1~E4)는 알바 CPU만 줄인다.
  - 알바 판단 로직이 M24~M31로 계속 바뀌는 중이다. 최종 모델 · 애니도 아직 없다(E5).
  - 이 코드는 알파로 옮겨진다. 여기서 깊게 리팩터링하면 두 번 일한다.
- **지금 하는 것**:
  - E0 기준 측정만 한다(리소스와 무관, 진짜 병목 확인).
  - 성능은 Optimization 4장 렌더링 항목(줌아웃 거리, TMP 숨기기, 재질 통일, LOD)을 먼저 한다.
- **알파로 가져갈 것**: 1.4절 준비 규칙 R1~R6. 새로 짜는 코드에 처음부터 적용한다.
- **다시 볼 때**: 기획 알바 수가 수십 명 이상으로 정해지거나, 알파 기기 측정에서 알바 CPU가 병목으로 나올 때 → 3장 E1부터.

---

## 1. 원리

### 1.1 지금 방식 (MonoBehaviour)

- 알바 1명 = GameObject 1개 + 컴포넌트 여러 개. 데이터와 동작이 한 클래스에 같이 있다.
- 알바마다 Update가 따로 불린다. 알바 1명에 매 프레임 도는 함수가 6개(`StaffWorker.Update` · `Interactor.Update` · `CarryStack.LateUpdate` · `CharacterAnimator.LateUpdate` · `StressGauge.LateUpdate` · `HeadGaugeBar.LateUpdate`) → **200명이면 1200번**. 한 번마다 엔진(C++) → 스크립트(C#) 건너오는 비용이 붙는다.
- 객체가 힙 여기저기 흩어져 있어, 200명을 돌면 CPU 캐시가 계속 빗나간다(캐시 미스). 같은 일을 하는데 메모리 기다리는 시간이 길다.

### 1.2 ECS 방식

| 말 | 뜻 | 우리 게임 예 |
|---|---|---|
| **Entity** | 번호(ID)일 뿐. 데이터도 동작도 없음 | 알바 17번 |
| **Component** | 데이터만 있는 `struct` (`IComponentData`) | `Position`, `Speed`, `PathCursor`, `Phase`, `ThinkTimer` |
| **System** | 특정 컴포넌트 조합을 가진 엔티티 **전부를 한 루프에서** 처리 | 이동 시스템 = `Position + Speed + Path`를 가진 모두를 한 번에 |

빨라지는 이유 세 가지:

1. **연속 메모리 (Archetype · Chunk)** — 같은 컴포넌트 조합끼리 16KB 덩어리에 배열로 붙어 있다. 200명 위치가 메모리에 나란히 있으니 캐시 한 번에 여러 명을 읽는다.
2. **Burst** — `struct` · 고정 배열만 쓰는 코드를 네이티브 기계어(SIMD 포함)로 컴파일. 보통 C#보다 수 배~수십 배.
3. **Job System** — 루프를 여러 코어에 나눈다. 저사양 MTK도 코어는 8개인데 지금은 메인 스레드 하나만 바쁘다.

(+ 렌더: **Entities Graphics**가 같은 메시 · 재질을 인스턴싱으로 묶어 드로를 줄인다 — 우리 두 번째 병목.)

### 1.3 대가 (ECS로 못 가져가는 것)

- **관리형 참조 금지** — Burst 코드 안에서 `class`, `Transform`, `List<T>`, `Dictionary`, `string`, R3 `ReactiveProperty` 못 씀. 참조는 **정수 ID**, 목록은 `NativeArray` · `DynamicBuffer`, 정적 데이터는 `BlobAsset`.
- **구조 변경이 비싸다** — 컴포넌트를 붙이고 떼면 엔티티가 다른 덩어리로 이사한다. 상태는 값(`Phase` enum)이나 Enableable 컴포넌트로 바꾼다.
- **분기 많은 로직은 이득이 적다** — Burst는 같은 계산을 많이 반복할 때 빛난다. 우리 `Think`(존 고르기 · 예약 · 직무별 예외)는 분기 덩어리라 통째로 옮기면 손해 볼 수 있다.
- **애니메이션** — Entities에는 스킨 애니 시스템이 기본으로 없다(Animator는 GameObject 쪽). 알바 애니를 ECS로 그리려면 버텍스 애니 텍스처(VAT) 같은 별도 방식이 필요.

### 1.4 그래서 "준비"란

ECS 자체가 아니라 **ECS의 모양**을 먼저 만드는 것. 이 모양은 Entities 없이도 빨라진다.

| 준비 규칙 | 지금 코드에서 | ECS로 갈 때 |
|---|---|---|
| R1. **한 곳에서 전원 Tick** — 알바마다 Update 금지 | 매니저 하나가 `for` 루프 (`NavCrowd.Tick`이 이미 이 모양) | 그대로 System이 됨 |
| R2. **데이터는 struct 배열 (SoA)** | `class Agent` → `struct` + `NativeArray` | 그대로 Component |
| R3. **참조 대신 정수 ID** | 존 · 품목 · 트럭을 번호로 | Entity · Blob 인덱스 |
| R4. **판단 3단 분리**: 읽기(스냅샷) → 계산(순수 함수) → 적용(명령) | 계산 부분만 static 순수 함수로 | 계산 = Burst Job, 적용 = EntityCommandBuffer |
| R5. **상태는 값으로** | `Phase` enum 유지, 컴포넌트 켜고 끄기 대신 | Enableable 컴포넌트 |
| R6. **Burst · Jobs · Collections · Mathematics 먼저** | Entities 없이 이 4개만으로 R1~R4 코드를 Burst Job으로 | 같은 Job을 System 안에서 호출 |

---

## 2. 우리 게임에 적용할 곳 (측정 근거)

- 측정(Optimization 0장): 알바 200명 최대 줌아웃 **CPU 407ms** · 판단 ×4 → 195ms · 판단 0 → **131ms**. 병목 = ① 알바 판단(Think) ② 드로 수.
- 판단 0인데 남는 **131ms의 내역이 아직 없다** → 이걸 모르고 ECS부터 하면 엉뚱한 곳을 고칠 수 있다. **E0이 먼저.**

| 대상 | 지금 | ECS 적합도 | 이유 |
|---|---|---|---|
| 이동 `NavCrowd` | 이미 한 Tick에서 전원 (클래스 + List) | ★★★ 첫 대상 | 같은 계산 반복, 분기 적음. struct 배열 + Burst Job + `TransformAccessArray`로 Transform 쓰기까지 병렬 |
| 알바별 Update 6개 | 1200번/프레임 (200명) | ★★★ (R1만으로 이득) | 중앙 루프로 모으면 호출 비용 · `maxThinksPerFrame` 순서 불공정(`StaffWorker.cs:462` shortcut)도 같이 해결 |
| 애니 상태 판정 `CharacterAnimator` | 매 프레임 위치 차이 · `GetComponentInChildren` | ★★ | 속도는 crowd가 이미 앎 → 배열에서 읽고, 상태 바뀐 알바만 `CrossFade` |
| 판단 `Think` 중 **점수 계산** (존 거리 + 몰림 벌점, 대기 자리 후보 거리) | 알바마다 존 목록을 돌며 계산 | ★★ | 존 스냅샷 배열만 있으면 순수 계산 → Burst. 예약 · CarryStack 적용은 메인 스레드에 남김 |
| `Think` 나머지 (예약 · 존 상호작용 · 연출) | 관리형 객체 33곳 참조 | ★ 옮기지 않음 | 분기 · 참조 덩어리. 하이브리드로 GameObject 쪽에 둔다 |
| 알바 렌더 (스킨 · 링 · 블롭 그림자) | 알바마다 드로 | 별도 트랙 | ECS 없이도 인스턴싱 · VAT로 가능. Entities Graphics는 스킨 애니 미지원 |

---

## 3. 진행 계획 (보류 — 0장. E0만 진행)

각 단계는 **동작 변화 없음 → Play 확인 → 측정 → 커밋** 순. 측정은 `TestOne` 씬 알바 200명, 같은 카메라 위치(가까이 20 · 줌아웃 60), Deep Profile 끄고.

| # | 단계 | 할 일 | 완료 기준 | 패키지 |
|---|---|---|---|---|
| **E0** | 기준 측정 | 기기 Profiler 캡처(Development APK, 200명 · 줌아웃 · 시간 멈춤)로 131ms를 시스템별로 쪼갠 표. 에디터에선 `ProfilerMarker` 구간 표(NavMarkers처럼) | ms 표가 Optimization 0장에 들어감 | 없음 |
| **E1** | 중앙 Tick (R1) | `StaffService`(또는 새 `StaffTicker`) 한 루프가 알바 목록 순서대로 `Tick()` 호출 — `StaffWorker` · `Interactor` · `CarryStack` · `CharacterAnimator` · `StressGauge` · `HeadGaugeBar`의 Update를 internal `Tick`으로. 판단 예산은 **돌아가며 시작 위치를 옮겨** 공정하게. 플레이어 것은 그대로 Update | 알바 Update 호출 0, Play 운반 · 상차 · 휴게 정상, 에러 0, E0 대비 ms | 없음 |
| **E2** | 이동 데이터화 (R2 · R6) | `NavCrowd.Agent` class → `struct AgentData`(위치 · 속도 · 다음 점 · 경로 시작/길이 · 멈춤) `NativeArray` + 경로는 공유 `NativeList<float3>` 한 줄(알바별 구간). `Tick` = `IJobParallelFor`(Burst) + `IJobParallelForTransform`로 위치 · 회전 쓰기. `Remove` 빈 칸 재사용(지금 shortcut) | `NavMarkers.Move` ms 감소, 길 없음 0, 벨트 설치 Warp 정상 | Burst · Collections · Mathematics (TechStack 2절) |
| **E3** | 애니 판정 데이터화 | `CharacterAnimator`가 위치 차이 대신 crowd 이동 여부를 읽음, `GetComponentInChildren`은 모델 바뀔 때만. 상태 바뀐 알바만 `CrossFade` | 애니 상태 이전과 같음(걷기 · 들기 · 지게차), LateUpdate ms 감소 | 없음 |
| **E4** | 판단 점수 계산 분리 (R3 · R4) | 판단 프레임마다 존 스냅샷 `NativeArray<ZoneSnap>`(존 번호 · 위치 · 직무 · 남은 일 · 몰린 수) 한 번 만들기 → 존 점수 · 대기 자리 후보 거리를 static 순수 함수로 → Burst Job. 결과(존 번호)를 메인 스레드가 예약 · 적용 | 같은 시드로 고른 존이 이전과 같음(자체 검사 assert), Think ms 감소 | (E2와 같음) |
| **E5** | 알바 렌더 (드로) | 링 · 블롭 그림자 `RenderMeshInstanced` 안 그려진 원인부터, 스킨은 합치기 유지 · VAT 검토 | 200명 화면 드로 수 감소 | 없음 |
| **E6** | **Entities 도입 판단** | E1~E5 뒤 기기 200명 줌아웃이 아직 33ms를 넘으면: 알바 = Entity(위치 · 이동 · 판단 데이터) + 겉모습 GameObject(Animator) 하이브리드 시험 브랜치. 넘지 않으면 **도입 안 함** | 결정 기록(GDD 18 또는 이 문서) | (조건부) Entities |

순서 이유: E0 없이는 효과를 증명 못 함 → E1은 위험 적고 E2~E4의 바닥 → E2는 이미 ECS 모양이라 가장 싸게 Burst 효과를 확인 → E4는 가장 어려움(판단 결과가 바뀌면 안 됨).

---

## 4. 확인 필요

- 실제 서비스의 최대 알바 수 (Lv.10 이후 공식의 상한) — 수십 명 이상이면 보류 결론을 다시 본다.
- E0의 기기 측정은 APK 빌드가 필요 — 빌드는 요청할 때만.
- Unity 6000.3에 맞는 Burst · Collections 버전 (패키지 매니저에서 확인), Entities를 쓴다면 Entities · Entities Graphics 버전과 URP 17.3 / 저사양 MTK Vulkan 지원 여부.
- E1에서 알바가 꺼질 때(퇴근 `SetActive(false)`) · 해고 `Destroy` 때 중앙 목록에서 빠지는 시점 — 지금은 Unity가 꺼진 오브젝트 Update를 알아서 안 부름.
- E4 스냅샷 주기: 매 프레임 vs 판단이 있는 프레임만 (존 수 약 190이라 매 프레임도 싸 보이지만 E0 수치로 결정).
