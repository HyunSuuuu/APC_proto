# Editor Colors

Project · Hierarchy 창을 꾸미고 씬 이동을 빠르게 하는 에디터 전용 패키지.

| 번호 | 기능 | 쓰는 법 | 저장 |
|---|---|---|---|
| ① | 폴더 색 | 폴더 Alt+클릭, 또는 우클릭 → Editor Colors → 폴더 색 · 메모 | 팀 공유 |
| ② | 하위 영역 그라데이션 | 폴더 색 창에서 체크. 부모 줄 + 그 아래 모든 줄 배경 | 팀 공유 |
| ③ | 오브젝트 아이콘 | Hierarchy 이름 왼쪽 아이콘 클릭 → 내장 아이콘 · 프로젝트 이미지 · 색 | 팀 공유 |
| ④ | 씬 전환 | Hierarchy 맨 위 씬 줄 클릭 → 씬 목록 | — |
| ⑤ | 구분선 오브젝트 | 이름을 `---`로 시작. GameObject → Editor Colors → 구분선. 색은 Alt+클릭. 자식으로 넣은 오브젝트 줄은 같은 색 연한 그라데이션(영역) | 팀 공유 |
| ⑥ | Play 시작 씬 | 씬 목록 왼쪽 체크. 다시 누르면 해제 | 개인 |
| ⑦ | 컴포넌트 아이콘 | Hierarchy 줄 오른쪽 (Transform 제외, 최대 5개) | — |
| ⑧ | 활성 토글 | Hierarchy 줄 맨 오른쪽 체크. 선택한 여러 개에 같이 적용 · Undo 됨 | 씬 |
| ⑨ | 폴더 메모 | 폴더 색 창의 메모. 줄 끝에 표시 | 팀 공유 |
| ⑩ | 즐겨찾기 | 폴더 우클릭 → 즐겨찾기 추가 → Project 창 Assets 위 Favorites에 들어감(Unity 내장 목록). 별도 창도 있음: Window → Editor Colors → 즐겨찾기 | 개인 |
| ⑪ | 최근 씬 | 씬 목록 맨 위 3개 | 개인 |

- 팀 공유 설정: `ProjectSettings/EditorColors.asset` (git에 올린다)
- 개인 설정: EditorPrefs (프로젝트 경로별)
- 아이콘은 GlobalObjectId로 기억한다. 저장 안 한 새 씬에서는 지정할 수 없다.
