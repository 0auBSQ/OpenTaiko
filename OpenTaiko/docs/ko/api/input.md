<!-- api/input.md -->

# 입력

북 입력, 키보드, 마우스를 읽고 화면 텍스트 입력을 처리합니다.

## INPUT

설정된 북 입력, 원시 키보드, 마우스를 읽고 텍스트 입력 위젯을 만듭니다. 모든 스크립트에서 사용할 수 있습니다.

<div class="callout warn">
북 입력 이름은 키 설정 이름이며 대소문자 구분 없이 대조됩니다. LRed, RRed, LBlue, RBlue(플레이어 1), 플레이어 2-5용 LRed2P ... RBlue5P, Clap, Clap2P ... Clap5P, LeftChange, RightChange, Decide, Cancel, 그리고 시스템 키(Capture, SongVolumeIncrease, SongVolumeDecrease, DisplayHits, DisplayDebug, QuickConfig, SortSongs, ToggleAutoP1, ToggleAutoP2, ToggleTrainingMode, CycleVideoDisplayMode, Training* 키)입니다. 알 수 없는 이름은 false를 반환합니다. 북 메서드는 플레이어가 키 설정에서 그 입력에 바인딩한 장치를 읽습니다. INPUT은 키보드 키 이름을 엔진의 키 목록과 대소문자 구분 없이 대조합니다. 문자 A-Z, 숫자 D0-D9, F1-F15, Space, Return, Escape, Tab, Backspace, Delete, UpArrow, DownArrow, LeftArrow, RightArrow, LeftShift, RightShift, LeftControl, RightControl, LeftAlt, RightAlt, Home, End, PageUp, PageDown, NumberPad0-9, 그리고 다른 표준 키입니다. 마우스 위치는 레터박스를 보정한 논리 게임 표면 좌표입니다.
</div>

### 북 입력

| 메서드 | 설명 |
| --- | --- |
| `INPUT:Pressed(input)  -> bool` | 입력이 눌리는 프레임에 true. |
| `INPUT:Pressing(input)  -> bool` | 입력이 눌려 있는 동안 true. |
| `INPUT:Released(input)  -> bool` | 입력이 떼어지는 프레임에 true. |
| `INPUT:Releasing(input)  -> bool` | 입력이 눌려 있지 않은 동안 true. |
| `INPUT:RepeatWhilePressing(input, interval_seconds, callback)  -> nil` | 매 프레임 호출하십시오. 플레이어가 입력을 누르고 있는 동안 `interval_seconds`마다 `callback()`을 한 번 호출하고(첫 호출은 한 간격 뒤), 플레이어가 입력을 떼면 멈춥니다. |
| `INPUT:GetBindingCount(input)  -> int` | 플레이어가 키 설정에서 그 입력에 지정한 개수(알 수 없는 이름은 0). |
| `INPUT:GetBindingDevice(input, index)  -> string` | `index`(0부터 count - 1) 위치 지정의 장치: Keyboard, Gamepad, Joystick, MidiIn, Mouse 중 하나. `index`가 범위를 벗어나면 빈 문자열. |
| `INPUT:GetBindingName(input, index)  -> string` | 지정의 키 또는 버튼: `KeyboardPressed`가 받는 형태의 키보드 키 이름(Return, F), 게임패드나 조이스틱이 알려 주는 버튼 이름(A, Start, Button3), MIDI 노트(C4[60]), 또는 `MousePressed`가 받는 형태의 마우스 버튼 이름. `index`가 범위를 벗어나면 빈 문자열. |
| `INPUT:GetEvents(part)  -> inputEvent[]` | 키 설정 파트에 속한 입력의 이 프레임 누름과 떼기를 오래된 순서로 돌려줍니다. 각각에는 입력 스레드가 기록한 시간이 붙습니다(게임 화면이 판정하는 것과 같은 이벤트). `part`는 "Taiko"(기본값: 플레이어 1부터 5까지의 북, Clap 키, LeftChange, RightChange, Decide, Cancel, Training* 키) 또는 "System"(Capture부터 CycleVideoDisplayMode까지)이며 대소문자를 구분하지 않습니다. 입력 이벤트의 .NET 배열(0부터 인덱싱, `.Length`)을 반환하며, 한 프레임 안에서는 몇 번 호출해도 그 프레임의 이벤트를 돌려줍니다. 알 수 없는 파트일 때와 트랜지션의 페이드인 동안 스테이지가 입력을 받지 않을 때는 빈 배열입니다. 여러 입력에 할당된 키는 입력마다 이벤트를 하나씩 돌려줍니다. 기본 키 설정에서는 F가 Decide, 그다음 LRed를 돌려줍니다. |

### 키보드

| 메서드 | 설명 |
| --- | --- |
| `INPUT:KeyboardPressed(key)  -> bool` | 키가 눌리는 프레임에 true. |
| `INPUT:KeyboardPressing(key)  -> bool` | 키가 눌려 있는 동안 true. |
| `INPUT:KeyboardReleased(key)  -> bool` | 키가 떼어지는 프레임에 true. |
| `INPUT:KeyboardReleasing(key)  -> bool` | 키가 눌려 있지 않은 동안 true. |
| `INPUT:GetKeyboardEvents()  -> inputEvent[]` | 이 프레임의 키 누름과 떼기를 오래된 순서로, 입력 이벤트의 .NET 배열(0부터 인덱싱, `.Length`)로 돌려줍니다. 각각에는 입력 스레드가 기록한 시간이 붙습니다. 트랜지션의 페이드인 동안 스테이지가 입력을 받지 않을 때는 빈 배열입니다. |

### 마우스

<div class="callout warn">
버튼 이름: left, right, middle, button4, button5, 또는 숫자 인덱스(대소문자 구분 없음). 위치는 게임 표면 좌표이며, 마우스 장치가 없으면 위치 getter는 -1을 반환합니다. GetMouseDelta와 GetScrollDelta는 이전 호출 이후의 이동량을 반환하고 재설정되므로 프레임마다 한 번씩만 호출하십시오.
</div>

| 메서드 | 설명 |
| --- | --- |
| `INPUT:GetMouseX()  -> number` | 게임 표면 좌표의 마우스 x. |
| `INPUT:GetMouseY()  -> number` | 게임 표면 좌표의 마우스 y. |
| `INPUT:GetMouseXY()  -> number, number` | 마우스 x와 y를 두 반환값으로. |
| `INPUT:IsMouseInside()  -> bool` | 마우스가 렌더링된 표면 위에 있으면 true, 레터박스 테두리 위에 있으면 false. |
| `INPUT:IsMouseActive()  -> bool` | 실제 마우스 이동, 휠 조작, 마우스 버튼 누름 뒤에 true입니다. 키보드, 게임패드, 조이스틱, MIDI를 누르면 포커스가 돌아가며, 그 뒤 포인터가 원래 위치에서 8픽셀 이상 움직여야(또는 클릭하거나 스크롤해야) 다시 활성화됩니다. 한 번의 폴링에서 마우스와 다른 입력이 함께 있으면 다른 입력이 우선합니다. 상태는 메뉴와 스크립트 사이에 공유되며 더 새로운 입력이 있을 때까지 유지됩니다. 입력이 차단된 동안에는 false를 반환합니다. |
| `INPUT:GetSurfaceWidth()  -> int` | 게임 표면(스크립트가 그리는 좌표 공간)의 너비. |
| `INPUT:GetSurfaceHeight()  -> int` | 게임 표면의 높이. |
| `INPUT:MousePressed(button)  -> bool` | 버튼이 눌리는 프레임에 true. |
| `INPUT:MousePressing(button)  -> bool` | 버튼이 눌려 있는 동안 true. |
| `INPUT:MouseReleased(button)  -> bool` | 버튼이 떼어지는 프레임에 true. |
| `INPUT:GetMouseDelta()  -> number, number` | 이전 호출 이후의 마우스 이동량(창 픽셀)을 dx, dy로. |
| `INPUT:GetScrollDelta()  -> number, number` | 이전 호출 이후의 휠 이동량(눈금)을 dx, dy로(위로 스크롤하면 dy가 양수). |
| `INPUT:SetMouseLocked(locked)  -> nil` | 자유 시점을 위해 커서를 잠그고 숨기거나(true) 복원하며(false), 델타 기준을 재설정합니다. |

```lua
function update()
    if INPUT:Pressed("Decide") or INPUT:KeyboardPressed("Return") then confirm() end
    if INPUT:Pressed("Cancel") or INPUT:KeyboardPressed("Escape") then goBack() end

    local mx, my = INPUT:GetMouseXY()
    hovered = mx >= bx and mx < bx + bw and my >= by and my < by + bh
    if hovered and INPUT:MousePressed("left") then confirm() end

    local _, wheel = INPUT:GetScrollDelta()
    scrollY = scrollY - wheel * 40
end
```

### 텍스트 입력

| 메서드 | 설명 |
| --- | --- |
| `INPUT:CreateTextInput(initialText, maxLength)  -> textInput` | `initialText`로 미리 채워지고 UTF-8 `maxLength`바이트(기본값 64)로 제한된 텍스트 입력 위젯을 만듭니다. |

## 입력 이벤트

`INPUT:GetEvents`와 `INPUT:GetKeyboardEvents`가 반환하는 배열의 누름 또는 떼기 하나입니다.

<div class="callout warn">
모든 멤버는 읽기 전용입니다. Ms는 `fps.ms` 시계의 시간이며 이벤트를 반환한 호출보다 늦지 않습니다. 입력 스레드는 밀리초 단위로 기록합니다. 사운드 장치가 생기기 전에는 입력 스레드가 시간을 기록하지 않으므로 Ms는 호출 시점의 시간입니다.
</div>

| 메서드 | 설명 |
| --- | --- |
| `inputEvent.Name  -> string` | `Pressed`가 받는 형태의 입력 이름(LRed, RBlue2P, Decide, Capture ...). 키보드 이벤트에서는 `KeyboardPressed`가 받는 형태의 키 이름(Return, F). |
| `inputEvent.Player  -> int` | 입력이 속한 플레이어(0부터 4). 플레이어에 속하지 않는 입력(Decide, Cancel, LeftChange, RightChange, Training* 키와 시스템 키)과 모든 키보드 이벤트에서는 -1. |
| `inputEvent.Pressed  -> bool` | 누름이면 true, 떼기면 false. |
| `inputEvent.Ms  -> number` | 입력 스레드가 이벤트에 기록한 시간으로, `fps.ms` 시계에서의 ms 단위입니다. |

```lua
function update()
    local events = INPUT:GetEvents()
    for i = 0, events.Length - 1 do
        local e = events[i]
        if e.Pressed and e.Player == 0 then
            onHit(e.Name, e.Ms)
        end
    end
end
```

## 텍스트 입력 핸들

`INPUT:CreateTextInput`이 반환하는, IME 조합을 포함해 입력된 텍스트를 모으는 화면 텍스트 필드입니다.

<div class="callout warn">
필드가 활성인 동안 프레임마다 한 번 Update를 호출하고 DisplayText를 직접 그리십시오. 한 번에 하나의 텍스트 입력만 활성으로 유지하십시오. Debug 빌드에서는 오버레이 창도 필드를 표시하지만, Release 빌드는 스스로 아무것도 표시하지 않습니다. iOS와 Android에서는 게임이 플랫폼의 네이티브 텍스트 대화 상자를 열며, 플레이어가 확인하면 Update가 true를 반환합니다.
</div>

| 메서드 | 설명 |
| --- | --- |
| `textInput:Update()  -> bool` | 이 프레임의 입력을 처리합니다. 플레이어가 Enter를 누르는 프레임에 true를 반환합니다. |
| `textInput.Text  -> string` | 현재 텍스트. 읽고 대입할 수 있습니다(nil은 빈 문자열이 됨). |
| `textInput.DisplayText  -> string` | 그리기용으로, 커서 위치에 깜빡이는 캐럿이 삽입된 현재 텍스트. |

```lua
local field, font

function onStart()
    font = TEXT:CreateGlyphCached(28)
end

function activate()
    field = INPUT:CreateTextInput("", 32)
end

function update()
    if field:Update() then
        saveName(field.Text)
    elseif INPUT:KeyboardPressed("Escape") then
        field.Text = ""
    end
end

function draw()
    font:Draw(field.DisplayText, 100, 100)
end

function onDestroy()
    font:Dispose()
end
```
