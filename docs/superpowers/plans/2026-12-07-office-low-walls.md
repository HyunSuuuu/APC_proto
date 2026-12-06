# 사무실 방 낮은 벽 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 플레이어가 사무실 방에 들어가면 카메라 쪽 벽(과 붙은 옆 방 벽)을 미리 만든 낮은 벽으로 바꾼다.

**Architecture:**
- `OfficeWalls` 메뉴가 방마다 높은 세트(`OfficeWall_*`) 옆에 낮은 세트(`OfficeLow_*`)를 같은 이름 규칙으로 만들어 꺼 둔다.
- `SiteWalls`는 플레이어 칸이 바뀔 때 방마다 "낮출 변" 비트를 정하고, `ShowOfficeWalls`가 바깥 벽 규칙과 함께 높은 · 낮은 조각을 켜고 끈다.
- 사무실 벽 컷아웃은 걷어낸다.

**Tech Stack:** Unity 6 · C# · 에디터 메뉴(PrefabUtility) · UnityMCP Play 확인

**Spec:** `docs/superpowers/specs/2026-12-07-office-low-walls-design.md`

## Global Constraints
- 높이: 사장실 = Wall · Wall_curve (0.3m). 사무실 · 인사 담당실 = Wall_S · Wall_curve_S (1.5m). 높은 세트 = Wall_L · Wall_curve_L (3.5m, 그대로).
- 충돌(막기 상자 · 모서리 MeshCollider)은 높은 세트 것만 둔다. 낮은 세트에는 문 · 이름표 · 막기 · 콜라이더를 만들지 않는다.
- 커밋은 사용자 지시 때만 한다 (이 계획엔 커밋 단계 없음). 메뉴 `EnsureAll(true)` · `Rebuild Standard Modules` 같은 다른 덮어쓰기 메뉴는 돌리지 않는다.
- 문서는 한국어로, CLAUDE.md 문서 규칙을 따른다.

## Review Focus
- 방 문 앞(문 바깥 칸 경계)에 설 때: 칸이 방 칸이 아니면 높은 벽이어야 한다 → Play에서 문 밖 한 걸음 확인.
- 시점 회전 뒤에도 앞 변이 바뀌어야 한다 (기본 남 · 동 → 회전 1번 남 · 서) → Play 회전 확인.
- 바깥 벽에 닿아 꺼진 변(서쪽 변, cap 조각)은 낮은 세트에서도 꺼져야 한다 → 사장실 cap_S_E 등 켜짐 상태 확인.
- 낮춘 변을 플레이어가 넘어가면 안 된다 → 낮은 벽 쪽으로 밀어도 막힘 확인.
- 모듈 이동 · 해금으로 Build가 다시 돌면 지금 서 있는 방 상태가 다시 적용돼야 한다 → Build 뒤 force 적용.

---

### Task 1: 컷아웃 걷어내기 + 메뉴에 낮은 세트

**Files:**
- Modify (되돌림): `Assets/Shaders/WallCutout.hlsl`, `Assets/Scripts/Visuals/WallCutout.cs` → HEAD(`8926779`) 그대로. 되돌리기 전 `git diff HEAD` 패치를 scratchpad에 남긴다.
- Modify: `Assets/Scripts/Editor/OfficeWalls.cs`

**Interfaces:**
- Produces: 프리팹 `Walls` 아래 이름 `OfficeWall_{묶음}`(켜짐, cap은 꺼짐) · `OfficeLow_{묶음}`(모두 꺼짐). 묶음 = `side_N|E|S|W`, `side_S_door`(높은 세트만), `corner_NE|SE|SW|NW`, `cap_{변}_{쪽}`. 낮은 메시 = `Art/Model/OfficeWalls/{프리팹}_low_{묶음}.asset`.

- [ ] Step 1: 패치 백업 후 두 파일 `git checkout HEAD --`.
- [ ] Step 2: `Rooms`에 `lowStraight` · `lowCurve` 추가 (BossRoom = "Wall"/"Wall_curve", Office · HrRoom = "Wall_S"/"Wall_curve_S").
- [ ] Step 3: `BuildRoom(..., bool low)` — low면 문 · 이름표 · `Blocker`를 만들지 않는다 (`Row`에 `bool block` 전달).
- [ ] Step 4: `Merge(walls, meshName, prefix, material, bool colliders)` — 높은 세트 prefix `OfficeWall_`, 재질 M_Prop (컷아웃 재질 · `CutoutMaterial` 삭제), 낮은 세트 prefix `OfficeLow_`, 메시 이름 `{프리팹}_low_{묶음}`, 모서리 콜라이더 안 만듦. 낮은 조각은 모두 `SetActive(false)`.
- [ ] Step 5: 컴파일 에러 0 확인 (`read_console`).

### Task 2: SiteWalls — 방 안이면 앞 변을 낮은 세트로

**Files:**
- Modify: `Assets/Scripts/Site/SiteWalls.cs` (`MarkOfficeWalls` · `OfficeSlabBits` 삭제 · `ShowOfficeWalls` · `LateUpdate` · 줄 184 화면 위 벡터)

**Interfaces:**
- Consumes: Task 1의 이름 규칙.
- Produces: `void ShowOfficeWalls(SiteGrid grid, SiteModule module, Transform walls, int lowered)` — lowered 비트 0 = N, 1 = E, 2 = S, 3 = W (방 로컬 변).

- [ ] Step 1: `MarkOfficeWalls`는 방 목록(`officeRooms`: module · walls · cell)만 다시 만들고, 컷아웃 코드(KeepLayerBit · Slab · AdoptOccluder)와 `OfficeSlabBits`는 지운다. 끝에 `UpdateOfficeWalls(force: true)`.
- [ ] Step 2: `UpdateOfficeWalls(bool force)` — 플레이어 칸이 바뀌었을 때만 방마다 lowered를 계산해 `ShowOfficeWalls`. `LateUpdate` 맨 앞에서 부른다 (반투명 early return보다 앞).
  - 앞 변: 방 로컬 변의 월드 방향 d가 `Vector3.Dot(d, screenUp) < 0` (screenUp = 줄 184의 `north`와 같은 식, 헬퍼로 묶어 두 곳에서 씀).
  - 옆 방: 앞 변 d 너머 칸(`CellCenter(cell) + d * CellSize`)에 다른 방이 있으면, 그 방에서 `Dot(dN, -d) > 0.5`인 변.
- [ ] Step 3: `ShowOfficeWalls` — 지금의 바깥 벽 판정(allowed)은 그대로 두고, 조각이 낮출 대상이면(변 X ∈ lowered, `cap_X_*`는 X, `corner_AB`는 A나 B) `OfficeWall_`은 끄고 `OfficeLow_`는 켠다. 아니면 반대. 문(`side_S_door`)은 낮은 짝이 없으니 꺼지기만 한다.
- [ ] Step 4: 컴파일 에러 0.

### Task 3: 메뉴 실행 · Play 확인

- [ ] Step 1: `APC/Setup/Office Walls (벽 비교)` 실행 → 세 방 로그 개수, 프리팹에 `OfficeLow_*` 꺼짐 확인. 씬은 회전만 다시 넣으므로 바뀐 게 없으면 저장하지 않는다.
- [ ] Step 2: Play(저장 막음): 사무실 · 사장실 · 인사 담당실 안 / 문 밖 한 걸음 / 회전 1번 뒤 스크린샷 + 켜진 조각 이름 로그. 낮은 벽 쪽으로 밀어 막힘 확인. 에러 0.

### Task 4: 문서
- [ ] CheckList 인수인계(“2026-12-06 최신 (2)” 아래 새 줄), Wiki `SiteWalls` · `OfficeWalls` · `WallCutout` 항목, GDD에 사무실 방 벽 규칙이 있으면 그 절(`임시` — 높이 비교 중).
