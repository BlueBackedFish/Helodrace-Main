# 레터박스 장면 기반

위아래에 검은 띠를 넣고 그 사이에 실제 폰을 세워 자막과 선택지를 보여 주는 창이다. QRF에서 쓰려고 만든 기반이며, 완성된 배경 그림이나 헬기·차량 장면은 들어 있지 않다.

- 코드: `Source/Helodrace/Foundation/Letterbox/`
- 예시 장면: `Defs/Foundation/LetterboxScenes.xml`의 `HD_Letterbox_Sample` (단색 벽과 바닥, 역할 `lead` 1·`squad` 2·`subject` 2)
- 디버그 액션: `Helodrace scenes` 분류의 `Letterbox: sample`, `Letterbox: sample with choices`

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

좌표는 2400 × 880 캔버스의 픽셀이다. 모든 화면에서 x 240~2160, y 40~840이 보이고, 나머지는 넓은 화면과 흔들림에 쓰인다.

| 필드 | 내용 |
|---|---|
| `enterSeconds`, `leaveSeconds` | 띠와 화면이 들어오고 나가는 시간 |
| `duration` | 최소 상영 시간. 자막이 먼저 끝나도 이만큼은 보인다 |
| `pauseGame`, `skippable` | 기본값. 여는 쪽에서 바꿀 수 있다 |
| `ambientSound` | 열려 있는 동안 나는 지속음 |
| `shakes` | 계속되는 떨림 (`amplitude`, `period`) |
| `jolts` | 불규칙한 덜컹임 (`amplitude`, `interval`, `seconds`) |
| `layers` | 그림. `texPath`를 비우면 `color` 단색 면이다. `area`, `order`, `sway`, `scroll`·`tileWidth`(흐르는 풍경), `drift` |
| `slots` | 폰 자리. `role`, `order`, `position`, `cellSize`, `facing`, `pose`, `hold`, `weaponOffset`, `weaponAngle`, `sway`, `color` |
| `lines` | 기본 자막 (`speaker`, `text`, `seconds`, `choices`, `next`) |

- 폰과 그림은 `order`가 낮은 것부터 그린다. 폰 앞을 가리는 물체는 폰보다 높은 `order`의 레이어로 둔다.
- `pose`의 `Seated`는 허리 아래를 그리지 않는다. 무릎 앞과 엉덩이 뒤를 가릴 그림이 있어야 머리카락과 꼬리의 잘린 선이 보이지 않는다.
- 흔들림은 게임의 화면 흔들림 설정을 따른다.

## 확인 도구

`Source/Tests/LetterboxPreview`는 빌드한 DLL의 창을 게임 밖에서 돌려 여러 화면 크기의 그림을 만들고 진행·선택·건너뛰기·대기열을 검사한다. 폰은 모드의 몸·옷·무기 그림을 겹친 대역이다.

```
Helodrace.LetterboxPreview <저장소> <출력 폴더> [ko|en] [이름 일부]
```

## Unity 타입을 쓰는 경계

| 파일·심볼 | 요구 계약 |
|---|---|
| `LetterboxSceneDef.cs`의 `Vector2`·`Rect`·`Color` 필드 | `Verse.ParseHelper`가 XML에서 읽는 타입. 쓰는 곳에서 `ToNative`로 바꾼다 |
| `LetterboxLayer.Texture` | `ContentFinder<Texture2D>` |
| `LetterboxPawnPainter`의 초상화·무기 그림 | `PortraitsCache.Get`(RenderTexture), `Widgets.GetIconFor` |
| `Window_Letterbox.InitialSize`, `DoWindowContents` | `Verse.Window` override |
| `Window_Letterbox`의 `Event`, `GUI.color`, `GUI.DrawTexture` | 게임의 즉시 모드 GUI |
