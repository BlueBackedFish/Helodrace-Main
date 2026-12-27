# 레터박스 장면 기반

위아래에 검은 띠를 넣고, 그 사이에 위에서 내려다본 지도 한 조각을 보여 주는 창이다. 배경을 따로 그리지 않고 게임의 지형·건물·식물과 실제 폰을 칸 단위로 늘어놓는다. 실제 지도에는 아무것도 만들지 않으며, 창 안에서만 그린다. QRF에서 쓰려고 만들었다.

- 코드: `Source/Helodrace/Foundation/Letterbox/`
- 장면: `Defs/Foundation/LetterboxScenes.xml`
- 디버그 액션: `Helodrace scenes` 분류의 `Letterbox: ...` 세 개

| 장면 | 내용 | 역할 |
|---|---|---|
| `HD_Letterbox_Helicopter` | 숲 위를 나는 MH-60M과 땅의 그림자 | `crew` 1, `passenger` 4 (모두 탑승) |
| `HD_Letterbox_Vehicle` | 흙먼지를 일으키며 도로를 달리는 M3A3 두 대 | `driver` 1, `front` 1, `rear` 3 (모두 탑승) |
| `HD_Letterbox_Standoff` | 도로를 막은 바리케이드와 맞은편 모래주머니 | `lead` 1, `squad` 4, `subject` 4 |

탑승한 폰은 지도에 그리지 않고, 말할 때 자막 옆에 얼굴이 나온다.

## 코드에서 열기

```csharp
var request = new LetterboxRequest(sceneDef)
    .Cast("lead", leader)          // 역할 자리에 넣는다. 자리보다 많은 폰은 나오지 않는다.
    .Cast("squad", squad)
    .CastAnyone(others)            // 남은 자리를 차례로 채운다.
    .Say("lead", "MyKey_Order".Translate(),
        new LetterboxChoice { id = "go", label = "MyKey_Go".Translate() },
        new LetterboxChoice { id = "wait", label = "MyKey_Wait".Translate(), disabledReason = reason });
request.PauseGame = false;         // 생략하면 Def 값
request.Skippable = false;         // 생략하면 Def 값
request.OnFinished = result =>
{
    if (result.LastChoice == "go") { /* ... */ }
};
LetterboxScenes.Open(request);
```

- `Say`를 하나라도 쓰면 Def의 자막 대신 그 자막이 나온다. `Lines`에 직접 넣으면 `id`와 `next`로 갈래를 만들 수 있고, `next = LetterboxLine.End`는 장면을 끝낸다.
- `OnFinished`는 창이 닫히고 게임 속도가 돌아온 뒤 한 번 불린다. `result.End`는 `Completed`(끝까지 봄), `Skipped`(건너뜀), `Closed`(코드나 게임이 닫음)이고 `result.Choices`에는 고른 `id`가 순서대로 들어 있다.
- 답하지 않은 질문은 건너뛸 수 없다. 건너뛰기를 누르면 다음 질문에서 멈춘다. 다만 `Close()`나 게임이 창을 닫으면 답 없이 끝날 수 있으므로 `LastChoice == null`을 처리한다.
- 장면이 떠 있을 때 `Open`을 부르면 뒤에 줄을 선다. `LetterboxScenes.IsOpen`으로 확인하고 `LetterboxScenes.Close()`로 닫는다.
- 자막에 역할 이름을 대문자로 써서 폰을 가리킬 수 있다(`{LEAD_labelShort}`). 다른 값은 `Arguments`에 `값.Named("NAME")`으로 넘긴다.
- 맡은 폰이 없는 역할의 자막은 빠진다. 화면에 없는 목소리는 `speaker` 없이 `speakerLabel`만 쓴다.
- 창은 저장되지 않는다. 열려 있는 동안에는 저장도 막힌다.

## 장면 Def

좌표의 단위는 칸이고 화면 가운데가 (0,0)이다. x는 동쪽, y는 북쪽이 양수다. 면은 `(서쪽 끝, 남쪽 끝, 너비, 높이)`로 쓴다. `cellSize`가 80이면 모든 화면에서 24 × 10칸이 보이고, 넓은 화면은 옆으로 29칸까지 보인다.

| 필드 | 내용 |
|---|---|
| `enterSeconds`, `leaveSeconds` | 띠와 화면이 들어오고 나가는 시간 |
| `duration` | 최소 상영 시간. 자막이 먼저 끝나도 이만큼은 보인다 |
| `pauseGame`, `skippable` | 기본값. 여는 쪽에서 바꿀 수 있다 |
| `ambientSound` | 열려 있는 동안 나는 지속음 |
| `cellSize` | 한 칸의 크기. 키우면 가까이 본다 |
| `travel` | 카메라가 동쪽으로 가는 속도(초당 칸). 0이면 멈춰 있다 |
| `loopLength` | 이동할 때 같은 물체를 다시 만나는 거리 |
| `shakes`, `jolts` | 계속되는 떨림과 불규칙한 덜컹임. `sway`를 준 물체에만 적용된다 |
| `ground` | 바닥. `terrain`, `area`(생략하면 전체), `fade`(가장자리가 번지는 폭) |
| `props` | 물체. `def`·`stuff` 또는 그림 `frames`, `at`, `size`, `facing`, `angle`, `flip`, `order` |
| `puffs` | 한 곳에서 계속 이는 먼지나 연기 |
| `slots` | 폰 자리. `role`, `at`, `facing`, `hold`(`Carried`·`Aimed`·`None`), `aboard`(탑승) |
| `lines` | 기본 자막 (`speaker`, `text`, `seconds`, `choices`, `next`) |

- 물체를 여러 개 놓을 때는 `count`와 `step`으로 줄을 세우거나, `count`와 `scatter`로 면에 흩뿌린다. 줄 세운 바리케이드와 모래주머니는 게임처럼 이어진다.
- 이동하는 장면에서 차량처럼 카메라와 함께 가는 것에는 `travels`를 켠다. 나머지는 뒤로 흘러간다.
- `order`가 낮은 것부터 그리고, 같으면 북쪽부터 그린다. 물체는 10, 폰은 20이 기본값이다.
- `frames`에 그림을 여러 장 넣으면 `frameSeconds`마다 바뀐다. 헬기 회전날개가 이 방식이다.
- 흔들림은 게임의 화면 흔들림 설정을 따른다.
- M3A3 그림은 `ArtSource/LetterboxScenes/make_vehicle.py`가 `ArtSource/M3A3Bradley/output`의 차체·포탑·포신을 합쳐 만든다.

## 확인 도구

`Source/Tests/LetterboxPreview`는 빌드한 DLL의 창을 게임 밖에서 돌려 여러 화면 크기의 그림을 만들고 진행·선택·건너뛰기·대기열을 검사한다. 폰은 모드의 몸·옷·무기 그림을 겹친 대역이다.

```
Helodrace.LetterboxPreview <저장소> <출력 폴더> [ko|en] [이름 일부 | motion]
```

바닐라 텍스처는 게임 밖에서 읽을 수 없어, `Textures`와 같은 구조로 PNG를 풀어 둔 폴더를 환경 변수 `HELOD_VANILLA_ART`로 넘긴다. `motion`은 장면마다 연속 프레임을 뽑는다.

## Unity 타입을 쓰는 경계

| 파일·심볼 | 요구 계약 |
|---|---|
| `LetterboxSceneDef.cs`의 `Vector2`·`Rect`·`Color` 필드 | `Verse.ParseHelper`가 XML에서 읽는 타입. 쓰는 곳에서 `ToNative`로 바꾼다 |
| `LetterboxScenery`의 `Texture2D`, `GUI.color`, `GUI.DrawTexture` | `ContentFinder<Texture2D>`, `Widgets.DrawTextureFitted`, 게임의 즉시 모드 GUI |
| `LetterboxPawnPainter`의 초상화·무기 그림 | `PortraitsCache.Get`(RenderTexture), `Widgets.GetIconFor` |
| `Window_Letterbox.InitialSize`, `DoWindowContents` | `Verse.Window` override |
| `Window_Letterbox`의 `Event` | 게임의 즉시 모드 GUI |
