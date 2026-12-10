# Editor Colors

Project · Hierarchy 창을 꾸미고 씬 이동을 빠르게 하는 에디터 전용 패키지.

| 번호 | 기능 | 쓰는 법 | 저장 |
|---|---|---|---|
| ① | 폴더 색 | 폴더 Alt+클릭, 또는 우클릭 → Editor Colors → 폴더 색 · 메모 | 팀 공유 |
| ② | 하위 영역 그라데이션 | 폴더 색 창에서 체크. 부모 줄 + 그 아래 모든 줄 배경 | 팀 공유 |
| ③ | 오브젝트 아이콘 | Hierarchy 이름 왼쪽 아이콘 클릭 → 내장 아이콘 · 프로젝트 이미지 · 색 | 팀 공유 |
| ④ | 씬 전환 | Hierarchy 맨 위 씬 줄 클릭 → 씬 목록. 열린 채 다시 누르면 닫힘 | — |
| ⑤ | 구분선 오브젝트 | 이름을 `---`로 시작. GameObject → Editor Colors → 구분선. 색은 Alt+클릭. 자식으로 넣은 오브젝트 줄은 같은 색 연한 그라데이션(영역) | 팀 공유 |
| ⑥ | Play 시작 씬 | 씬 목록 왼쪽 체크. 다시 누르면 해제 | 개인 |
| ⑦ | 컴포넌트 아이콘 | Hierarchy 줄 오른쪽 (Transform 제외, 최대 5개) | — |
| ⑧ | 활성 토글 | Hierarchy 줄 맨 오른쪽 체크. 선택한 여러 개에 같이 적용 · Undo 됨 | 씬 |
| ⑨ | 폴더 메모 | 폴더 색 창의 메모. 줄 끝에 표시 | 팀 공유 |
| ⑩ | 즐겨찾기 바 | 폴더 우클릭 → Editor Colors → 즐겨찾기 추가 → Project 창 맨 위(툴바 바로 아래)에 버튼. 누르면 그 폴더로 이동(두 칸 보기는 폴더 내용 열기). 버튼 우클릭 = 해제 | 개인 |
| ⑪ | 최근 씬 | 씬 목록 맨 위 3개 | 개인 |

- 기능 선택: Tools → Editor Colors → 기능 선택. 쓸 기능만 체크 (개인 설정, 기본 모두 켬)
- 설정 창은 모두 오른쪽 위 ✕로 닫는다 (바깥 클릭으로도 닫힘)
- 팀 공유 설정: `ProjectSettings/EditorColors.asset` (git에 올린다)
- 개인 설정: EditorPrefs (프로젝트 경로별)
- 아이콘은 GlobalObjectId로 기억한다. 저장 안 한 새 씬에서는 지정할 수 없다.

## 설치

Unity 6000.3 이상. Package Manager → `+` → *Add package from git URL*:

```
https://github.com/Ban-yuhan/EditorColors.git#1.0.0
```

## 라이선스

MIT — [LICENSE.md](LICENSE.md)
