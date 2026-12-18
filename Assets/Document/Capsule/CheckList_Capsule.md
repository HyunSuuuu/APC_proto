# 캡슐토이 시험 체크리스트

> 인수인계 (2026-12-18): NewGame 씬에서 핵심 루프가 처음부터 끝까지 돈다 (에디터 Play, 에러 0). 사람 손 테스트는 아직.
> 다음 작업: 사람 손으로 플레이해 보고 높이 · 속도 수치 조정 → 컨펌 후 본 프로토타입에 넣기.

## 진행 현황
| 구역 | 완료 / 전체 |
|---|---|
| 맵 · 층 | 4 / 4 |
| 볼풀 | 3 / 3 |
| 최종 형태 · 루프 | 3 / 3 |
| 셰이더 | 2 / 2 |
| **합계** | **12 / 12** |

## 맵 · 층
- [x] 부지 3×5 (2층 6칸 · 1층 9칸)
  - `SiteLayout_Capsule` R0 · R4 행 추가, stage 1 시작 칸
- [x] 2층 높이 8m · 랜드마크 8m
  - `Site/Upper` y 8, Slab 콜라이더 · 메움(Slab_FillW/E)
- [x] 사장실 floor_inside, 바깥 floor_store
  - `Module_BossRoom` RoomFloor 켬
- [x] 엘리베이터 (플레이어 · 알바)
  - `CapsuleMap`, `StaffNav` 층별 격자 + 탈 때 Ride. 플레이어 위 · 아래 둘 다 확인

## 볼풀
- [x] 파인 구덩이 + 유리 테두리 · 비스듬한 유리 뚜껑
- [x] 알바 캡슐 2개씩
  - `StaffWorker.ApplyRide` 하차만 `StaffCapsuleCarry`
- [x] 계산된 자리에 쌓기
  - `SharedStorage.ballPit` → `BallPitSlot`

## 최종 형태 · 루프
- [x] 튜토리얼 건너뛰고 최종 형태로 시작
  - `CapsuleFinalForm` (ReachLevel 최대 · 트럭 최대 · ReleaseTutorial)
- [x] 2층 하차 트럭 · 알바, 1층 상차 트럭 · 선반 · 알바
- [x] 핵심 루프 동작
  - 테스트: 56초에 하차 → 볼풀 → 미끄럼틀 → 까기 → 분류 → 선반 → 상차까지 짐이 흐름, 에러 0

## 셰이더
- [x] 상 · 하차 트럭 색
  - `M_Truck_Capybara` · `M_Truck_Shark` (Baked Lit + ColorMap_Texture)
- [x] 랜드마크 색
  - 인형뽑기 · M_Ball* · M_BallPool · M_SlideRail → Baked Lit

## 마일스톤 테스트
- 에디터 Play 자동 확인: 통과 (2026-12-18). 사람 손 테스트: 아직.
