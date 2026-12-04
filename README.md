# P3: 스트레스와 싸우는 소울라이크

현대인의 만성 스트레스를 의인화한 보스 네 명과 싸우는 3D 소울라이크 액션 게임입니다. 캐릭터, 보스, 맵, 효과음을 모두 기본 도형과 코드로 만들었고, 액티브 래그돌로 매번 다르게 움직이는 몸을 구현했습니다. (Unity 6, URP)

## 1. 실행 방법

### 웹에서 바로 플레이 (설치 없음, Windows·macOS 모두 가능)

**https://noojam.github.io/pnu-computer-graphics-miniproject3d/**

1. PC 브라우저(Chrome, Edge, Safari, Firefox)에서 위 링크를 엽니다.
2. 로딩 바가 끝나면 게임 화면을 **클릭**해서 시작합니다. 마우스가 화면에 고정되고, `Esc`로 풀 수 있습니다.
3. 오른쪽 아래 버튼으로 전체 화면으로 전환할 수 있습니다.

※ `Builds/Web/index.html`을 더블클릭하면 "file:// URL ... not supported" 오류가 납니다. 브라우저가 로컬 파일 로딩을 막기 때문이므로, 위 링크나 로컬 웹 서버로 열어야 합니다.

```
python -m http.server 8000 --directory Builds/Web
```
실행 후 `http://localhost:8000`에 접속합니다.

### Windows 실행 파일

1. `Builds/Windows/P3_StressSouls.exe`를 실행합니다.
2. `Builds/Windows` 폴더를 통째로 유지해야 합니다. `P3_StressSouls_Data` 폴더와 `UnityPlayer.dll`이 같은 위치에 있어야 실행됩니다.

### Unity 에디터에서 열기

1. Unity Hub에서 `graphics-p3` 폴더를 프로젝트로 추가합니다.
2. **Unity 6000.0.62f1**로 엽니다. 처음 열 때 `Library` 폴더를 새로 만드느라 몇 분 걸립니다.
3. `Assets/Scenes/Arena.unity` 씬을 열고 **Play**를 누릅니다. 키보드·마우스 조작 시 Game 창을 클릭해 포커스를 둡니다.
4. 씬은 코드로 생성됩니다. 메뉴 **Combat > Build Arena Scene**으로 다시 만들 수 있고, **Combat > Build**에서 Windows·웹 빌드를 만들 수 있습니다.

## 2. 게임 방식과 조작법

광장에서 시작해 안개 관문 네 곳의 보스를 차례로 쓰러뜨립니다. 앞 보스를 쓰러뜨려야 다음 관문이 열립니다. 죽거나 맵 밖으로 떨어지면 광장에서 다시 시작하고, 그 방의 보스는 처음 상태로 돌아갑니다. 마지막 보스까지 쓰러뜨리면 엔딩이 나오고 게임이 끝납니다. (웹에서는 브라우저 탭을 닫을 수 없어서 엔딩 화면이 그대로 남습니다.)

| 보스 (순서) | 상징하는 스트레스 | 주요 패턴 |
| --- | --- | --- |
| 과로의 기사 | 과한 양의 업무 | 서류 부채꼴 투척, 칼 부메랑, 3연속 돌진 베기, 업무 상자 낙하 |
| 마감 시계 | 마감 시간 | 째깍 연타, 시한폭탄, 알람 파문, 시간 도약, HP 50% 이하 "마감 초과" |
| 걱정아귀 | 걱정과 불안 | 비행 사격, 따라다니는 눈 소환, 공포의 시선 빔, 분노 시 소용돌이 탄막 |
| 거울 속의 나 | 자기 혐오 | 공격 회피, 필살기 흡수 후 반사, 플레이어 동작 따라 하기, 분신과의 협공 |

| 조작 | 기능 |
| --- | --- |
| WASD | 이동 |
| Shift | 달리기 (스태미나 소모) |
| Space | 구르기 (무적 시간 있음) |
| C | 점프 |
| 좌클릭 / 우클릭 | 약공격 / 강공격 |
| F | 공간 베기 (게이지가 차면 사용 가능한 필살기) |
| 휠 클릭 | 락온 / 해제 |
| 락온 중 마우스를 빠르게 휙 | 락온 대상 전환 |
| E | 안개 관문 입장 |
| H | 판정 디버그 보기 (히트박스, 적의 상태와 행동 트리) |
| Esc | 마우스 고정 해제 |

스태미나가 줄어들수록 몸의 근육이 풀려 크게 휘청이고 다리 힘도 약해집니다. 보스의 모든 공격은 큰 준비 동작과 바닥의 위험 범위 표시로 예고됩니다.

## 3. 구현 원리

### 3.1 프로젝트 구성

| 폴더 / 파일 | 내용 |
| --- | --- |
| `P3-Starter-Pack/` | 과제 Starter Pack 원본 (첫 커밋, 수정하지 않음) |
| `graphics-p3/` | Unity 프로젝트. 게임 코드는 `Assets/Combat/` |
| `Builds/Web`, `Builds/Windows` | 웹 빌드, Windows 빌드 |
| `report/` | 보고서 |

| 스크립트 (`graphics-p3/Assets/Combat/`) | 역할 |
| --- | --- |
| [Editor/ArenaBuilder.cs](graphics-p3/Assets/Combat/Editor/ArenaBuilder.cs) | 광장, 보스방, 캐릭터, 재질, 텍스처를 코드로 생성해 Arena 씬을 만듭니다 |
| [Scripts/Body/](graphics-p3/Assets/Combat/Scripts/Body) | 기본 도형 몸(`PrimitiveBody`), 계층 관절(`BodyRig`), 액티브 래그돌(`ActiveRagdoll`), 물리 보행(`PhysicalLegs`) |
| [Scripts/Hit/](graphics-p3/Assets/Combat/Scripts/Hit) | 공격 단계와 칼 판정(`MeleeAttacker`), 부위 캡슐(`Hurtboxes`), 선분 거리(`CapsuleMath`) |
| [Scripts/AI/](graphics-p3/Assets/Combat/Scripts/AI) | 적 FSM(`EnemyBrain`), 행동 트리(`BehaviorTree`), 보스별 패턴(`KnightBrain` 등) |
| [Scripts/Player/](graphics-p3/Assets/Combat/Scripts/Player) | 플레이어 상태와 조작, 필살기 공간 베기 |
| [Scripts/Visual/](graphics-p3/Assets/Combat/Scripts/Visual) | 구름, 칼 궤적, 땅 가르기, 화면 가르기, 절차적 효과음 |
| [Shaders/](graphics-p3/Assets/Combat/Shaders) | 직접 작성한 땅, 구름, 안개, 화면 가르기 셰이더 |
| [Scripts/Core/](graphics-p3/Assets/Combat/Scripts/Core) | 보스 진행과 엔딩(`BossProgress`), 입력, 웹 성능 조정(`WebPerformance`) |

### 3.2 사용한 CG 기법

**1) 충돌 감지: broad phase → narrow phase → substep**
- 칼 판정은 Unity 물리 엔진을 쓰지 않고 직접 구현했습니다.
- broad phase: 몸마다 경계 구 하나를 두고, 칼과 멀면 그 몸의 부위 11개를 검사하지 않습니다.
- narrow phase: 칼과 몸 부위를 캡슐(선분 + 반지름)로 표현하고, 두 선분의 최단거리가 반지름 합 이하이면 맞은 것으로 판정합니다 ([CapsuleMath.cs](graphics-p3/Assets/Combat/Scripts/Hit/CapsuleMath.cs)).
- substep: 한 프레임 사이 칼의 이동을 `ceil(이동 거리 / 반지름)` 조각으로 나눠 검사해서, 빠르게 휘둘러도 몸을 통과하지 않습니다 (터널링 방지).

**2) 목적에 따른 음함수와 명시적 표현**
- 음함수(SDF): 안팎 판정이 필요한 곳에 씁니다. 캡슐 판정, 땅 가르기(균열까지의 부호 거리가 음수이면 `clip`), 구름 자르기(평면의 반공간)
- 명시적 표현: 그려야 하는 곳에 씁니다. 정이십면체를 분할한 구름 메시, Catmull-Rom 스플라인으로 이은 칼 궤적, 기본 도형을 조합한 캐릭터

**3) 소실선을 이용한 화면 가르기**
- 필살기의 화면 이음선은 베는 평면이 화면에 맺히는 소실선입니다.
- 평면 안 두 방향의 무한원점을 투영해 두 소실점을 구하고, 셰이더가 픽셀마다 이 선의 어느 쪽인지 부호로 판정해 양쪽 화면을 반대로 밀어냅니다 ([ScreenCut.cs](graphics-p3/Assets/Combat/Scripts/Visual/ScreenCut.cs)).
- URP Render Graph의 전체 화면 패스로 넣어 후처리(빛 번짐)까지 적용됩니다.

**4) 함수로 만든 텍스처와 필터링**
- 잔디 텍스처를 Perlin noise 세 겹으로 생성하고, 한 주기 밀어 둔 네 장을 섞어 타일 이음매를 없앴습니다.
- 밉맵, 삼선형 필터, 비등방 필터를 적용했습니다.

**5) 조명과 셰이딩**
- 땅 셰이더에서 Lambert 난반사, 주변광, 그림자 맵, SSAO를 직접 합쳤습니다.
- HDR 색과 ACES 톤 매핑, Bloom으로 이펙트가 빛나게 했습니다.

**6) 계층 변환과 액티브 래그돌**
- 관절마다 Transform을 두어 부모의 회전이 자식에게 누적됩니다. 최종 회전 = 기본 자세 × 애니메이션 × 추가 회전입니다 ([BodyRig.cs](graphics-p3/Assets/Combat/Scripts/Body/BodyRig.cs)).
- 관절마다 애니메이션에서 벗어난 각도 θ와 각속도 ω를 두고 근육(PD 제어) 식 `α = −kp·θ − kd·ω − (애니메이션 각가속도) + (관성)`을 1/240초 단위로 적분합니다 ([ActiveRagdoll.cs](graphics-p3/Assets/Combat/Scripts/Body/ActiveRagdoll.cs)).
- 다리는 디딘 발을 땅에 고정하고, 몸이 넘어지는 방향 앞(capture point)에 다음 발을 놓습니다. 무릎은 코사인 법칙 2-bone IK로 구합니다 ([PhysicalLegs.cs](graphics-p3/Assets/Combat/Scripts/Body/PhysicalLegs.cs)).

**7) 적 AI: FSM과 행동 트리**
- 큰 상태는 FSM(대기 → 교전 → 경직 → 사망)으로 관리하고, 강인도가 한계를 넘으면 공격 중이라도 경직합니다 ([EnemyBrain.cs](graphics-p3/Assets/Combat/Scripts/AI/EnemyBrain.cs)).
- 교전 중 패턴 선택은 행동 트리(Selector, Sequence, 가중치 랜덤, 쿨다운, 조건)로 합니다. 실행 중인 공격은 끝까지 이어 가고, 상태가 바뀌면 안전하게 취소합니다 ([BehaviorTree.cs](graphics-p3/Assets/Combat/Scripts/AI/BehaviorTree.cs)).

### 3.3 웹 버전 성능 조정

웹 브라우저는 게임을 스레드 하나로 실행하므로, 웹 빌드에서만 SSAO를 끄고 그림자를 가볍게 합니다. 평균 45fps보다 느리면 렌더 해상도를 자동으로 조금씩 낮춥니다. Windows 빌드와 에디터에는 적용되지 않습니다 ([WebPerformance.cs](graphics-p3/Assets/Combat/Scripts/Core/WebPerformance.cs)).

## 4. 출처 및 라이선스

- **Starter Pack:** 과제에서 제공한 P3 Starter Pack을 첫 커밋으로 보존했습니다. Arena 씬은 Starter Pack의 모델과 소리를 쓰지 않고, 캐릭터·텍스처·효과음·이펙트 메시를 모두 코드로 생성합니다.
- **한글 폰트:** Noto Sans KR. SIL Open Font License 1.1 (https://openfontlicense.org)
- **엔진:** Unity 6000.0.62f1, Universal Render Pipeline 17.0.4
- **참고한 작품:** 페르소나 5, 엘든 링, 휴먼 폴 플랫, 인사이드 아웃, NaturalMotion Euphoria, Overgrowth, Exanima. 아이디어와 연출만 참고했고, 에셋이나 코드는 가져오지 않았습니다.
- **알고리즘 참고:** 선분 간 최단거리는 Ericson, *Real-Time Collision Detection* 5.1.9를 참고했습니다.
