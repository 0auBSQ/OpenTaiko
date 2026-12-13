<!-- api/input.md -->

# Invoer

De druminvoer, het toetsenbord en de muis lezen, en tekstinvoer op het scherm.

## INPUT

Leest de ingestelde druminvoer, het ruwe toetsenbord en de muis, en maakt tekstinvoerwidgets. Beschikbaar in elk script.

<div class="callout warn">
Namen van druminvoer zijn de namen uit de toetsconfiguratie, vergeleken zonder onderscheid tussen hoofdletters en kleine letters: LRed, RRed, LBlue, RBlue (speler 1), LRed2P ... RBlue5P voor spelers 2-5, Clap, Clap2P ... Clap5P, LeftChange, RightChange, Decide, Cancel, en de systeemtoetsen (Capture, SongVolumeIncrease, SongVolumeDecrease, DisplayHits, DisplayDebug, QuickConfig, SortSongs, ToggleAutoP1, ToggleAutoP2, ToggleTrainingMode, CycleVideoDisplayMode, en de Training*-toetsen). Een onbekende naam geeft false terug. De drummethoden lezen welk apparaat de speler ook aan die invoer heeft gekoppeld in de toetsconfiguratie. INPUT vergelijkt toetsenbordtoetsnamen zonder onderscheid tussen hoofdletters en kleine letters met de toetsenlijst van de engine: letters A-Z, cijfers D0-D9, F1-F15, Space, Return, Escape, Tab, Backspace, Delete, UpArrow, DownArrow, LeftArrow, RightArrow, LeftShift, RightShift, LeftControl, RightControl, LeftAlt, RightAlt, Home, End, PageUp, PageDown, NumberPad0-9, en de andere standaardtoetsen. Muisposities zijn in logische coördinaten van het speloppervlak, gecorrigeerd voor letterboxing.
</div>

### Druminvoer

| Methode | Beschrijving |
| --- | --- |
| `INPUT:Pressed(input)  -> bool` | True in het frame waarin de invoer wordt ingedrukt. |
| `INPUT:Pressing(input)  -> bool` | True terwijl de invoer ingedrukt wordt gehouden. |
| `INPUT:Released(input)  -> bool` | True in het frame waarin de invoer wordt losgelaten. |
| `INPUT:Releasing(input)  -> bool` | True terwijl de invoer niet ingedrukt is. |
| `INPUT:RepeatWhilePressing(input, interval_seconds, callback)  -> nil` | Roep het elk frame aan. Terwijl de speler de invoer ingedrukt houdt, roept het eenmaal per `interval_seconds` `callback()` aan (de eerste aanroep komt na één interval) en het stopt wanneer de speler de invoer loslaat. |
| `INPUT:GetBindingCount(input)  -> int` | Hoeveel toewijzingen de speler de invoer in de toetsconfiguratie heeft gegeven (0 voor een onbekende naam). |
| `INPUT:GetBindingDevice(input, index)  -> string` | Het apparaat van de toewijzing op `index` (0 tot count - 1): Keyboard, Gamepad, Joystick, MidiIn of Mouse. Een lege string wanneer `index` buiten bereik ligt. |
| `INPUT:GetBindingName(input, index)  -> string` | De toets of knop van de toewijzing: een toetsnaam zoals `KeyboardPressed` hem neemt (Return, F), de knopnaam die de gamepad of joystick doorgeeft (A, Start, Button3), een MIDI-noot (C4[60]) of een muisknopnaam zoals `MousePressed` hem neemt. Een lege string wanneer `index` buiten bereik ligt. |
| `INPUT:GetEvents(part)  -> inputEvent[]` | De slagen en het loslaten van dit frame van de invoer van een deel van de toetsconfiguratie, het oudste eerst, elk met de tijd die de invoerthread ervoor heeft vastgelegd (de gebeurtenissen die het speelscherm beoordeelt). `part` is "Taiko" (de standaard: de trommels van spelers 1 tot en met 5, de Clap-toetsen, LeftChange, RightChange, Decide, Cancel en de Training*-toetsen) of "System" (Capture tot en met CycleVideoDisplayMode), vergeleken zonder onderscheid tussen hoofdletters en kleine letters. Geeft een .NET-array van invoergebeurtenissen terug (indexering vanaf 0, `.Length`); elke aanroep in een frame geeft de gebeurtenissen van dat frame. Een lege array voor een onbekend deel en tijdens de fade-in van een transitie, wanneer de stage geen invoer ontvangt. Een toets die aan meerdere inputs gekoppeld is, geeft per input een event: met de standaardtoetsen geeft F eerst Decide, dan LRed. |

### Toetsenbord

| Methode | Beschrijving |
| --- | --- |
| `INPUT:KeyboardPressed(key)  -> bool` | True in het frame waarin de toets wordt ingedrukt. |
| `INPUT:KeyboardPressing(key)  -> bool` | True terwijl de toets ingedrukt wordt gehouden. |
| `INPUT:KeyboardReleased(key)  -> bool` | True in het frame waarin de toets wordt losgelaten. |
| `INPUT:KeyboardReleasing(key)  -> bool` | True terwijl de toets niet ingedrukt is. |
| `INPUT:GetKeyboardEvents()  -> inputEvent[]` | De toetsaanslagen en het loslaten van toetsen van dit frame, het oudste eerst, elk met de tijd die de invoerthread ervoor heeft vastgelegd, als .NET-array van invoergebeurtenissen (indexering vanaf 0, `.Length`). Een lege array tijdens de fade-in van een transitie, wanneer de stage geen invoer ontvangt. |

### Muis

<div class="callout warn">
Knopnamen: left, right, middle, button4, button5, of een numerieke index (niet hoofdlettergevoelig). Posities zijn in coördinaten van het speloppervlak; de positie-getters geven -1 terug wanneer er geen muisapparaat bestaat. GetMouseDelta en GetScrollDelta geven de beweging sinds de vorige aanroep terug en resetten, dus roep elk ervan eenmaal per frame aan.
</div>

| Methode | Beschrijving |
| --- | --- |
| `INPUT:GetMouseX()  -> number` | Muis-x in coördinaten van het speloppervlak. |
| `INPUT:GetMouseY()  -> number` | Muis-y in coördinaten van het speloppervlak. |
| `INPUT:GetMouseXY()  -> number, number` | Muis-x en -y als twee retourwaarden. |
| `INPUT:IsMouseInside()  -> bool` | True wanneer de muis zich boven het gerenderde oppervlak bevindt en false wanneer ze boven een letterboxrand staat. |
| `INPUT:IsMouseActive()  -> bool` | True na echte muisbeweging, scrollwielactiviteit of een druk op een muisknop. Een druk op toetsenbord, gamepad, joystick of MIDI neemt de focus terug, waarna de aanwijzer minstens 8 pixels van zijn plek moet bewegen (of klikken of scrollen) om weer actief te worden; komen muis- en andere invoer in één peiling voor, dan wint de andere invoer. De toestand wordt gedeeld tussen menu's en scripts en blijft tot nieuwere invoer; deze methode geeft false terug zolang invoer geblokkeerd is. |
| `INPUT:GetSurfaceWidth()  -> int` | Breedte van het speloppervlak (de coördinaatruimte waarin scripts tekenen). |
| `INPUT:GetSurfaceHeight()  -> int` | Hoogte van het speloppervlak. |
| `INPUT:MousePressed(button)  -> bool` | True in het frame waarin de knop wordt ingedrukt. |
| `INPUT:MousePressing(button)  -> bool` | True terwijl de knop ingedrukt wordt gehouden. |
| `INPUT:MouseReleased(button)  -> bool` | True in het frame waarin de knop wordt losgelaten. |
| `INPUT:GetMouseDelta()  -> number, number` | Muisbeweging in vensterpixels sinds de vorige aanroep, als dx, dy. |
| `INPUT:GetScrollDelta()  -> number, number` | Wielbeweging in klikken sinds de vorige aanroep, als dx, dy (dy is positief bij omhoog scrollen). |
| `INPUT:SetMouseLocked(locked)  -> nil` | Vergrendelt en verbergt de cursor voor vrij rondkijken (true) of herstelt hem (false), en reset de basislijn van de delta. |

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

### Tekstinvoer

| Methode | Beschrijving |
| --- | --- |
| `INPUT:CreateTextInput(initialText, maxLength)  -> textInput` | Maakt een tekstinvoerwidget, vooraf gevuld met `initialText` en beperkt tot `maxLength` bytes UTF-8 (standaard 64). |

## Invoergebeurtenis

Eén slag of loslaten in de arrays die `INPUT:GetEvents` en `INPUT:GetKeyboardEvents` teruggeven.

<div class="callout warn">
Alle leden zijn alleen-lezen. Ms staat op de klok van `fps.ms` en ligt nooit na de aanroep die de gebeurtenis teruggaf; de invoerthread legt de tijd tot op de milliseconde vast. Voordat het geluidsapparaat bestaat, legt de invoerthread geen tijd vast en is Ms de tijd van de aanroep.
</div>

| Methode | Beschrijving |
| --- | --- |
| `inputEvent.Name  -> string` | De invoernaam zoals `Pressed` hem neemt (LRed, RBlue2P, Decide, Capture ...) of, bij een toetsenbordgebeurtenis, de toetsnaam zoals `KeyboardPressed` hem neemt (Return, F). |
| `inputEvent.Player  -> int` | De speler bij wie de invoer hoort (0 tot en met 4), of -1 voor invoer zonder speler (Decide, Cancel, LeftChange, RightChange, de Training*- en systeemtoetsen) en voor elke toetsenbordgebeurtenis. |
| `inputEvent.Pressed  -> bool` | True voor een slag, false voor loslaten. |
| `inputEvent.Ms  -> number` | De tijd die de invoerthread voor de gebeurtenis heeft vastgelegd, in ms op de klok van `fps.ms`. |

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

## Tekstinvoer-handle

Een tekstveld op het scherm, teruggegeven door `INPUT:CreateTextInput`, dat getypte tekst verzamelt, inclusief IME-samenstelling.

<div class="callout warn">
Roep Update eenmaal per frame aan terwijl het veld actief is en teken DisplayText zelf. Houd maar één tekstinvoer tegelijk actief. In Debug-builds toont een overlayvenster het veld ook; Release-builds tonen uit zichzelf niets. Op iOS en Android opent het spel het native tekstdialoogvenster van het platform, en geeft Update true terug wanneer de speler dat bevestigt.
</div>

| Methode | Beschrijving |
| --- | --- |
| `textInput:Update()  -> bool` | Verwerkt het typen van dit frame. Geeft true terug in het frame waarin de speler op Enter drukt. |
| `textInput.Text  -> string` | De huidige tekst. Leesbaar en toewijsbaar (nil wordt een lege string). |
| `textInput.DisplayText  -> string` | De huidige tekst met een knipperende caret op de cursorpositie ingevoegd, om te tekenen. |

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
