<!-- api/activities.md -->

# Modules en levenscyclus

De engine roept een vaste set callbacks aan in de Script.lua van een module. Deze pagina somt ze op, samen met de globals die activities, achtergronden en transities aansturen, en de counter-, camera- en diagnosehelpers die elke module ontvangt. Als je nog geen module hebt geschreven, lees dan eerst [Hoe modules werken](../getting-started.md).

## Levenscyclus-callbacks

De engine zoekt globale functies op het hoogste niveau op naam op in de Script.lua van elke module en roept ze op vaste momenten aan. De engine slaat een callback die je niet definieert over. De soort module bepaalt welke callbacks de engine aanroept.

<div class="callout warn">
Wanneer een skin laadt, maakt de engine de modules in deze volgorde aan en start ze: Transitions, Stages, Activities, ROActivities. Binnen elke soort voert de engine eerst de Script.lua van elke module uit (de code op het hoogste niveau), en roept daarna op elk ervan onStart aan. Activities en ROActivities zijn dus nog niet geladen terwijl de onStart van een stage draait, en een opzoeking daar geeft nil terug: zoek ze op in activate. Bij het wisselen van skin of bij het afsluiten draait onDestroy op Stages, daarna op ROActivities en Activities, en daarna op Transitions.
</div>

### Stages, Activities en ROActivities

| Methode | Beschrijving |
| --- | --- |
| `onStart()` | Eenmalig aangeroepen nadat de engine de module heeft aangemaakt, wat gebeurt bij het opstarten en opnieuw telkens wanneer de engine de skin laadt of herlaadt. Draait als een coroutine (zie LOADING hieronder); laad hier assets. |
| `activate(...)` | Stage: aangeroepen elke keer dat de engine de stage betreedt, als een coroutine. Activity/ROActivity: de host roept het aan via `handle:Activate(...)` met zijn eigen argumenten; de retourwaarden gaan terug naar de host. De engine vernieuwt de globals CHARACTERLIST en PUCHICHARALIST vlak voordat het draait. |
| `update(timestamp)` | Elk frame aangeroepen vóór draw; timestamp is de spelklok in milliseconden. Een stage ontvangt geen update meer zodra hij Exit heeft aangeroepen; draw blijft tijdens de fade-out draaien. Activity/ROActivity: de host roept het aan via `handle:Update()`. |
| `draw(...)` | Elk frame aangeroepen. Activity/ROActivity: de host roept het aan via `handle:Draw(...)` met zijn eigen argumenten; de retourwaarden gaan terug naar de host. |
| `deactivate(...)` | Stage: aangeroepen wanneer de engine de stage verlaat. Activity/ROActivity: de host roept het aan via `handle:Deactivate(...)`, of de module roept het op zichzelf aan via `DEACTIVATE()`; de retourwaarden gaan terug naar de host. |
| `afterSongEnum()` | Aangeroepen telkens wanneer de nummerenumeratie is afgerond, ook bij het opstarten en na een zachte of harde herlaadbeurt van de nummers, zelfs wanneer de module niet actief is. De engine vernieuwt de globals CHARACTERLIST en PUCHICHARALIST vlak voordat het draait. |
| `onDestroy()` | Aangeroepen voordat de engine de skin ontlaadt, zodat de module kan vrijgeven wat hij vasthoudt. |
| `reloadLanguage(lang)` | Aangeroepen op elke geladen module wanneer de speltaal verandert; lang is de nieuwe taalcode. |

### Achtergronden

Elk scherm host zijn eigen achtergronden. De sectie Achtergronden hieronder beschrijft het state-argument en de event-hooks.

| Methode | Beschrijving |
| --- | --- |
| `onStart()` | Eenmalig, synchroon aangeroepen, de eerste keer dat de host de achtergrond activeert. |
| `activate(state)` | Aangeroepen elke keer dat de host de achtergrond activeert; een heractivering draait onStart niet opnieuw. |
| `update(timestamp, state)` | Elk frame aangeroepen (niet terwijl de gameplay is gepauzeerd); timestamp is `state.timeStamp` in milliseconden. |
| `draw(state)` | Elk frame aangeroepen. |
| `reloadLanguage(lang)` | Aangeroepen wanneer de speltaal verandert. |

De engine roept afterSongEnum en onDestroy niet op achtergronden aan; wanneer de host een achtergrond vrijgeeft, geeft de engine de resources vrij die de achtergrond heeft aangemaakt.

### Transities

| Methode | Beschrijving |
| --- | --- |
| `onStart()` | Eenmalig aangeroepen wanneer de skin laadt, vóór de stages en activities, als een coroutine. |
| `fadeOut(t)` | Tekent de fade-out over de vertrekkende stage; t loopt van 0 tot 1. |
| `loading(progress, elapsed)` | Tekent het laadscherm; progress loopt van 0 tot 1, elapsed is de tijd in seconden sinds het laden begon. |
| `fadeIn(t)` | Tekent de fade-in over de nieuwe stage; t loopt van 0 tot 1. |
| `onDestroy()` | Aangeroepen voordat de engine de skin ontlaadt, na de stages en activities. |
| `reloadLanguage(lang)` | Aangeroepen wanneer de speltaal verandert. |

De sectie Transities hieronder beschrijft de timing van de fasen.

### Personages

De Script.lua van een personage definieert een andere set: loadAnimation, disposeAnimation, availableAnimation, setAnimationDuration, resetAnimationCounter, update, draw, getDrawSize, getAIBattlePosition, loadVoice, disposeVoice en playVoice. [Personages toevoegen](../guides/characters.md) behandelt die.

### Exit

Een functie die de engine alleen in Stage-scripts registreert; het aanroepen ervan vraagt de engine de stage te verlaten.

<div class="callout warn">
Alleen beschikbaar in Modules/Stages-scripts; hun host stuurt Activities en ROActivities aan, en die krijgen hem niet. Accepteert 0 tot 3 argumenten en verdraagt nil op elke positie. De aanroep zelf vraagt de exit aan; de meegeleverde stages schrijven `return Exit(...)` binnen update, zodat er verder niets meer in dat frame draait. target is "title", "play", "stage" of "legacy"; nil of elke andere waarde betekent "title". Wanneer target "stage" is, is name de Modules/Stages-module waarnaar je springt; wanneer target "legacy" is, is name een van "heya", "config", "exit" of "onlinelounge" (elke andere waarde gaat naar het titelscherm). transition noemt een Modules/Transitions-module; als je die weglaat of de engine hem niet kan vinden, gebruikt de engine de module met de naam "default", en als de skin helemaal geen transities heeft, speelt de engine een gewone zwarte fade-out af. De namen van stage en transitie geven de voorkeur aan de kant van de aanroeper: een stage van de skin vindt eerst de module met die naam in de skin, een stage in Global/Modules de globale, en elk valt terug op de andere kant. De sleutel "heya" blijft bestaan als alias: hij opent de `myroom`-module van de skin in Modules/Stages, of het titelscherm wanneer de skin er geen heeft.
</div>

| Methode | Beschrijving |
| --- | --- |
| `Exit(target?, name?, transition?)  -> number` | Vraagt de stage-exit richting de gegeven bestemming aan, met optioneel een doelmodule en een transitiemodule; geeft 0 terug. |

```lua
function update(timestamp)
    if INPUT:KeyboardPressed("S") then
        return Exit("stage", "mystage")        -- spring naar Modules/Stages/mystage
    end
    if INPUT:Pressed("Cancel") then
        return Exit("title", nil, "nokon_curtain")   -- terug naar het titelscherm via een benoemde transitie
    end
end
```

### STAGES

Globaal voor naamruimten van stages: een stage declareert een naamruimte, en elke module somt de stages van een naamruimte op, bijvoorbeeld om een menu te bouwen van de stages die ervoor gemaakt zijn.

<div class="callout warn">
In elke module geregistreerd als de globale STAGES, maar alleen een Stage-script heeft een naamruimte: in een andere module doet SetNamespace niets en geeft false terug. Een stage heeft één naamruimte tegelijk; een latere aanroep vervangt die, en nil of "" wist hem. De aanroep werkt bovenaan Script.lua, buiten elke functie, net als in elke callback; de top van Script.lua draait wanneer de engine de stage maakt bij het laden van de skin, zodat de stage al in de lijst staat voordat een onStart draait. De engine bewaart info als eenvoudige gegevens zonder ze te lezen: strings, getallen, booleans en tabellen daarvan, tot 8 niveaus genest; functies en engine-objecten vallen weg. ListNamespace geeft één item per stagenaam, de stage die Exit("stage", name) vanuit de aanroepende module zou openen: een skinmodule krijgt de stage van die naam uit de skin en een globale module de globale, elk met terugval op de andere kant, en die stage staat alleen in de lijst als hij de naamruimte declareerde. De items zijn op naam gesorteerd, en elke info is een verse kopie. Alle stages bestaan zodra de stages van de skin gemaakt zijn, dus som ze op in onStart of later; bovenaan Script.lua zijn alleen de stages die vóór de aanroeper gemaakt zijn er. [Eigen stages](../modules/custom-stages.md) beschrijft de naamruimte CStage, die de menu's Eigen stages van de skins tonen.
</div>

| Methode | Beschrijving |
| --- | --- |
| `STAGES:SetNamespace(namespace, info?)  -> boolean` | Declareert de naamruimte van de aanroepende stage, met een optionele info-tabel die teruggaat naar de stages die hem opsommen; false buiten een Stage-script. |
| `STAGES:SetResolution(width, height)  -> boolean` | Legt de resolutie vast waarin de aanroepende stage tekent. Wijkt die van de skin af, dan wordt alles wat de stage tekent naar die van de skin geschaald, gecentreerd en met dezelfde verhoudingen, zoals een hele skin van die resolutie; muiscoördinaten, `INPUT:GetSurfaceWidth/Height` en clips volgen, en een ROActivity van de skin die hij opent houdt de resolutie van de skin. 0 wist hem; false buiten een Stage-script. |
| `STAGES:ListNamespace(namespace)  -> table` | De stages van de naamruimte als een array van `{ name, isGlobal, info }`-tabellen, vanaf 1 geïndexeerd: de mapnaam, true voor een stage in Global/Modules/Stages, en de gedeclareerde info (een lege tabel als er geen gegeven is). |

```lua
-- Modules/Stages/color_tool/Script.lua, at the top
STAGES:SetNamespace("MyTools", { title = { en = "Colour picker", fr = "Pipette" } })
STAGES:SetResolution(1920, 1080)

-- another stage lists them
function activate()
    for _, s in ipairs(STAGES:ListNamespace("MyTools")) do
        debugLog(s.name .. (s.isGlobal and " (global)" or ""))
    end
end
```

### LOADING

Laadbalkhelper voor de callbacks die als coroutine draaien: onStart van elke soort module, en activate van een Stage.

<div class="callout warn">
Gedefinieerd als de LOADING-global in elke module. Deze callbacks draaien op een coroutine die de engine beheert en elk frame hervat: de engine yieldt automatisch zodra een hervatting haar tijdbudget heeft opgebruikt, en je kunt ook zelf yielden met coroutine.yield(progress) of LOADING:Tick(sub). Blokken die je met LOADING:Add registreert, draaien in volgorde nadat de body van de callback is teruggekeerd, en de balk gaat na elk blok vooruit; het gewicht van een blok is zijn aandeel in de balk (standaard 1). LOADING:Tick(sub) yieldt één frame vanuit een blok en rapporteert een fractie van 0 tot 1 binnen dat blok. Buiten een coroutine-callback (de activate van een Activity of ROActivity, of welke update of draw dan ook) werpt LOADING:Tick een Lua-fout op omdat er niets is om naartoe te yielden, en blokken die met LOADING:Add in de wachtrij zijn gezet, draaien nooit.
</div>

| Methode | Beschrijving |
| --- | --- |
| `LOADING:Add(fn)  -> nil` | Registreert een laadblok dat draait nadat de callback is teruggekeerd. |
| `LOADING:Add(label, fn)  -> nil` | Registreert een laadblok met label. |
| `LOADING:Add(label, weight, fn)  -> nil` | Registreert een laadblok met label en een expliciet gewicht. |
| `LOADING:Tick(sub)  -> nil` | Yieldt één frame binnen een blok en rapporteert een subvoortgangsfractie van 0 tot 1 binnen het huidige blok. |

```lua
function onStart()
    LOADING:Add("textures", 3, function()
        for i, name in ipairs(names) do
            tx[name] = TEXTURE:CreateTexture(name)
            LOADING:Tick(i / #names)
        end
    end)
    LOADING:Add("sounds", 1, function()
        bgm = SOUND:CreateBGM("Sounds/BGM.ogg")
    end)
end
```

## Activities

### ACTIVITY

Global om een geladen Activity op naam op te zoeken.

<div class="callout warn">
Geregistreerd als de ACTIVITY-global in elke module behalve ROActivities en achtergronden, waar hij nil is; die modules gebruiken ROACTIVITY. De engine laadt Activities uit Modules/Activities/{name}. ACTIVITY stelt ook GetROActivity beschikbaar, dat zich gedraagt als ROACTIVITY:GetROActivity. Een opzoeking geeft de voorkeur aan de kant van de aanroeper: een module van de skin krijgt de Activity met die naam uit de skin, een module in Global/Modules die uit Global/Modules/Activities, en elk valt terug op de andere kant als de eigen kant er geen heeft. Een Lib-bestand zoekt vanaf de kant van de module die het met require heeft geladen.
</div>

| Methode | Beschrijving |
| --- | --- |
| `ACTIVITY:GetActivity(name)  -> activity handle` | Geeft de handle van de geladen Activity met de gegeven mapnaam terug, of nil als er geen is geladen. |
| `ACTIVITY:GetROActivity(name)  -> activity handle` | Hetzelfde als ROACTIVITY:GetROActivity. |

### ROACTIVITY

Global om een geladen alleen-lezen Activity (ROActivity) op naam op te zoeken.

<div class="callout warn">
Geregistreerd als de ROACTIVITY-global in elke module. De engine laadt ROActivities uit Modules/ROActivities/{name} en geeft ze de alleen-lezen globals CONFIG, DATABASE en GetSaveFile, zodat hun scripts de spelstatus niet kunnen wijzigen (zie de sectie over alleen-lezen modules van Hoe modules werken). Activities en ROActivities zijn singletons op naam: één instantie per map, die elke host deelt. GetROActivity geeft op dezelfde manier als ACTIVITY:GetActivity de voorkeur aan de kant van de aanroeper, tussen Modules/ROActivities en Global/Modules/ROActivities.
</div>

| Methode | Beschrijving |
| --- | --- |
| `ROACTIVITY:GetROActivity(name)  -> activity handle` | Geeft de handle van de geladen ROActivity met de gegeven mapnaam terug, of nil als er geen is geladen. |

### Activity-handle

Het object dat ACTIVITY:GetActivity en ROACTIVITY:GetROActivity teruggeven. Een host gebruikt het om de callbacks van de module aan te sturen.

<div class="callout warn">
Activate, Deactivate en Draw sturen hun argumenten door naar de callbacks activate, deactivate en draw van de module. Update roept update aan met de huidige speltijd in milliseconden. Elk ervan geeft de waarden terug die de callback teruggaf, als een array geïndexeerd vanaf 0, of nil wanneer de callback niets teruggaf of niet is gedefinieerd; lees de eerste waarde met `result[0]`. Call roept elke globale functie aan die het script van de module definieert.
</div>

| Methode | Beschrijving |
| --- | --- |
| `handle.IsActive  -> boolean` | True nadat Activate heeft gedraaid en totdat Deactivate (of de eigen DEACTIVATE() van de module) heeft gedraaid. |
| `handle:Activate(...)  -> array` | Roept de activate-callback van de module aan met de gegeven argumenten. |
| `handle:Deactivate(...)  -> array` | Roept de deactivate-callback van de module aan met de gegeven argumenten. |
| `handle:Update()  -> array` | Roept de update-callback van de module aan met de huidige speltijd in milliseconden. |
| `handle:Draw(...)  -> array` | Roept de draw-callback van de module aan met de gegeven argumenten. |
| `handle:Call(functionName, ...)  -> array` | Roept de benoemde globale functie van het modulescript aan met de gegeven argumenten. |

```lua
local act = nil

function activate()
    if act == nil then act = ACTIVITY:GetActivity("song_select_core") end
    act:Activate()
end

function update(timestamp)
    local result = act:Update()
    local signal = result ~= nil and result[0] or nil
    if signal == "play" then return Exit("play", nil) end
    if signal == "cancel" then return Exit("title", nil) end
end

function draw()
    act:Draw()
end

function deactivate()
    act:Deactivate()
end
```

### DEACTIVATE

Functie die de engine binnen Activity- en ROActivity-scripts registreert; ze laat de module zichzelf deactiveren.

<div class="callout warn">
Het aanroepen markeert de module als inactief (handle.IsActive wordt false) en draait de eigen deactivate-callback van de module. De meegeleverde dialoogvensters roepen hem aan wanneer de speler bevestigt of annuleert, en de host let op IsActive om te weten dat het dialoogvenster is gesloten.
</div>

| Methode | Beschrijving |
| --- | --- |
| `DEACTIVATE(...)` | Deactiveert de huidige module en roept haar deactivate-callback aan met de gegeven argumenten. |

### ROActivities gehost door de engine

De engine zoekt sommige ROActivities op vaste mapnaam op en stuurt ze zelf aan. Een skin vervangt er een door een Modules/ROActivities-map met die naam mee te leveren; de hieronder vermelde aanroeppunten van de engine leggen vast welke callbacks hij moet definiëren. Wanneer er een ontbreekt, tekent de engine de bijbehorende functie niet.

| Naam | Wat de engine aanroept |
| --- | --- |
| `nameplate` | `activate(player, name, title, dan, data)` wanneer het plaatje van een speler verandert; `update()` eenmaal per frame; `draw(mode, ...)` met mode 0 = volledig plaatje `(x, y, opacity, player, side)`, 1 = dan-plaatje `(x, y, opacity, danGrade, textTexture)`, 2 = titelplaatje `(x, y, opacity, type, textTexture, rarity, nameplateId)`. |
| `modal` | `activate(player, rarity, modalType, ...)` voor elke ontgrendelmodal in de wachtrij, daarna `update()` en `draw()` elk frame. Het script roept DEACTIVATE() aan om de modal te sluiten; de engine activeert dan de volgende. |
| `modicons` | `activate()` eenmalig, daarna `draw(x, y, player, layout, alpha)` met layout "menu" of "game". De MODICONS-global omhult dit. |
| `danplate` | `draw(x, y, opacity, danTick, r, g, b, titleText)` op het resultatenscherm en in dan-cursussen. |
| `results_tower` | `activate(info)` bij het openen van het torenresultaat, met de play als LuaResultInfo (alleen-lezen getters zoals `ReachedFloor`, `TotalFloors`, `Lives`, `TowerRank`, `IsNewBestFloor`, `GetScore(player)`); `update()` en `draw()` elk frame; `skip()` via Call bij bevestigen, geeft true terug zolang het nog animeert (die bevestiging slaat dan alleen over); `deactivate()`. |
| `results_regular` | `activate(info)` bij het openen van het resultaat van een play, ook van een AI-gevecht, met de play als LuaResultInfo (getters per speler vanaf 0 zoals `GetGauge(p)`, `GetClearType(p)`, `GetScoreRank(p)`, `GetScore(p)`, en `IsAIBattle`, `GetAISectionEnd(i)`); `update()` en `draw()` elk frame, de resultaatachtergrond inbegrepen; `skip()` via Call bij bevestigen, geeft true terug zolang het nog animeert; `deactivate()`. |
| `results_dan` | `activate(info)` bij het openen van het resultaat van een dan-play, met de play als LuaResultInfo (`DanResult`, `DanCombo`, `GetDanSong(i)`, `GetExam(i)`, `exam:GetSong(i)`, `exam.PreviousBestAmount`, `DanGradeChange`, `DanGrade`); `update()` en `draw()` elk frame, de dan-resultaatachtergrond inbegrepen; `skip()` via Call bij bevestigen, geeft true terug zolang het nog animeert; daarna `advance()` via Call bij bevestigen, geeft true terug wanneer het vóór de beloningspop-ups nog een scherm toont (de engine heeft een nieuwe of betere dan-graad al op het naambord gezet, dus de module tekent `PreviousNameplateDan` tot hij die onthult); `swap()` via Call bij links of rechts, geeft true terug wanneer het tussen zijn schermen wisselt; `deactivate()`. |
| `tower_hud` | `activate(maxFloor)` bij de start van een torenspel; `update()` en `draw()` elk frame boven de bovenste achtergrond; `deactivate()`. Het leest de verdieping en de levens uit PLAYSTATE. |
| `popup_menu` | `activate(title, items, fontSize, ...)` waarbij items de labels zijn, samengevoegd met regeleinden, gevolgd door de PopupMenu-skinposities; de laatste twee zijn de waardekolom (`PopupMenu_MenuItem_Value`). Een label mag `name<TAB>value` zijn: teken de waarde in die kolom, of direct na de naam wanneer het script geen waardepositie krijgt. `draw(selected)` elk frame; `deactivate()` bij sluiten. |
| `config_ui` | `activate(model)` met het instellingenmodel; `update()` elk frame, dat "exit" teruggeeft om het instellingenscherm te verlaten, eventueel gevolgd door de naam van de Modules/Transitions-module voor de terugweg (de gewone fade speelt in plaats daarvan wanneer een wijziging van skin, resolutie of geluidsapparaat nog moet worden toegepast); `draw()`; `reload(model)` via Call wanneer de engine het model opnieuw opbouwt; `deactivate()`. |
| `song_enum` | `activate()`, daarna `draw(isCommandSongDataGet, done, total)` elk frame terwijl de nummerscan draait; `deactivate()`. |
| `cutscene` | `activate(paths, fadeOutSeconds)` met de videobestanden op volgorde en een fade naar zwart na de laatste (0 voor geen); `update()` elk frame, geeft "finished" terug zodra elke video is afgespeeld en de fade voorbij is; `draw()`; `deactivate()`. Speelt elk bestand met zijn eigen audiospoor en beheert de pauzepopup; waar de cutscene voor dient bepaalt de aanroeper. |

De drie results-ROActivities spelen de muziek van het resultatenscherm zelf af. Zolang een beloningspop-up wordt getoond, dempt de engine die via Call met `setMusicLevel(percent)`, van 0 tot 100. Zodra het scherm naar zwart is vervaagd, deactiveert de engine de module en stopt de muziek mee.

### Resultaatinfo

Het LuaResultInfo-object dat de resultaatstage doorgeeft aan de activate-callback van results_tower, results_regular en results_dan.

<div class="callout warn">
De resultaatstage vult het nadat de play is opgeslagen, en daarna verandert het niet meer. Elk lid is alleen-lezen: eigenschappen gebruiken de puntsyntaxis (`info.Title`), methoden de dubbelepuntsyntaxis. Spelerargumenten beginnen bij 0; buiten bereik geeft een methode 0, false of een lege string terug. Een lid met een modulenaam wordt alleen voor dat scherm gevuld; op de andere houdt het die standaardwaarde.
</div>

| Methode | Beschrijving |
| --- | --- |
| `info.Title  -> string` | De titel van de chart. |
| `info.Subtitle  -> string` | De ondertitel van de chart. |
| `info.PlayerCount  -> number` | Aantal spelers (1 bij de toren- en dan-resultaten). |
| `info.PlayerSide  -> number` | De naamplaatkant van speler 1: 1 als die aan de blauwe kant speelt, anders 0. |
| `info:GetGoodCount(player)  -> number` | Good-slagen. |
| `info:GetOkCount(player)  -> number` | Ok-slagen. |
| `info:GetBadCount(player)  -> number` | Bad-slagen. |
| `info:GetRollCount(player)  -> number` | Roffelslagen. |
| `info:GetMaxCombo(player)  -> number` | Hoogste combo. |
| `info:GetADLibCount(player)  -> number` | Geraakte AD-LIB-noten. |
| `info:GetBoomCount(player)  -> number` | Geraakte bommen. |
| `info:GetScore(player)  -> number` | Eindscore. |
| `info:GetPreviousBestScore(player)  -> number` | De beste score van de speler op deze chart en moeilijkheid voordat deze play werd opgeslagen, 0 als er geen is. |
| `info:IsSaved(player)  -> boolean` | True wanneer de play in de save van de speler is opgenomen (nooit op auto, bij een bekeken replay of bij een dan die tijdens het spel is gebouwd, zoals die van de pagode). |
| `info:GetDifficulty(player)  -> number` | results_regular: de gespeelde moeilijkheid, 0 Easy tot 4 Extra. |
| `info:GetGauge(player)  -> number` | results_regular: de zielmeter aan het einde van de play, 0 tot 100. |
| `info:GetGaugeType(player)  -> number` | results_regular: 0 normaal, 1 moeilijk, 2 extreem. |
| `info:GetNorma(player)  -> number` | results_regular: de meterwaarde vanaf waar een normale meter slaagt. |
| `info:GetKillZone(player)  -> number` | results_regular: de killzone van de extreme meter, 0 tot 100 (0 bij de andere meters). |
| `info:GetClearType(player)  -> number` | results_regular: 0 niet gehaald, 1 gehaald met hulp, 2 gehaald, 3 full combo, 4 perfect. |
| `info:GetScoreRank(player)  -> number` | results_regular: 0 geen, dan de scorerangen van 1 tot 7. |
| `info:IsCleared(player)  -> boolean` | results_regular: true wanneer de play gehaald is; in een AI-gevecht, wanneer speler 1 won. |
| `info:GetSpeechText(player, mood)  -> string` | results_regular: de resultaatzin van het personage van de speler voor een stemming, 0 (slechtst) tot 5 (perfect). |
| `info.IsAIBattle  -> boolean` | results_regular: true bij een AI-gevecht. |
| `info.AISectionCount  -> number` | results_regular: de secties van het AI-gevecht. |
| `info:GetAISectionEnd(section)  -> number` | results_regular: hoe een sectie (vanaf 0) eindigde: 0 niet tot het einde gespeeld, 1 gewonnen, 2 verloren. |
| `info.TowerType  -> string` | results_tower: de TOWERTYPE van de chart, "" als die er geen noemt. |
| `info.TowerSide  -> number` | results_tower: 0 Sweet, 1 Spicy. |
| `info.ReachedFloor  -> number` | results_tower: de bereikte verdieping. |
| `info.TotalFloors  -> number` | results_tower: de verdiepingen van de toren. |
| `info.Lives  -> number` | results_tower: de resterende levens. |
| `info.MaxLives  -> number` | results_tower: de levens bij de start. |
| `info.TowerRank  -> number` | results_tower: 0 geen, dan 1 tot 7: 10, 25, 50 en 75 %, gehaald, full combo, perfect. |
| `info.PreviousBestFloor  -> number` | results_tower: de beste verdieping voordat deze play werd opgeslagen. |
| `info.IsNewBestFloor  -> boolean` | results_tower: true wanneer een opgeslagen play de beste verdieping verbeterde. |
| `info.IsNewBestScore  -> boolean` | results_tower: true wanneer een opgeslagen play de beste score verbeterde. |
| `info.IsTired  -> boolean` | results_tower: true wanneer de play eindigde met een vermoeid torenpersonage (weinig levens over). |
| `info.Bpm  -> number` | results_tower: de BPM waarop de play eindigde. |
| `info.DanTick  -> number` | results_dan: de streepjes van het dan-plaatje (DANTICK). |
| `info.DanTickColor  -> color` | results_dan: de kleur van de streepjes (DANTICKCOLOR). |
| `info.DanResult  -> number` | results_dan: 0 gezakt, 1 geslaagd (rood), 2 geslaagd (goud). |
| `info.DanCombo  -> number` | results_dan: 0, 1 geen Bad (full combo), 2 geen Bad en geen Ok (perfect). |
| `info.TotalHits  -> number` | results_dan: Good-, Ok- en roffelslagen samen. |
| `info.DanSongCount  -> number` | results_dan: de nummers van de dan. |
| `info.DanSongReached  -> number` | results_dan: het nummer waarop de play eindigde, vanaf 0. |
| `info.DanExamSong  -> number` | results_dan: het nummer waarvan de examens per nummer het laatst getoond werden, vanaf 0. |
| `info:GetDanSong(song)  -> dan song` | results_dan: nummer i van de dan (vanaf 0), of nil. |
| `info.ExamCount  -> number` | results_dan: de examens van de dan. |
| `info:GetExam(exam)  -> dan exam` | results_dan: examen i (vanaf 0, in de volgorde van de chart), of nil. |
| `info.DanGradeChange  -> number` | results_dan: 0 geen, 1 een nieuwe dan-graad, 2 een betere graad op een eerder gehaalde dan (goud, of een betere clear). De engine zet een nieuwe of betere graad op het naambord van de speler. |
| `info.DanGrade  -> dan grade` | results_dan: de graad van de dan in de save na deze play; zijn Title is "" als de dan nooit gehaald is. |
| `info.PreviousNameplateDan  -> dan grade` | results_dan: de dan-graad die het naambord vóór deze play toonde (Title "" voor geen). |

### Dan-nummer

Het object dat info:GetDanSong teruggeeft, alleen-lezen.

| Methode | Beschrijving |
| --- | --- |
| `song.Title  -> string` | De titel van het nummer; "???" voor een nummer dat de chart verborgen houdt, tot het bereikt is of de dan gehaald is. |
| `song.Subtitle  -> string` | De ondertitel van het nummer; "" voor een nummer dat de chart verborgen houdt, tot het bereikt is of de dan gehaald is. |
| `song.Difficulty  -> number` | 0 Easy tot 4 Extra. |
| `song.Level  -> number` | Het niveau van het nummer. |
| `song.LevelDecimal  -> number` | Het niveau met decimalen (bijv. 10.5); het hele niveau als de dan er geen geeft. |
| `song.Good  -> number` | Good-slagen in het nummer. |
| `song.Ok  -> number` | Ok-slagen in het nummer. |
| `song.Bad  -> number` | Bad-slagen in het nummer. |
| `song.Roll  -> number` | Roffelslagen in het nummer. |

### Dan-examen

Het object dat info:GetExam en exam:GetSong teruggeven, alleen-lezen: een examen zoals de play eindigde.

| Methode | Beschrijving |
| --- | --- |
| `exam.Type  -> number` | 0 meter, 1 Good, 2 Ok, 3 Bad, 4 score, 5 roffels, 6 slagen, 7 combo, 8 nauwkeurigheid, 9 AD-LIB, 10 BOOM; LANG:GetExamName(type) geeft de naam. |
| `exam.Range  -> number` | 0 minstens Value, 1 minder dan Value. |
| `exam.Value  -> number` | De waarde om te slagen (rood). |
| `exam.Amount  -> number` | De getoonde waarde; bij een "minder dan"-examen wat er over was voordat je zakte. |
| `exam.PreviousBestAmount  -> number` | De beste Amount van de speler op dit examen voordat deze play werd opgeslagen, in dezelfde termen (groter is beter); -1 als er geen is. Bij een examen per nummer heeft elk nummer (exam:GetSong) zijn eigen. |
| `exam.Percent  -> number` | Amount ten opzichte van Value, 0 tot 100. |
| `exam.Status  -> number` | 0 gezakt, 1 geslaagd, 2 geslaagd met goud. |
| `exam.IsPerSong  -> boolean` | True bij een examen dat per nummer wordt beoordeeld; het examen zelf is dan dat van het laatste nummer. |
| `exam:GetSong(song)  -> dan exam` | Het examen per nummer op nummer i (vanaf 0), of nil. |

### Dan-graad

Het object dat info.DanGrade en info.PreviousNameplateDan teruggeven, alleen-lezen.

| Methode | Beschrijving |
| --- | --- |
| `grade.Title  -> string` | De titel van de dan zoals het naambord die toont (tot de eerste vier tekens van de charttitel); "" voor geen. |
| `grade.Gold  -> boolean` | true bij een gouden pass. |
| `grade.Tier  -> number` | 0 clear, 1 full combo, 2 perfect. |

## Achtergronden

### Achtergrondmodule

Een Script.lua die één schermachtergrond, gameplaylaag, mob, clear-animatie of kusudama-effect tekent, gehost door de eigen schermen van de engine.

<div class="callout warn">
Achtergronden staan buiten de map Modules, onder de map Graphics van de skin, in de map van het scherm dat ze aankleden, bijvoorbeeld Graphics/0_Startup/Script.lua, Graphics/5_Game/5_Background/Normal/Up/{variant}/Script.lua, Graphics/5_Game/5_Background/Normal/Down/{variant}/Script.lua, Graphics/5_Game/3_Mob/{variant}/Script.lua, Graphics/5_Game/9_End/{result}/Script.lua en Graphics/5_Game/11_Balloon/Kusudama/Script.lua. Waar een map meerdere varianten bevat, kiest de engine er bij elke spelbeurt een willekeurig (of uit de scènepreset van de chart). Het hostscherm maakt een achtergrondinstantie aan (de gameplay-achtergronden elke keer dat de engine het spelscherm betreedt) en geeft haar samen met het scherm vrij, dus tijdens de gameplay zijn er meerdere tegelijk actief. Een achtergrondscript ontvangt dezelfde globals als een ROActivity (alleen-lezen CONFIG, DATABASE en GetSaveFile; geen ACTIVITY). De onderstaande event-hooks zijn optioneel, en de engine roept elk ervan eenmaal aan wanneer zijn gebeurtenis plaatsvindt. Bij de toren benoemt de `TOWERTYPE` van de chart de map Down. Een resultatenmodule tekent de achtergrond van zijn eigen scherm; Graphics/6_Result/Script.lua (Graphics/6_Result/AIBattle/Script.lua bij een AI-gevecht) en Graphics/7_DanResult/Script.lua gebruikt alleen een skin zonder results_regular of results_dan.
</div>

| Methode | Beschrijving |
| --- | --- |
| `clearIn(player)` | Gameplay-achtergronden Up en Down: de gauge van de speler heeft de clear-zone bereikt. |
| `clearOut(player)` | Gameplay-achtergronden Up en Down: de gauge van de speler is uit de clear-zone gezakt. |
| `playEndAnime(player)` | Clear-animaties (Graphics/5_Game/9_End): de eindanimatie start voor de speler. |
| `kusuIn()` / `kusuBroke()` / `kusuMiss()` | Kusudama: de ballon verschijnt, de speler breekt hem, of de speler mist hem. |
| `skipAnime()` | Resultaatachtergrond: de speler heeft de resultaatanimatie overgeslagen. |

### Achtergrondstatus

Het object dat de host aan activate, update en draw van een achtergrond doorgeeft.

<div class="callout warn">
Eén instantie per host, die de host elk frame ter plekke bijwerkt. De arrayvelden delen de per-speler-arrays van de engine en zijn geïndexeerd vanaf 0 (`state.gauge[0]` is speler 1). Alleen gameplayhosts vernieuwen de gameplayvelden; andere hosts laten ze op hun standaardwaarden, en timeStamp blijft -1 buiten de gameplay. De state bevat geen frametiming: lees de fps-global.
</div>

| Methode | Beschrijving |
| --- | --- |
| `state.playerCount  -> number` | Aantal spelers. |
| `state.p1IsBlue  -> boolean` | True wanneer speler 1 de blauwe kant gebruikt. |
| `state.lang  -> string` | Huidige taalcode. |
| `state.simplemode  -> boolean` | True wanneer Simple Mode aan staat. |
| `state.puchicharaRarities  -> string[]` | Zeldzaamheid van de puchichara van elke speler. |
| `state.characterRarities  -> string[]` | Zeldzaamheid van het personage van elke speler. |
| `state.isClear  -> boolean[]` | Of elke speler zich momenteel in de clear-zone bevindt. In een dan met de normale gauge wordt het waar bij de eerste hit en onwaar zodra het spel of een examen mislukt. |
| `state.gauge  -> number[]` | De gaugewaarde van elke speler. |
| `state.bpm  -> number[]` | De huidige BPM van elke speler. |
| `state.gogo  -> boolean[]` | Of elke speler zich in go-go-time bevindt. |
| `state.towerNightNum  -> number` | Dag-naar-nachtfactor van de toren, van 0 tot 1. |
| `state.towerFloor  -> number` | Verdieping die gespeeld wordt, vanaf 0 (torenspel). |
| `state.towerMaxFloor  -> number` | Aantal verdiepingen van de chart (torenspel). |
| `state.battleState  -> number` | Statuscode van het AI-gevecht. |
| `state.battleWin  -> boolean` | True wanneer de speler het AI-gevecht aan het winnen is. |
| `state.timeStamp  -> number` | Met de chart gesynchroniseerde tijd in seconden; -1 buiten de gameplay. |
| `state.paused  -> boolean` | True terwijl de gameplay is gepauzeerd. |
| `state.player  -> number` | De speler waarvoor een per-speler-host (clear-animaties) tekent. |
| `state.hitRing  -> number` | Aantal recente hits dat hitNote, hitBig en hitJudge bewaren (32). |
| `state.hitCount  -> number[]` | Hits van elke speler sinds de achtergrond startte: beoordeelde noten (missers inbegrepen), roffelslagen en geknapte ballonnen. De n-de hit, geteld vanaf 0, staat op index n % hitRing van hitNote, hitBig en hitJudge. |
| `state.hitNote  -> string[][]` | Noot van elke bewaarde hit, per speler: "don", "ka" of "kadon". |
| `state.hitBig  -> boolean[][]` | True wanneer de bewaarde hit een grote noot was, per speler. |
| `state.hitJudge  -> string[][]` | Beoordeling van elke bewaarde hit, per speler: "perfect", "great", "good", "poor", "miss", "roll" of "balloon". |
| `state.landCount  -> number[]` | Vliegende noten van elke speler die sinds de start van de achtergrond het einde van hun vlucht hebben bereikt. |
| `state:SetFlyTarget(player, x, y)` | Zolang deze gameplay-achtergrond wordt getoond, landen de vliegende noten van de speler op (x, y) in schermpixels en blijft het landingseffect van de skin weg. |
| `state:ClearFlyTarget(player)` | De vliegende noten van de speler landen weer op de gebruikelijke plek van de skin. |
| `state:SetCrowdHidden(hidden)` | Zolang deze gameplay-achtergrond wordt getoond, laat true de dansers en de mob weg, die over de onderste achtergrond worden getekend; false tekent ze weer. Een nieuwe achtergrond begint met hen erbij. |

## Transities

### Transitiemodule

Een Modules/Transitions/{name}/Script.lua die de fasen fade-out, laden en fade-in tussen twee stages tekent.

<div class="callout warn">
Het derde argument van Exit kiest de transitie; de engine gebruikt "default" wanneer de aanroep er geen noemt of de engine de naam niet kan vinden. Het laden naar de gameplay na Exit("play") gebruikt altijd de transitie met de naam "song_loading", of "default" wanneer de skin die niet heeft. De engine doorloopt de fasen in volgorde: hij roept fadeOut(t) elk frame over de vertrekkende stage aan tot t 1 bereikt, ontkoppelt daarna de vertrekkende stage en laadt de nieuwe terwijl hij elk frame loading(progress, elapsed) aanroept, en roept daarna fadeIn(t) over de nieuwe stage aan tot t 1 bereikt. Elke fade duurt 0,5 seconde tenzij het script FADE_OUT_SECONDS of FADE_IN_SECONDS instelt; de engine negeert een waarde die geen positief getal is. Bij een stagewissel roept de engine loading pas aan zodra het laden langer dan 0,5 seconde heeft geduurd; daarvóór roept hij fadeOut(1) aan, zodat korte laadbeurten geen laadscherm laten flitsen. Het pad voor het laden van een nummer toont de laadfase meteen. Een BGM die de nieuwe stage tijdens het laden of de fade-in start, wacht en speelt wanneer de fade-in eindigt, behalve bij het laden naar de gameplay; de eigen geluiden van de transitie spelen meteen. Tijdens de fade-in ontvangt de nieuwe stage geen invoer, behalve wanneer de fade-in de gameplay toont. Als de speler het laden naar de gameplay annuleert, keert de engine terug naar de songselectie en toont die met fadeIn(t); elke overgang eindigt dus met een aanroep van fadeIn(1).
</div>

| Methode | Beschrijving |
| --- | --- |
| `FADE_OUT_SECONDS  -> number` | Optionele global op het hoogste niveau: duur van de fade-out in seconden. |
| `FADE_IN_SECONDS  -> number` | Optionele global op het hoogste niveau: duur van de fade-in in seconden. |

```lua
FADE_OUT_SECONDS = 0.3
FADE_IN_SECONDS = 0.3

local pixel = nil

local function cover(alpha)
    pixel:SetColor(0, 0, 0)
    pixel:SetOpacity(alpha)
    pixel:SetScale(8000, 8000)
    pixel:Draw(0, 0)
end

function onStart()
    pixel = TEXTURE:CreateTexture("pixel.png")
end

function fadeOut(t) cover(t) end
function fadeIn(t) cover(1.0 - t) end
function loading(progress, elapsed) cover(1.0) end

function onDestroy()
    if pixel ~= nil then pixel:Dispose() end
end
```

## Timing en camera

### COUNTER

Factory voor animatiecounters die een waarde in de tijd van een begin- naar een eindwaarde bewegen.

<div class="callout warn">
Geregistreerd als de COUNTER-global. Een counter gaat alleen vooruit wanneer je Tick aanroept, met de framedelta gedeeld door interval, waarbij interval het aantal seconden per eenheid van waarde is. Het teken van interval moet bij de richting passen: positief wanneer end groter is dan begin, negatief wanneer het kleiner is. Als de tekens niet overeenkomen, verwisselt de counter de uiteinden en eindigt hij bij zijn eerste tick. CreateCounterDuration neemt de totale duur en kiest het teken zelf. Een interval van nul of gelijke begin- en eindwaarden beëindigt de counter bij zijn eerste tick. De counter roept de optionele functie ended aan wanneer de waarde het einde bereikt, en eenmaal per voltooide cyclus bij herhalen of stuiteren.
</div>

| Methode | Beschrijving |
| --- | --- |
| `COUNTER:CreateCounter(begin, end, interval, ended?)  -> counter` | Maakt een counter die van begin naar end beweegt met interval seconden per eenheid en bij voltooiing ended aanroept. |
| `COUNTER:CreateCounterDuration(begin, end, seconds, ended?)  -> counter` | Maakt een counter die in het gegeven aantal seconden van begin naar end beweegt; geeft een lege counter terug als seconds niet positief is of begin gelijk is aan end. |
| `COUNTER:EmptyCounter()  -> counter` | Maakt een inerte counter waarvan de waarde op 0 blijft, bruikbaar als placeholder. |

### Counter-handle

Een counter gemaakt door COUNTER.

<div class="callout warn">
Lees elk frame Value en roep elk frame Tick aan om hem te laten vorderen; een counter die je niet hebt gestart, of die is gestopt, negeert Tick. Begin, End en Interval zijn leesbare en schrijfbare velden. SetLoop en SetBounce sluiten elkaar uit. SetEasing vormt alleen de gerapporteerde Value; de counter blijft eronder lineair vorderen. Listeners ontvangen de huidige waarde bij elke tick, inclusief de laatste.
</div>

| Methode | Beschrijving |
| --- | --- |
| `counter.Value  -> number` | De huidige waarde, met easing toegepast als die is ingesteld; een toewijzing laat de counter springen. |
| `counter.Begin  -> number` | De beginwaarde (leesbaar en schrijfbaar). |
| `counter.End  -> number` | De eindwaarde (leesbaar en schrijfbaar). |
| `counter.Interval  -> number` | Seconden per eenheid van waarde (leesbaar en schrijfbaar). |
| `counter:Start()  -> nil` | Zet de waarde terug op Begin en begint te ticken. |
| `counter:Resume()  -> nil` | Begint te ticken zonder de waarde te resetten. |
| `counter:Stop()  -> nil` | Stopt met ticken. |
| `counter:Pause()  -> nil` | Hetzelfde als Stop. |
| `counter:Reset()  -> nil` | Zet de waarde terug op Begin zonder te veranderen of hij tickt. |
| `counter:Tick()  -> nil` | Laat de waarde één frame vorderen en roept waar van toepassing listeners en de functie ended aan. |
| `counter:SetLoop(loop)  -> nil` | Springt terug naar Begin wanneer de waarde het einde bereikt; schakelt stuiteren uit. |
| `counter:SetBounce(bounce)  -> nil` | Keert de richting om wanneer de waarde een van beide uiteinden bereikt; schakelt herhalen uit. |
| `counter:GetLoop()  -> boolean` | Of herhalen aan staat. |
| `counter:GetBounce()  -> boolean` | Of stuiteren aan staat. |
| `counter:SetEasing(type, function)  -> nil` | Past een easingcurve toe op de gerapporteerde waarde; type is IN, OUT, INOUT of OUTIN en function is LINEAR, SINE, QUAD, CUBIC, QUART, QUINT, EXPO, CIRC, ELASTIC, BACK of BOUNCE (niet hoofdlettergevoelig; de counter negeert een onbekende naam). |
| `counter:ClearEasing()  -> nil` | Verwijdert de easing. |
| `counter:Listen(listener)  -> nil` | Registreert een functie die bij elke tick met de huidige waarde wordt aangeroepen. |
| `counter:ClearListeners()  -> nil` | Verwijdert alle listeners. |

```lua
local fade = nil

function activate()
    fade = COUNTER:CreateCounterDuration(0, 1, 0.5, function() debugLog("fade done") end)
    fade:SetEasing("OUT", "QUAD")
    fade:Start()
end

function update(timestamp)
    fade:Tick()
end

function draw()
    background:SetOpacity(fade.Value)
    background:Draw(0, 0)
end
```

### GLOBALCAMERA

De 2D-camera voor het hele scherm: hij pant, zoomt en roteert het volledige gerenderde frame en voegt een uitdovend schermschudden toe.

<div class="callout warn">
Geregistreerd als de GLOBALCAMERA-global. Hij stuurt dezelfde schermtransformatie aan als de TJA-commando's #CAMERA en beïnvloedt alles wat wordt getekend, inclusief geblitte 3D-scènes. Offsets zijn in referentiepixels van 1280x720, rotatie is in graden en een zoom van 1 betekent geen schaling. De basistransformatie blijft behouden tot je haar wijzigt: roep elk frame Update(dt) aan om haar toe te passen en het schudden te laten vorderen, en Reset() wanneer je de stage verlaat, zodat ze niet naar de volgende stage wordt meegenomen. De eigen camera van een 3D-scène stel je in op het scèneobject.
</div>

| Methode | Beschrijving |
| --- | --- |
| `GLOBALCAMERA:SetOffset(x, y)  -> nil` | Pant het scherm met (x, y) pixels. |
| `GLOBALCAMERA:SetZoom(sx, sy)  -> nil` | Zoomt het scherm met afzonderlijke X- en Y-factoren. |
| `GLOBALCAMERA:SetUniformZoom(s)  -> nil` | Zoomt het scherm uniform. |
| `GLOBALCAMERA:SetRotation(deg)  -> nil` | Roteert het scherm om zijn middelpunt. |
| `GLOBALCAMERA:GetOffsetX()  -> number` | De X-basisoffset. |
| `GLOBALCAMERA:GetOffsetY()  -> number` | De Y-basisoffset. |
| `GLOBALCAMERA:GetZoomX()  -> number` | De X-zoomfactor. |
| `GLOBALCAMERA:GetZoomY()  -> number` | De Y-zoomfactor. |
| `GLOBALCAMERA:GetRotation()  -> number` | De basisrotatie in graden. |
| `GLOBALCAMERA:Shake(amplitudePx, seconds, rotAmpDeg?)  -> nil` | Start een schudbeweging die lineair uitdooft vanaf de gegeven pixelamplitude over het gegeven aantal seconden, met een optionele rotatiewiebel in graden. De camera negeert een aanroep met seconds van 0 of minder; een nieuwe schudbeweging vervangt de huidige alleen wanneer haar amplitude gelijk of groter is. |
| `GLOBALCAMERA.IsShaking  -> boolean` | True terwijl een schudbeweging nog uitdooft. |
| `GLOBALCAMERA:Update(dt)  -> nil` | Laat het schudden dt seconden vorderen (begrensd op 0,25) en past de basistransformatie plus het schudden op het scherm toe. |
| `GLOBALCAMERA:Reset()  -> nil` | Centreert de camera opnieuw, reset zoom en rotatie en stopt elke schudbeweging. |

```lua
function update(timestamp)
    if INPUT:Pressed("LRed") or INPUT:Pressed("RRed") then GLOBALCAMERA:Shake(18, 0.35) end
    GLOBALCAMERA:Update(fps.deltaTime)
end

function deactivate()
    GLOBALCAMERA:Reset()
end
```

## Nummerenumeratie

Twee globale functies rapporteren de status van de nummerscan. Gebruik ze samen met de callback afterSongEnum.

| Methode | Beschrijving |
| --- | --- |
| `IsSongsEnumerating()  -> boolean` | True terwijl een nummerenumeratie bezig is. |
| `IsSongsEnumDone()  -> boolean` | True zodra de nummerscan is afgerond. Het is false voordat de scan start en terwijl hij draait; IsSongsEnumerating is false in zowel de niet-gestarte als de afgeronde toestand, dus controleer deze functie om te weten dat de lijst klaar is. |

## Diagnose

### info

Alleen-lezen object met basale spelstatus en de eigen map van de module.

<div class="callout warn">
Geregistreerd als de info-global en per module aangemaakt. Elk veld berekent zijn waarde bij toegang; online bevraagt het besturingssysteem telkens wanneer je het leest.
</div>

| Methode | Beschrijving |
| --- | --- |
| `info.playerCount  -> number` | Het ingestelde aantal spelers. |
| `info.lang  -> string` | De huidige taalcode. |
| `info.gameVersion  -> string` | De spelversie, vier getallen in de vorm main.major.minor.patch (bijvoorbeeld `"0.7.0.0"`). |
| `info.skinName  -> string` | De `Name=` van de huidige skin uit zijn SkinConfig.ini (`"Unknown"` als die ontbreekt). |
| `info.skinVersion  -> string` | De `Version=` van de huidige skin uit zijn SkinConfig.ini, bijvoorbeeld `"0.7.0.0"` (`"Unknown"` als die ontbreekt). |
| `info.skinCreator  -> string` | De `Creator=` van de huidige skin uit zijn SkinConfig.ini (`"Unknown"` als die ontbreekt). |
| `info.simplemode  -> boolean` | True wanneer Simple Mode aan staat. |
| `info.p1IsBlue  -> boolean` | True wanneer speler 1 de blauwe kant gebruikt. |
| `info.online  -> boolean` | True wanneer een bruikbare netwerkinterface beschikbaar is. |
| `info.dir  -> string` | De map van deze module. |

### fps

Alleen-lezen object met de frametiming en een klok met hoge resolutie.

| Methode | Beschrijving |
| --- | --- |
| `fps.deltaTime  -> number` | Seconden verstreken sinds het vorige frame. |
| `fps.fps  -> number` | De huidige gemeten frames per seconde. |
| `fps.ms  -> number` | Een monotone klok in milliseconden, om delen van Lua te timen door verschillen te nemen. |

### debugLog

| Methode | Beschrijving |
| --- | --- |
| `debugLog(message)  -> nil` | Schrijft de string naar het tracelog van de engine met een voorvoegsel dat hem als Lua-log markeert. |

## Andere globals

De engine registreert deze globals in elke module; hun eigen pagina's documenteren ze.

| Global | Pagina |
| --- | --- |
| `GetSaveFile(player)` | [Spelers en profielen](players.md). Geeft binnen ROActivities en achtergronden een alleen-lezen handle terug. |
| `RequestSongList(settings)`, `GenerateSongListSettings()` | [Nummers en charts](songs.md). |
| `MODICONS` | [Nummers en charts](songs.md). |
| `CONFIG`, `DATABASE`, `SHARED`, `STORAGE`, `JSONLOADER`, `INILOADER`, `SQL` | [Data en persistentie](data.md). |
| `TEXTURE`, `CANVAS`, `GRAPHICS`, `TEXT`, `VIDEO`, `COLOR`, `GRADIENT`, `SIZE` | [Graphics en tekst](graphics.md). |
| `SOUND`, `HITSOUNDSLIST` | [Audio](audio.md). |
| `INPUT` | [Invoer](input.md). |
| `NAMEPLATE`, `NAMEPLATESLIST`, `CHARACTER`, `CHARACTERLIST`, `PUCHICHARALIST`, `PLAYSTATE`, `THEME`, `LANG` | [Spelers en profielen](players.md). |
| `VECTOR`, `VECTOR2`, `VECTOR3`, `VECTOR4`, `MATRIX`, `MATRIX2`, `MATRIX3`, `MATRIX4`, `QUATERNION` | [Wiskunde](math.md). |
| `SONGMOUNT`, `REPLAY`, `DANBUILDER`, `VIRTUALSLOTS` | [Nummers en charts](songs.md). |
| `NET` | [Online netwerken](networking.md). |
| `SCENE3D`, `MODEL`, `PHYSICS`, `COLLIDERS`, `PATHFIND`, `HEIGHTMAP` | [3D-engine: rasterizerwereld](3d.md), [3D-engine: raytracerwereld](3d-raytrace.md), [3D-engine: fysica](3d-physics.md) <span class="badge-exp">Experimenteel</span>. |
