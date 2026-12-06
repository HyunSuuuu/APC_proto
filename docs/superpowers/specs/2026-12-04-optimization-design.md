# 최적화 2차 — 빛 없는 셰이더 · 정점 · 메모리 · 드로 · 교대 (설계)

> 작성 2026-12-04. 조사 근거는 이 문서 2장(에디터 측정, 사용자 세이브 Lv.1, 저장 막고 잼). 앞선 최적화는 [Optimization.md](../../../Assets/Document/Optimization.md).

## 1. 왜 · 목표

- **왜**: RAM **6GB** 저사양 Android(테스트 기기 MTK · 720×1612)에서도 넉넉히 돌아야 한다. 30fps 고정이라 CPU · GPU 모두 33ms 안에 여유가 있어야 하고, 메모리는 다른 앱이 있어도 쫓겨나지 않을 만큼 작아야 한다.
- **목표**
  1. 월드 물체가 **게임 라이트에 의존하지 않는다** — 색은 텍스처(팔레트 UV)에서 정해지고, 방향에 따른 밝기는 UV(팔레트 셰이딩)나 고정 계산으로 낸다. 시간대 · 파산 색도 빛 · 후처리 없이 셰이더 안에서.
  2. 최대 줌아웃 화면 정점 94만 → **30만 이하** `임시`.
  3. 런타임 메시 메모리 약 120MB → **절반 이하** `임시`.
  4. 드로: 벽 · 저금통 · 알바 부속을 묶어 최대 줌아웃 Batches 374 → **250 이하** `임시`.
  5. 파트 교대 때 출근 · 퇴근이 겹치는 몇 초 동안 CPU가 평소와 비슷하게.
- **비목표**: 게임 규칙 · 수치 변경, 새 텍스처 · 라이트맵 · 아틀라스(LightBaking.md 11절 규칙 유지), ECS 전환(ECS_준비.md — 보류 유지), 카메라 최대 거리 변경.
- **반목표 (이러면 실패)**: 가까이서 보는 모습이 눈에 띄게 달라짐, 밤 · 파산 때 어떤 물체만 혼자 밝게 보임, 모듈 회전 · 재배치 · 해금 뒤 합친 메시가 안 따라옴, 새 기능(타일 배치 등)이 합치기 · 컷아웃 신호를 놓침.

## 2. 조사 결과 (2026-12-04, 에디터 · Mobile 렌더 에셋)

| 항목 | 지금 | 비고 |
|---|---|---|
| 최대 줌아웃(60m) 화면 | Batches 374 · SetPass 60 · 정점 93.7만 · 삼각형 68.7만 | 알바 20명 |
| 그중 배경 | 렌더러 33(합친 묶음) · **정점 71만 (76%)** | 잔디 칸 1개 = 17,954 (바닥 타일 144 × 56 = 8,064 + 튤립 3 × 1,074 + 데이지 3 × 1,790 + 풀 · 나무) |
| 벽 | 1m 조각마다 렌더러, 화면 67드로 | 반투명(WallFade)은 꺼져 있음 → 합쳐도 잃는 것 없음 |
| 저금통 | 지폐 93장 = 렌더러 93 · 정점 100,756 | 3층을 켜고 끄는 방식(`PiggyBankView`) |
| 팔레트 셰이딩 `_Flat` 메시 | 삼각형마다 꼭짓점 3개 → 합계 186,960 | 위치 · 노멀 · UV 같은 꼭짓점 공유 시 87,412 (−53%) |
| 런타임 메시 메모리 | `BgMerged` 48개 87.5MB + 모듈 바닥 합친 메시 81개 33.2MB | 모두 Read/Write(CPU 사본 유지). 배경은 원본 + 합친 것 둘 다 보유(줌에 따라 바꿔 켬) |
| 팔레트 셰이딩 에셋 | 672개 20.4MB | 저금통 지폐는 같은 모양을 93번 따로 펼침 |
| 텍스처 (Android ASTC 6×6) | 빌드 씬 의존 약 12MB | 큰 몫은 TMP 글꼴 4096² × 2 = 32MB |
| 재질 | 화면 재질 칸 약 90%가 URP Lit(PBR) | 언릿은 팔레트 소품 29종(`M_PropUnlit`)뿐, 배경 장식은 fbx 내장 재질 · 3ds Max 셰이더 그래프 |
| 시간대 · 파산 색 | `DayTint` 전체 화면 후처리 (Mobile 렌더러 Full Screen Pass, 깊이 요구 → 깊이 복사 + 화면 색 복사 + 1패스) | 빛은 이미 안 씀. GPU 몫은 에디터 몫에 묻혀 못 잼 |
| 매 프레임 스크립트 | 콜백 가진 스크립트 57개, Lv.1 켜진 인스턴스 71 · PlayerLoop 평균 2.4ms · 게임 GC 약 1.2KB/프레임 | 작은 것: `StressGauge` 매 프레임 자식 SetActive, `SiteWalls.LateUpdate` 전체 순회, `SiteExpansion.Update` 문자열, 떠오르는 글자 TMP `AddComponent` |
| 파트 교대 (알바 40명: 20 퇴근 + 20 출근) | 교대 프레임 `EndPart` 5.2ms + UI 갱신, 겹치는 4~6초 PlayerLoop 2.8 → 4.3~5.0ms(+50~70%), 끝난 뒤 3.7ms | 퇴근 알바가 출구까지 걷는 동안 판단 · 애니 · 그리기 전부, 출근은 한 프레임에 전원 |

## 3. 방식 (고른 것 · 이유)

| 결정 | 고른 것 (사용자 2026-12-04) | 버린 것 · 이유 |
|---|---|---|
| 시간대 · 파산 색 | **셰이더 안으로** — 모든 월드 셰이더가 같은 함수로 색을 곱하고 `DayTint` 후처리 · 깊이 텍스처 · 방향광을 없앤다 | 후처리 유지: 작업은 작지만 전체 화면 3패스(깊이 · 색 복사 포함)가 남는다 |
| 정점 | **멀리선 같게** — 꼭짓점 공유(모습 같음) + 배경 타일을 코드로 단순 판 + 줌아웃 때 꽃 숨김 + 저금통 층별 합치기 | 모습 그대로만: 배경 71만이 거의 안 줄어듦 / 모델 교체: 아트 작업이 필요해 이번엔 뺌 |
| 묶어 그리기 | **메시 합치기 확장** — 바닥 · 배경에 쓰는 런타임 합치기를 벽 · 저금통에, 움직이는 작은 판(그림자 · 링)은 매 프레임 한 메시로 | GPU Resident Drawer: Forward+ 전환 · 커스텀 셰이더 DOTS 인스턴싱 필요, 저사양 MTK 이득 불확실, 합친 메시엔 효과 없음 |

## 4. 설계

### 4.1 빛 없는 셰이더 (목표 1)

- **새 셰이더 `APC/Flat`** (언릿, SRP Batcher 호환, 인스턴싱 없음): `_BaseMap`(팔레트) × `_BaseColor` → `ApplyDayTint` → 출력. 키워드(셰이더 변형 최소):
  - `_WALL_CUTOUT` — `WallCutout.hlsl`의 `WallCutoutClip` (지금 `APC/WallCutout` Lit 복사본을 대신)
  - `_WALL_GRADIENT` — 지금 벽 안쪽 면 그라데이션 그대로
  - `_FACE_TONE` — 팔레트 셰이딩이 안 된 물체용: 월드 노멀을 카메라 yaw로 돌려 윗면 1.0 · 왼쪽 0.82 · 오른쪽 0.64 `임시`(팔레트 셰이딩과 같은 값)를 곱한다. 빛이 아니라 고정 계산. 둥근 모델(나무 · 화분 — 팔레트 셰이딩 제외 확정)도 이것으로
  - 투명(`M_PropFade` 대체) 변형은 지금 반투명이 꺼져 있으므로 **만들지 않는다**(켤 때 추가)
- **`APC_DayTint.hlsl`** (새 공용 파일): `DayTint.shader`의 계산(실내 마스크 점 샘플 + 밤 문 빛 8개)을 `half3 ApplyDayTint(half3 color, float3 positionWS)`로 옮긴다. 전역 값 이름은 그대로(`_DayExteriorShade` · `_DayInteriorShade` · `_DayInteriorMask` · `_DoorLights` …) → `DayLighting.cs`는 고치지 않는다. 파산 배율도 지금처럼 `_DayInteriorShade`에 들어 있다.
- **같은 함수를 넣을 셰이더**: `APC/Flat`, `APC/Toon`(캐릭터), 파티클(새 `APC/ParticleFlat` — URP Particles Unlit 대체, 알파 · 가산 둘), 블롭 · 구운 그림자는 곱하기라 아래 색이 이미 어두워져 **고치지 않음**. TMP 3D 글자 · 스트레스 막대는 **넣지 않음**(밤에도 밝게, 9장 2).
- **툰**: `GetMainLight()` 대신 전역 `_APC_ShadeDir`(카메라와 같이 도는 가상 빛 방향, M38-1)을 쓴다. 넣는 곳은 `CameraRig`(회전할 때) — 방향광이 꺼져도 같은 모습.
- **재질 바꾸기**: URP Lit · Unlit · WallCutout · fbx 내장 재질(배경 장식 `Material #60` · `01 - Default` · 3ds Max 그래프 포함)을 `APC/Flat` 재질 몇 개(`M_Flat` · `M_FlatTone` · `M_FlatWall` · `M_FlatCutout` `임시` 이름)로 매핑. 프리팹은 `PrefabUtility.LoadPrefabContents`로 고친다(덮어쓰기 금지 규칙). fbx 내장 재질은 Import 설정 Remap으로.
- **실행 중 재질을 바꾸는 코드도 맞춘다**: `WallCutout.CutoutCopy`(지금 Lit · 3ds Max 재질 → `APC/WallCutout` 사본) → `APC/Flat` 사본 + `_WALL_CUTOUT` 켜기. `PropPalette`(옛 · 새 팔레트 고르기) · `CharacterToon`(Lit → 툰 사본, 원본 이름 검사) · `ObserveOutline`도 새 셰이더 이름으로 동작하는지 확인.
- **하늘(카메라 배경색)**: 지금은 후처리가 깊이 없는 픽셀에도 실외 색을 곱한다 → `DayLighting`이 카메라 `backgroundColor`에 실외 색을 곱해 넣는다(원래 색은 시작 때 기억).
- **없앨 것**: Mobile · PC 렌더러의 `DayTint` Full Screen Pass(→ 깊이 · 색 복사도 사라짐), 씬 Directional Light의 Light 컴포넌트 끄기(오브젝트는 남겨 `BakedShadows`가 방향만 읽음 — `RenderSettings.sun` 유지), `DayTint.shader` · `M_DayTint.mat`는 마지막에 삭제.
- 셰이더 변형 정리: Lit · WallCutout Lit 복사본이 빠지면 빌드 셰이더 변형 · 크기가 준다(측정해 Optimization.md에).

### 4.2 정점 (목표 2)

- **V1 팔레트 메시 꼭짓점 공유** (`ApcTestTool`): `Flatten`이 삼각형마다 꼭짓점을 따로 만들던 것을 → **위치 · 노멀 · 원래 UV · 회전 4개의 팔레트 UV가 모두 같은 꼭짓점은 하나로**. 모습은 바이트 단위로 같아야 한다(비교 씬 픽셀 비교). [게임 프리팹에 적용]으로 29종 다시 굽기. 예상 186,960 → 약 87,000.
- **V2 배경 잔디 바닥**: `SiteBackground` 묶음을 합칠 때 잔디 타일(`floor_green*`)은 원본 메시를 쓰지 않고 **타일당 판 1장(4정점, 같은 팔레트 UV)**으로 만든다. 타일 무늬가 단색이면 칸당 판 1장. 8,064 → 576 이하 / 칸.
- **V3 줌아웃 때 꽃 숨김**: 줌아웃(`CameraRig.ZoomedOut`)에 쓰는 합친 묶음에서 꽃 장식(튤립 · 데이지 · 풀)을 뺀다. 가까이는 지금처럼 원본(렌더러별 컬링).
- **V4 저금통**: 지폐 93장을 층마다 한 메시로(3개) — 편집기에서 미리 합쳐 프리팹에 넣고 `PiggyBankView`의 `layers`는 그 3개를 켜고 끈다. V1과 같이 하면 정점도 줄어든다.

### 4.3 메모리 (목표 3)

- **M1 합친 메시 CPU 사본 버리기**: `ModuleFloor.Combine` 결과 · `BgMerged`를 만든 뒤 `Mesh.UploadMeshData(true)`. 합친 메시를 다시 읽는 코드가 없는지(콜라이더 · 레이캐스트 · `BakedShadows`는 `DrawRenderer`라 괜찮음) 먼저 grep.
- **M2 배경 이중 보유 정리**: V2 · V3 뒤에 가까이도 합친 것만 써도 되는지 잰다(가까이 Batches · 삼각형). 되면 원본 렌더러를 지운다 — 아니면 둘 다 두고 M1만.
- **M3 TMP 글꼴**: 4096² 두 장(32MB) → 2048²로 다시 굽기(KS X 1001 한글 2,350 + 영숫자 + 게임에서 쓰는 기호). 빠진 글자는 경고 로그로 찾는다. 안 되면 4096 유지하고 확인 필요로.
- **M4 기기 메모리 측정**: Development APK + Memory Profiler 스냅샷(빌드는 사용자가 시킬 때만). 6GB 기기 예산은 측정 뒤 정한다.

### 4.4 드로 (목표 4)

- **D1 벽 합치기**: `SiteWalls`가 벽을 다시 세운 뒤(`OnUnlocked` · `OnMoved` · 레벨) 재질별로 한 메시로 합친다(`ModuleFloor.Combine` 재사용). 컷아웃은 전역 셰이더 값이라 그대로 동작. 반투명은 꺼져 있어 영향 없음 — 다시 켜면 합치기 단위를 변 하나로 줄인다(주석). `BakedShadows`의 `Walls` 컨테이너 유지.
- **D2 저금통**: V4로 93 → 3.
- **D3 알바 블롭 그림자 · 링 · 먼지**: 렌더러마다 그리던 것을 **종류마다 메시 하나**로, 매 프레임 꼭짓점만 다시 쓴다(알바 100명이어도 판 100장 = 400정점). `BlobShadow`는 위치만 내놓고 그리기는 모음 한 곳에서. 먼지 파티클은 측정 뒤 결정.
- 재질 통일(4.1)로 SetPass도 같이 준다.

### 4.5 파트 교대 (목표 5)

- **출근 나눠 켜기**: `StaffService.ApplyDuty`가 출근할 알바를 줄 세우고 프레임마다 N명(2명 `임시`)씩 켠다. 퇴근 처리는 지금처럼 바로.
- **퇴근 알바 가볍게**: 퇴근 중(`leaving`)이면 판단(`Think`) · 일감 · 존 확인을 건너뛰고 길만 따라간다. 애니메이터는 `Cull Update Transforms`.
- 측정으로 확인: 겹치는 시간 PlayerLoop가 교대 전 ±10% 안.

### 4.6 작은 CPU 정리

`StressGauge`(비율 · 보임이 바뀔 때만), `SiteWalls.LateUpdate`(반투명 꺼져 있으면 바로 return), `SiteExpansion.Update` 문자열(바뀔 때만), 떠오르는 글자 TMP 풀링.

## 5. 측정 방법 (매 단계 전 · 후 같은 조건)

- 에디터: 사용자 세이브를 불러오되 **저장 막기**(`GameSave`에 디버그 전용 저장 막기 — 지금은 리플렉션으로 `blocked`), Mobile 렌더 에셋, 알바 40명(디버그 Spawn), 두 시점(따라가기 · 최대 줌아웃 초점 (24, 0, −10)). 기록: Batches · SetPass · 정점 · 런타임 메시 메모리 · PlayerLoop 평균/최대 · GC.
- GPU(4.1 후처리 제거 효과): 에디터는 에디터 GPU 몫에 묻힌다 → Windows Development 빌드(`APC > Build > Windows — RenderingTest (Development)`)에서 비교. **빌드는 사용자가 시킬 때만**.
- 기기: 마지막에 Development APK 한 번(사용자 지시 때) — CPU · 메모리 · 30fps 유지.

## 6. 순서 (효과 ÷ 위험)

1. 측정 기준 고정 (저장 막기 디버그 · 기록 도구) — 작음 → **끝** (`GameSave.DebugBlockSave` · `OptimizationProbe`)
2. M1 CPU 사본 버리기 — 작음 · 메모리 큼 → **끝** (기기 메모리 확인 아직)
3. V1 팔레트 꼭짓점 공유 — 중간 · 모습 같음 → **끝** (199,680 → 108,718)
4. V2 · V3 배경 잔디 판 · 줌아웃 꽃 숨김 → M2 판단 — 중간 · 정점 가장 큼 → **끝** (배경 바닥 544,684 → 29,952, M2는 안 함 — 가까이선 원본 필요)
5. V4 · D2 저금통 층별 합치기 — 작음 → **끝** (렌더러 94 → 7)
6. D1 벽 합치기 — 중간 → **끝** (4.1 뒤에 함, 68 → 9)
7. 4.1 빛 없는 셰이더 · 시간대 셰이더 이동 · DayTint 제거 — 큼 (여러 단계로 나눔: 셰이더 → 재질 매핑 → 툰 · 파티클 → 후처리 · 방향광 제거) → **끝** (GPU 효과는 빌드 · 기기에서)
8. D3 알바 그림자 · 링 한 메시 — 중간 → **끝** (`DecalBatch`, 먼지 파티클은 아직)
9. 4.5 파트 교대 — 작음 → **끝** (2명/프레임 `임시`)
10. 4.6 작은 CPU · M3 글꼴 — 작음 → **끝** (떠오르는 글자 TMP 풀링은 안 함 — 드묾, 글꼴 32 → 16MB)
11. 기기 측정 (사용자 지시 때)

> 진행 (2026-12-05): 1~10 끝, 커밋 안 함. 수치는 [Optimization.md 1.2g](../../../Assets/Document/Optimization.md). 11번(기기)은 사용자 지시 때.

## 7. 건드리는 곳

`Shaders/`(새 `APC_Flat.shader` · `APC_DayTint.hlsl` · `APC_ParticleFlat.shader`, `APC_Toon.shader` 수정, `DayTint.shader` 삭제), `Settings/Mobile_Renderer.asset` · `PC_Renderer.asset`, `Art/Materials/`, 프리팹(모듈 · 소품 · 배경 · 트럭 · 상자), `Editor/ApcTestTool.cs`, `Site/SiteBackground.cs` · `SiteWalls.cs` · `ModuleFloor.cs`, `Economy/PiggyBankView.cs` · `PiggyBankObject.prefab`, `Visuals/BlobShadow.cs`(+ 모음), `Cameras/CameraRig.cs`, `Visuals/WallCutout.cs` · `DayLighting.cs`(하늘색), `Logistics/InboundTruck.cs` · `Data/GoldenTruckConfig.cs`(점광원 삭제), `Staff/StaffService.cs` · `StaffWorker.cs` · `StressGauge.cs`, `Core/GameSave.cs`(디버그 저장 막기), `Fonts/`. 문서: Optimization.md(새 절), TechStack.md(셰이더 · 렌더러 규칙), Wiki.md(새 스크립트 · 셰이더), CheckList.md(새 작업 묶음).

## 8. 빌더에게 맡김 (내 판단으로 정함)

- 재질 이름 · 개수, 셰이더 키워드 이름.
- 배경 잔디를 타일당 판으로 할지 칸당 판으로 할지 — 타일 무늬를 보고 정한다.
- 출근 나눠 켜기 N, 퇴근 알바에서 끌 항목의 세부.
- 글꼴 아틀라스 크기(2048 안 들어가면 그대로 두고 보고).

## 9. 사용자 결정 (2026-12-04)

1. **황금 트럭 점광원 → 뺀다** `확정`: 점광원(`InboundTruck.goldenLight` · `GoldenTruckConfig.LightIntensity` · 깜빡임)을 지우고 트럭 자체 반짝임 연출만 남긴다. 추가 광원이 0이 되므로 렌더 에셋 추가 광원도 끈다.
2. **밤 범위 → 정보는 밝게** `확정`: 3D 글자(선반 · 상자 숫자) · 스트레스 막대는 밤에도 밝게(TMP · 스프라이트 셰이더 그대로). 바닥 표시(방향 `M_FacingIndicator` · 트럭 대기 자리 `M_TruckWaitSlot`)는 `APC/Flat`으로 다른 물체처럼 어둡게.
3. **퇴근 연출 → 걸어 나가기 유지** `확정`: 출구까지 걷되 퇴근 중엔 판단 · 일감 찾기를 끄고 길만 따라간다(4.5).

4. **DayTint 후처리 제거 시점 → 4.1 셰이더 작업 때 같이** `확정` (2026-12-05): 그 전까지 Mobile 렌더러 `DayTint` 피처 · 깊이 · 색 복사는 남는다. 목표 상태 = Mobile 렌더러 피처 없음 · 깊이 텍스처 끔.
5. **시점 회전 때 구운 그림자 → 다시 굽기 1번** `확정` (2026-12-05): 빛이 카메라와 같이 돌아 회전마다 다시 굽는다(4방향 미리 굽기는 안 함). `BakedShadows`가 회전 때 `BakeNextFrame`(전엔 3번) — 적용함.
6. **트럭에도 블롭 그림자** `확정` (2026-12-05): `TruckRig`가 차체 크기 타원 블롭 + 모델을 굽기에서 뺌 — 적용함. 든 상자(머리 위 스택)는 캐릭터 블롭과 겹쳐 **따로 달지 않는다** `확정`.
7. **블롭 그림자는 앞으로 켠다** `확정` (2026-12-05): 기본 숨김은 지금만. D3(블롭 · 링 한 메시) 유지.
8. **빌드에 디버그 창 · 성능 패널 유지** `확정` (2026-12-05).
9. 4.5의 "알바 Animator `Cull Update Transforms`"는 이미 프리팹에 되어 있다(`m_CullingMode: 1`) → 할 일 없음.

## 10. 확인 필요

- 목표 수치(정점 30만 · 메시 메모리 절반 · Batches 250)는 `임시` — 기기 측정 뒤 다시 정한다.
- 6GB 기기 메모리 예산(앱 전체 MB)은 Development APK 측정 뒤 정한다.
