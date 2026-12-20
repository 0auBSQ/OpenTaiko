<!-- api/activities.md -->

# Модули и жизненный цикл

Движок вызывает фиксированный набор обратных вызовов в Script.lua модуля. На этой странице они перечислены вместе с глобальными объектами, управляющими активностями, фонами и переходами, а также вспомогательными объектами счётчиков, камеры и диагностики, которые получает каждый модуль. Если вы ещё не писали модулей, сначала прочитайте [Как работают модули](../getting-started.md).

## Обратные вызовы жизненного цикла

Движок ищет глобальные функции верхнего уровня по имени в Script.lua каждого модуля и вызывает их в фиксированные моменты. Обратный вызов, который вы не определили, движок пропускает. Какие обратные вызовы вызывает движок, определяет вид модуля.

<div class="callout warn">
При загрузке скина движок создаёт и запускает модули в следующем порядке: Transitions, Stages, Activities, ROActivities. Внутри каждого вида движок сначала выполняет Script.lua каждого модуля (его код верхнего уровня), затем вызывает у каждого из них onStart. Поэтому, пока выполняется onStart сцены, Activity и ROActivity ещё не загружены, и поиск там возвращает nil: ищите их в activate. При смене скина или выходе onDestroy выполняется у Stages, затем у ROActivities и Activities, затем у Transitions.
</div>

### Сцены, Activity и ROActivity

| Метод | Описание |
| --- | --- |
| `onStart()` | Вызывается один раз после того, как движок создал модуль, что происходит при запуске и снова при каждой загрузке или перезагрузке скина движком. Выполняется как корутина (см. LOADING ниже); загружайте ресурсы здесь. |
| `activate(...)` | Сцена: вызывается при каждом входе движка в сцену, как корутина. Activity/ROActivity: хост вызывает его через `handle:Activate(...)` со своими аргументами; возвращаемые значения передаются хосту. Движок обновляет глобальные объекты CHARACTERLIST и PUCHICHARALIST непосредственно перед его запуском. |
| `update(timestamp)` | Вызывается каждый кадр перед draw; timestamp — игровые часы в миллисекундах. Сцена перестаёт получать update после вызова Exit; draw продолжает выполняться на протяжении затемнения. Activity/ROActivity: хост вызывает его через `handle:Update()`. |
| `draw(...)` | Вызывается каждый кадр. Activity/ROActivity: хост вызывает его через `handle:Draw(...)` со своими аргументами; возвращаемые значения передаются хосту. |
| `deactivate(...)` | Сцена: вызывается, когда движок покидает сцену. Activity/ROActivity: хост вызывает его через `handle:Deactivate(...)`, либо модуль вызывает его у самого себя через `DEACTIVATE()`; возвращаемые значения передаются хосту. |
| `afterSongEnum()` | Вызывается при каждом завершении перечисления песен, включая запуск и мягкую или полную перезагрузку песен, даже если модуль не активен. Движок обновляет глобальные объекты CHARACTERLIST и PUCHICHARALIST непосредственно перед его запуском. |
| `onDestroy()` | Вызывается перед тем, как движок выгрузит скин, чтобы модуль мог освободить то, что удерживает. |
| `reloadLanguage(lang)` | Вызывается у каждого загруженного модуля при смене языка игры; lang — новый код языка. |

### Фоны

Каждый экран размещает собственные фоны. Раздел «Фоны» ниже описывает аргумент state и обработчики событий.

| Метод | Описание |
| --- | --- |
| `onStart()` | Вызывается один раз, синхронно, при первой активации фона хостом. |
| `activate(state)` | Вызывается при каждой активации фона хостом; повторная активация не запускает onStart заново. |
| `update(timestamp, state)` | Вызывается каждый кадр (но не во время паузы игрового процесса); timestamp — это `state.timeStamp` в миллисекундах. |
| `draw(state)` | Вызывается каждый кадр. |
| `reloadLanguage(lang)` | Вызывается при смене языка игры. |

Движок не вызывает у фонов afterSongEnum и onDestroy; когда хост уничтожает фон, движок освобождает созданные им ресурсы.

### Переходы

| Метод | Описание |
| --- | --- |
| `onStart()` | Вызывается один раз при загрузке скина, до сцен и активностей, как корутина. |
| `fadeOut(t)` | Рисует затемнение поверх уходящей сцены; t идёт от 0 до 1. |
| `loading(progress, elapsed)` | Рисует экран загрузки; progress от 0 до 1, elapsed — время в секундах с начала загрузки. |
| `fadeIn(t)` | Рисует появление поверх новой сцены; t идёт от 0 до 1. |
| `onDestroy()` | Вызывается перед тем, как движок выгрузит скин, после сцен и активностей. |
| `reloadLanguage(lang)` | Вызывается при смене языка игры. |

Раздел «Переходы» ниже описывает тайминг фаз.

### Персонажи

Script.lua персонажа определяет другой набор: loadAnimation, disposeAnimation, availableAnimation, setAnimationDuration, resetAnimationCounter, update, draw, getDrawSize, getAIBattlePosition, loadVoice, disposeVoice и playVoice. Его описывает руководство [Добавление персонажей](../guides/characters.md).

### Exit

Функция, которую движок регистрирует только в скриптах сцен; её вызов просит движок покинуть сцену.

<div class="callout warn">
Доступна только в скриптах Modules/Stages; Activity и ROActivity управляет их хост, и они её не получают. Принимает от 0 до 3 аргументов и допускает nil в любой позиции. Сам вызов запрашивает выход; поставляемые сцены пишут `return Exit(...)` внутри update, чтобы в этом кадре больше ничего не выполнялось. target — это "title", "play", "stage" или "legacy"; nil или любое другое значение означает "title". Когда target равен "stage", name — это модуль Modules/Stages, к которому нужно перейти; когда target равен "legacy", name — одно из "heya", "config", "exit" или "onlinelounge" (любое другое значение ведёт на титульный экран). transition называет модуль Modules/Transitions; если вы его опустили или движок не может его найти, движок использует модуль с именем "default", а если у скина вообще нет переходов, проигрывается простое затемнение в чёрный. Имена сцен и переходов ищутся сначала на стороне вызывающего модуля: сцена скина сначала находит модуль скина с этим именем, сцена из Global/Modules — глобальный, и каждая откатывается к другой стороне. Ключ "heya" остаётся как псевдоним: он открывает модуль `myroom` скина в Modules/Stages или титульный экран, если у скина такого модуля нет.
</div>

| Метод | Описание |
| --- | --- |
| `Exit(target?, name?, transition?)  -> number` | Запрашивает выход из сцены к указанной цели, при необходимости называя целевой модуль и модуль перехода; возвращает 0. |

```lua
function update(timestamp)
    if INPUT:KeyboardPressed("S") then
        return Exit("stage", "mystage")        -- переход в Modules/Stages/mystage
    end
    if INPUT:Pressed("Cancel") then
        return Exit("title", nil, "nokon_curtain")   -- назад на титульный экран через именованный переход
    end
end
```

### STAGES

Глобальный объект пространств имён сцен: сцена объявляет пространство имён, а любой модуль получает список сцен пространства имён, например чтобы построить меню сделанных для него сцен.

<div class="callout warn">
Регистрируется как глобальный STAGES в каждом модуле, но пространство имён есть только у скрипта сцены: в другом модуле SetNamespace ничего не делает и возвращает false. У сцены одно пространство имён за раз; более поздний вызов заменяет его, а nil или "" очищает. Вызов работает в начале Script.lua, вне функций, так же как в любом колбэке; начало Script.lua выполняется, когда движок создаёт сцену при загрузке скина, так что сцена попадает в список раньше любого onStart. Движок хранит info как простые данные, не читая их: строки, числа, логические значения и таблицы из них, вложенные до 8 уровней; функции и объекты движка отбрасываются. ListNamespace возвращает по одной записи на имя сцены — ту сцену, которую открыл бы Exit("stage", name) из вызывающего модуля: модуль скина получает сцену скина с этим именем, глобальный модуль — глобальную, каждый при отсутствии ищет на другой стороне, и сцена попадает в список, только если объявила пространство имён. Записи упорядочены по имени, и каждый info — свежая копия. Все сцены существуют, как только созданы сцены скина, поэтому получайте список в onStart или позже; в начале Script.lua есть только сцены, созданные раньше вызывающей. Пространство имён CStage, которое показывают меню «Пользовательские сцены» скинов, описано в разделе [Пользовательские сцены](../modules/custom-stages.md).
</div>

| Метод | Описание |
| --- | --- |
| `STAGES:SetNamespace(namespace, info?)  -> boolean` | Объявляет пространство имён вызывающей сцены с необязательной таблицей info, которая возвращается сценам, получающим список; false вне скрипта сцены. |
| `STAGES:SetResolution(width, height)  -> boolean` | Объявляет разрешение, в котором рисует вызывающий stage. Если разрешение скина другое, всё, что рисует stage, масштабируется к разрешению скина по центру с сохранением пропорций, как целый скин этого разрешения; координаты мыши, `INPUT:GetSurfaceWidth/Height` и обрезка следуют за ним, а открытая им ROActivity скина сохраняет разрешение скина. 0 сбрасывает его; false вне скрипта Stage. |
| `STAGES:ListNamespace(namespace)  -> table` | Сцены пространства имён в виде массива таблиц `{ name, isGlobal, info }` с индексами от 1: имя папки, true для сцены в Global/Modules/Stages и объявленный info (пустая таблица, если он не задан). |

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

Вспомогательный объект полосы загрузки для обратных вызовов, выполняемых как корутины: onStart модуля любого вида и activate сцены.

<div class="callout warn">
Определён как глобальный объект LOADING в каждом модуле. Эти обратные вызовы выполняются в корутине, принадлежащей движку, которую движок возобновляет каждый кадр: движок автоматически уступает управление, как только возобновление исчерпало свой бюджет времени, а вы можете уступить его сами через coroutine.yield(progress) или LOADING:Tick(sub). Блоки, которые вы регистрируете через LOADING:Add, выполняются по порядку после возврата из тела обратного вызова, и полоса продвигается после каждого из них; вес блока — его доля полосы (по умолчанию 1). LOADING:Tick(sub) уступает один кадр изнутри блока и сообщает долю от 0 до 1 внутри этого блока. Вне обратного вызова-корутины (activate Activity или ROActivity, любой update или draw) LOADING:Tick возбуждает ошибку Lua, потому что уступать управление некому, а блоки, поставленные в очередь через LOADING:Add, никогда не выполняются.
</div>

| Метод | Описание |
| --- | --- |
| `LOADING:Add(fn)  -> nil` | Регистрирует блок загрузки, выполняемый после возврата из обратного вызова. |
| `LOADING:Add(label, fn)  -> nil` | Регистрирует блок загрузки с меткой. |
| `LOADING:Add(label, weight, fn)  -> nil` | Регистрирует блок загрузки с меткой и явным весом. |
| `LOADING:Tick(sub)  -> nil` | Уступает один кадр внутри блока, сообщая долю подпрогресса от 0 до 1 в текущем блоке. |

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

## Активности

### ACTIVITY

Глобальный объект для поиска загруженной Activity по имени.

<div class="callout warn">
Регистрируется как глобальный объект ACTIVITY в каждом модуле, кроме ROActivity и фонов, где он равен nil; эти модули используют ROACTIVITY. Движок загружает Activity из Modules/Activities/{name}. ACTIVITY также предоставляет GetROActivity, который ведёт себя как ROACTIVITY:GetROActivity. Поиск отдаёт предпочтение стороне вызывающего модуля: модуль скина получает Activity скина с этим именем, модуль из Global/Modules — Activity из Global/Modules/Activities, и каждый откатывается к другой стороне, если на его стороне такой нет. Файл Lib ищет со стороны модуля, который его подключил.
</div>

| Метод | Описание |
| --- | --- |
| `ACTIVITY:GetActivity(name)  -> activity handle` | Возвращает дескриптор загруженной Activity с указанным именем папки или nil, если она не загружена. |
| `ACTIVITY:GetROActivity(name)  -> activity handle` | То же, что ROACTIVITY:GetROActivity. |

### ROACTIVITY

Глобальный объект для поиска загруженной Activity только для чтения (ROActivity) по имени.

<div class="callout warn">
Регистрируется как глобальный объект ROACTIVITY в каждом модуле. Движок загружает ROActivity из Modules/ROActivities/{name} и даёт им глобальные объекты CONFIG, DATABASE и GetSaveFile только для чтения, поэтому их скрипты не могут изменять состояние игры (см. раздел о модулях только для чтения на странице «Как работают модули»). Activity и ROActivity — синглтоны с ключом по имени: один экземпляр на папку, общий для всех хостов. GetROActivity отдаёт предпочтение стороне вызывающего модуля так же, как ACTIVITY:GetActivity, между Modules/ROActivities и Global/Modules/ROActivities.
</div>

| Метод | Описание |
| --- | --- |
| `ROACTIVITY:GetROActivity(name)  -> activity handle` | Возвращает дескриптор загруженной ROActivity с указанным именем папки или nil, если она не загружена. |

### Дескриптор активности

Объект, который возвращают ACTIVITY:GetActivity и ROACTIVITY:GetROActivity. Хост использует его для управления обратными вызовами модуля.

<div class="callout warn">
Activate, Deactivate и Draw передают свои аргументы в обратные вызовы activate, deactivate и draw модуля. Update вызывает update с текущим игровым временем в миллисекундах. Каждый из них возвращает значения, возвращённые обратным вызовом, в виде массива с индексацией от 0, или nil, если обратный вызов ничего не вернул или не определён; первое значение читайте как `result[0]`. Call вызывает любую глобальную функцию, которую определяет скрипт модуля.
</div>

| Метод | Описание |
| --- | --- |
| `handle.IsActive  -> boolean` | Истина после выполнения Activate и до выполнения Deactivate (или собственного DEACTIVATE() модуля). |
| `handle:Activate(...)  -> array` | Вызывает обратный вызов activate модуля с указанными аргументами. |
| `handle:Deactivate(...)  -> array` | Вызывает обратный вызов deactivate модуля с указанными аргументами. |
| `handle:Update()  -> array` | Вызывает обратный вызов update модуля с текущим игровым временем в миллисекундах. |
| `handle:Draw(...)  -> array` | Вызывает обратный вызов draw модуля с указанными аргументами. |
| `handle:Call(functionName, ...)  -> array` | Вызывает именованную глобальную функцию скрипта модуля с указанными аргументами. |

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

Функция, которую движок регистрирует внутри скриптов Activity и ROActivity; она позволяет модулю деактивировать самого себя.

<div class="callout warn">
Её вызов помечает модуль неактивным (handle.IsActive становится false) и выполняет собственный обратный вызов deactivate модуля. Поставляемые диалоги вызывают её, когда игрок подтверждает или отменяет действие, а хост следит за IsActive, чтобы узнать, что диалог закрылся.
</div>

| Метод | Описание |
| --- | --- |
| `DEACTIVATE(...)` | Деактивирует текущий модуль и вызывает его обратный вызов deactivate с указанными аргументами. |

### ROActivity, размещаемые движком

Некоторые ROActivity движок ищет по фиксированному имени папки и управляет ими сам. Скин заменяет одну из них, поставляя папку Modules/ROActivities с таким именем; точки вызова движка, перечисленные ниже, задают обратные вызовы, которые она должна определять. Если какой-то из них отсутствует, движок не рисует соответствующую возможность.

| Имя | Что вызывает движок |
| --- | --- |
| `nameplate` | `activate(player, name, title, dan, data)` при изменении таблички игрока; `update()` раз в кадр; `draw(mode, ...)`, где mode 0 = полная табличка `(x, y, opacity, player, side)`, 1 = табличка дана `(x, y, opacity, danGrade, textTexture)`, 2 = табличка титула `(x, y, opacity, type, textTexture, rarity, nameplateId)`. |
| `modal` | `activate(player, rarity, modalType, ...)` для каждого модального окна разблокировки в очереди, затем `update()` и `draw()` каждый кадр. Скрипт вызывает DEACTIVATE(), чтобы закрыть окно; затем движок активирует следующее. |
| `modicons` | `activate()` один раз, затем `draw(x, y, player, layout, alpha)` с layout "menu" или "game". Глобальный объект MODICONS оборачивает эту ROActivity. |
| `danplate` | `draw(x, y, opacity, danTick, r, g, b, titleText)` на экране результатов и в дан-курсах. |
| `results_tower` | `activate(info)` при открытии результата башни, с игрой в виде LuaResultInfo (геттеры только для чтения, например `ReachedFloor`, `TotalFloors`, `Lives`, `TowerRank`, `IsNewBestFloor`, `GetScore(player)`); `update()` и `draw()` каждый кадр; `skip()` через Call при подтверждении, возвращает true, пока идёт анимация (такое подтверждение только пропускает её); `deactivate()`. |
| `results_regular` | `activate(info)` при открытии результата игры, в том числе битвы с ИИ, с игрой в виде LuaResultInfo (геттеры по игрокам с 0, например `GetGauge(p)`, `GetClearType(p)`, `GetScoreRank(p)`, `GetScore(p)`, а также `IsAIBattle`, `GetAISectionEnd(i)`); `update()` и `draw()` каждый кадр, включая фон результата; `skip()` через Call при подтверждении, возвращает true, пока идёт анимация; `deactivate()`. |
| `results_dan` | `activate(info)` при открытии результата дан-игры, с игрой в виде LuaResultInfo (`DanResult`, `DanCombo`, `GetDanSong(i)`, `GetExam(i)`, `exam:GetSong(i)`, `exam.PreviousBestAmount`, `DanGradeChange`, `DanGrade`); `update()` и `draw()` каждый кадр, включая фон результата дана; `skip()` через Call при подтверждении, возвращает true, пока идёт анимация; затем `advance()` через Call при подтверждении, возвращает true, когда перед окнами наград показывается ещё один экран (движок уже записал новый или лучший дан-ранг на табличку игрока, поэтому модуль рисует `PreviousNameplateDan`, пока не раскроет его); `swap()` через Call по нажатию влево или вправо, возвращает true, когда экраны переключаются; `deactivate()`. |
| `tower_hud` | `activate(maxFloor)` при старте игры в башне; `update()` и `draw()` каждый кадр поверх верхнего фона; `deactivate()`. Этаж и жизни он читает из PLAYSTATE. |
| `popup_menu` | `activate(title, items, fontSize, ...)`, где items — метки, соединённые переносами строк, за которыми следуют позиции PopupMenu из скина; последние две — столбец значений (`PopupMenu_MenuItem_Value`). Метка может иметь вид `name<TAB>value`: значение рисуется в этом столбце или сразу после имени, если скрипт не получил позицию значения. `draw(selected)` каждый кадр; `deactivate()` при закрытии. |
| `config_ui` | `activate(model)` с моделью настроек; `update()` каждый кадр, возвращающий "exit" для выхода с экрана настроек, по желанию затем имя модуля Modules/Transitions для обратного пути (вместо него играет простое затемнение, если ещё ждёт применения смена скина, разрешения или звукового устройства); `draw()`; `reload(model)` через Call, когда движок перестраивает модель; `deactivate()`. |
| `song_enum` | `activate()`, затем `draw(isCommandSongDataGet, done, total)` каждый кадр, пока идёт сканирование песен; `deactivate()`. |
| `cutscene` | `activate(paths, fadeOutSeconds)`: видеофайлы по порядку и затемнение после последнего (0 — без него); `update()` каждый кадр, возвращает "finished", когда все видео проиграны и затемнение завершено; `draw()`; `deactivate()`. Проигрывает каждый файл с его звуковой дорожкой и владеет всплывающим окном паузы; для чего нужна катсцена, решает вызывающая сторона. |

Три ROActivity results сами воспроизводят музыку экрана результатов. Пока показывается всплывающее окно награды, движок приглушает её через Call с `setMusicLevel(percent)`, от 0 до 100. Когда экран полностью затемнён, движок деактивирует модуль, и его музыка останавливается вместе с ним.

### Сведения о результате

Объект LuaResultInfo, который этап результатов передаёт в callback activate модулей results_tower, results_regular и results_dan.

<div class="callout warn">
Этап результатов заполняет его после сохранения игры, и после этого он не меняется. Все члены доступны только для чтения: свойства используют точечный синтаксис (`info.Title`), методы — синтаксис с двоеточием. Аргументы игрока начинаются с 0; вне диапазона метод возвращает 0, false или пустую строку. Член, помеченный именем модуля, заполняется только для этого экрана; на остальных он сохраняет это значение по умолчанию.
</div>

| Метод | Описание |
| --- | --- |
| `info.Title  -> string` | Название чарта. |
| `info.Subtitle  -> string` | Подзаголовок чарта. |
| `info.PlayerCount  -> number` | Число игроков (1 на результатах башни и дана). |
| `info.PlayerSide  -> number` | Сторона таблички игрока 1: 1, если он играет на синей стороне, иначе 0. |
| `info:GetGoodCount(player)  -> number` | Попадания Good. |
| `info:GetOkCount(player)  -> number` | Попадания Ok. |
| `info:GetBadCount(player)  -> number` | Попадания Bad. |
| `info:GetRollCount(player)  -> number` | Удары по дроби. |
| `info:GetMaxCombo(player)  -> number` | Максимальное комбо. |
| `info:GetADLibCount(player)  -> number` | Попадания по нотам AD-LIB. |
| `info:GetBoomCount(player)  -> number` | Попадания по бомбам. |
| `info:GetScore(player)  -> number` | Итоговый счёт. |
| `info:GetPreviousBestScore(player)  -> number` | Лучший счёт игрока на этом чарте и сложности до сохранения этой игры, 0, если его нет. |
| `info:IsSaved(player)  -> boolean` | Истина, если игра попала в сохранение игрока (никогда на автоигре, при просмотре повтора или в дане, собранном во время игры, как в пагоде). |
| `info:GetDifficulty(player)  -> number` | results_regular: сыгранная сложность, от 0 Easy до 4 Extra. |
| `info:GetGauge(player)  -> number` | results_regular: шкала души в конце игры, от 0 до 100. |
| `info:GetGaugeType(player)  -> number` | results_regular: 0 обычная, 1 сложная, 2 экстремальная. |
| `info:GetNorma(player)  -> number` | results_regular: значение шкалы, с которого обычная шкала засчитывает прохождение. |
| `info:GetKillZone(player)  -> number` | results_regular: зона поражения экстремальной шкалы, от 0 до 100 (0 у остальных шкал). |
| `info:GetClearType(player)  -> number` | results_regular: 0 не пройдено, 1 пройдено с помощью, 2 пройдено, 3 фулл-комбо, 4 идеально. |
| `info:GetScoreRank(player)  -> number` | results_regular: 0 нет, затем ранги счёта от 1 до 7. |
| `info:IsCleared(player)  -> boolean` | results_regular: истина, если игра пройдена; в битве с ИИ — если победил игрок 1. |
| `info:GetSpeechText(player, mood)  -> string` | results_regular: реплика персонажа игрока на экране результатов для настроения, от 0 (худшее) до 5 (идеально). |
| `info.IsAIBattle  -> boolean` | results_regular: истина для битвы с ИИ. |
| `info.AISectionCount  -> number` | results_regular: число секций битвы с ИИ. |
| `info:GetAISectionEnd(section)  -> number` | results_regular: чем закончилась секция (с 0): 0 не доиграна, 1 победа, 2 поражение. |
| `info.TowerType  -> string` | results_tower: TOWERTYPE чарта, "", если он не указан. |
| `info.TowerSide  -> number` | results_tower: 0 Sweet, 1 Spicy. |
| `info.ReachedFloor  -> number` | results_tower: достигнутый этаж. |
| `info.TotalFloors  -> number` | results_tower: число этажей башни. |
| `info.Lives  -> number` | results_tower: оставшиеся жизни. |
| `info.MaxLives  -> number` | results_tower: жизни в начале. |
| `info.TowerRank  -> number` | results_tower: 0 нет, затем от 1 до 7: 10, 25, 50 и 75 %, пройдено, фулл-комбо, идеально. |
| `info.PreviousBestFloor  -> number` | results_tower: лучший этаж до сохранения этой игры. |
| `info.IsNewBestFloor  -> boolean` | results_tower: истина, если сохранённая игра побила лучший этаж. |
| `info.IsNewBestScore  -> boolean` | results_tower: истина, если сохранённая игра побила лучший счёт. |
| `info.IsTired  -> boolean` | results_tower: истина, если игра закончилась с уставшим персонажем башни (осталось мало жизней). |
| `info.Bpm  -> number` | results_tower: BPM, на котором закончилась игра. |
| `info.DanTick  -> number` | results_dan: отметки таблички дана (DANTICK). |
| `info.DanTickColor  -> color` | results_dan: цвет отметок (DANTICKCOLOR). |
| `info.DanResult  -> number` | results_dan: 0 не сдан, 1 сдан (красный), 2 сдан (золотой). |
| `info.DanCombo  -> number` | results_dan: 0, 1 без Bad (фулл-комбо), 2 без Bad и Ok (идеально). |
| `info.TotalHits  -> number` | results_dan: попадания Good, Ok и по дроби вместе. |
| `info.DanSongCount  -> number` | results_dan: число песен дана. |
| `info.DanSongReached  -> number` | results_dan: песня, на которой закончилась игра, с 0. |
| `info.DanExamSong  -> number` | results_dan: песня, чьи экзамены по песням показывались последними, с 0. |
| `info:GetDanSong(song)  -> dan song` | results_dan: песня i дана (с 0) или nil. |
| `info.ExamCount  -> number` | results_dan: число экзаменов дана. |
| `info:GetExam(exam)  -> dan exam` | results_dan: экзамен i (с 0, в порядке чарта) или nil. |
| `info.DanGradeChange  -> number` | results_dan: 0 нет изменений, 1 новый дан-ранг, 2 лучший ранг на уже сданном дане (золото или лучший клир). Движок записывает новый или лучший ранг на табличку игрока. |
| `info.DanGrade  -> dan grade` | results_dan: ранг дана в сохранении после этой игры; его Title равен "", если дан ни разу не был сдан. |
| `info.PreviousNameplateDan  -> dan grade` | results_dan: дан-ранг, который табличка показывала до этой игры (Title "", если его не было). |

### Песня дана

Объект, который возвращает info:GetDanSong, только для чтения.

| Метод | Описание |
| --- | --- |
| `song.Title  -> string` | Название песни; "???" для песни, которую чарт скрывает, пока до неё не дошли или дан не пройден. |
| `song.Subtitle  -> string` | Подзаголовок песни; "" для песни, которую чарт скрывает, пока до неё не дошли или дан не пройден. |
| `song.Difficulty  -> number` | От 0 Easy до 4 Extra. |
| `song.Level  -> number` | Уровень песни. |
| `song.LevelDecimal  -> number` | Уровень с дробной частью (например, 10.5); целый уровень, если дан её не задаёт. |
| `song.Good  -> number` | Попадания Good в песне. |
| `song.Ok  -> number` | Попадания Ok в песне. |
| `song.Bad  -> number` | Попадания Bad в песне. |
| `song.Roll  -> number` | Удары по дроби в песне. |

### Экзамен дана

Объект, который возвращают info:GetExam и exam:GetSong, только для чтения: экзамен на момент окончания игры.

| Метод | Описание |
| --- | --- |
| `exam.Type  -> number` | 0 шкала, 1 Good, 2 Ok, 3 Bad, 4 счёт, 5 дроби, 6 попадания, 7 комбо, 8 точность, 9 AD-LIB, 10 BOOM; название даёт LANG:GetExamName(type). |
| `exam.Range  -> number` | 0 не меньше Value, 1 меньше Value. |
| `exam.Value  -> number` | Значение для сдачи (красный). |
| `exam.Amount  -> number` | Показываемое значение; для экзамена «меньше» — сколько оставалось до провала. |
| `exam.PreviousBestAmount  -> number` | Лучшее значение Amount игрока в этом экзамене до сохранения этой игры, в тех же единицах (больше — лучше); -1, если его нет. У экзамена по песням своё значение у каждой песни (exam:GetSong). |
| `exam.Percent  -> number` | Amount относительно Value, от 0 до 100. |
| `exam.Status  -> number` | 0 не сдан, 1 сдан, 2 сдан на золото. |
| `exam.IsPerSong  -> boolean` | Истина для экзамена, оцениваемого по каждой песне; тогда сам экзамен относится к последней песне. |
| `exam:GetSong(song)  -> dan exam` | Экзамен по песням на песне i (с 0) или nil. |

### Дан-ранг

Объект, который возвращают info.DanGrade и info.PreviousNameplateDan, только для чтения.

| Метод | Описание |
| --- | --- |
| `grade.Title  -> string` | Название дана, как его показывает табличка (до первых четырёх символов названия чарта); "", если его нет. |
| `grade.Gold  -> boolean` | true для золотой сдачи. |
| `grade.Tier  -> number` | 0 клир, 1 фулл комбо, 2 перфект. |

## Фоны

### Модуль фона

Script.lua, который рисует один фон экрана, слой игрового процесса, толпу, анимацию клира или эффект кусудамы и размещается собственными экранами движка.

<div class="callout warn">
Фоны живут вне папки Modules, в папке Graphics скина, в каталоге того экрана, который они украшают, например Graphics/0_Startup/Script.lua, Graphics/5_Game/5_Background/Normal/Up/{variant}/Script.lua, Graphics/5_Game/5_Background/Normal/Down/{variant}/Script.lua, Graphics/5_Game/3_Mob/{variant}/Script.lua, Graphics/5_Game/9_End/{result}/Script.lua и Graphics/5_Game/11_Balloon/Kusudama/Script.lua. Если папка содержит несколько вариантов, движок при каждой игре выбирает один из них случайно (или из пресета сцены в чарте). Экран-хост создаёт экземпляр фона (игровые фоны — при каждом входе движка на игровой экран) и уничтожает его вместе с экраном, поэтому во время игры одновременно живут несколько экземпляров. Скрипт фона получает те же глобальные объекты, что и ROActivity (CONFIG, DATABASE и GetSaveFile только для чтения; без ACTIVITY). Обработчики событий ниже необязательны, и движок вызывает каждый из них один раз, когда происходит его событие. Для башни папку Down называет `TOWERTYPE` чарта. Модуль результатов сам рисует фон своего экрана; Graphics/6_Result/Script.lua (Graphics/6_Result/AIBattle/Script.lua в битве с ИИ) и Graphics/7_DanResult/Script.lua использует только скин без results_regular или results_dan.
</div>

| Метод | Описание |
| --- | --- |
| `clearIn(player)` | Игровые фоны Up и Down: шкала игрока вошла в зону клира. |
| `clearOut(player)` | Игровые фоны Up и Down: шкала игрока вышла из зоны клира. |
| `playEndAnime(player)` | Анимации клира (Graphics/5_Game/9_End): для игрока начинается финальная анимация. |
| `kusuIn()` / `kusuBroke()` / `kusuMiss()` | Кусудама: шар появился, игрок разбил его или игрок его пропустил. |
| `skipAnime()` | Фон результатов: игрок пропустил анимацию результатов. |

### Состояние фона

Объект, который хост передаёт в activate, update и draw фона.

<div class="callout warn">
Один экземпляр на хост, который хост обновляет на месте каждый кадр. Поля-массивы разделяют массивы движка по игрокам и индексируются от 0 (`state.gauge[0]` — игрок 1). Игровые поля обновляют только игровые хосты; остальные хосты оставляют их со значениями по умолчанию, а timeStamp вне игрового процесса остаётся равным -1. Состояние не несёт тайминга кадров: читайте глобальный объект fps.
</div>

| Метод | Описание |
| --- | --- |
| `state.playerCount  -> number` | Число игроков. |
| `state.p1IsBlue  -> boolean` | Истина, когда игрок 1 использует синюю сторону. |
| `state.lang  -> string` | Текущий код языка. |
| `state.simplemode  -> boolean` | Истина, когда включён Simple Mode. |
| `state.puchicharaRarities  -> string[]` | Редкость пучичары каждого игрока. |
| `state.characterRarities  -> string[]` | Редкость персонажа каждого игрока. |
| `state.isClear  -> boolean[]` | Находится ли каждый игрок сейчас в зоне клира. В дане с обычной шкалой становится true при первом попадании и false, когда проваливается игра или экзамен. |
| `state.gauge  -> number[]` | Значение шкалы каждого игрока. |
| `state.bpm  -> number[]` | Текущий BPM каждого игрока. |
| `state.gogo  -> boolean[]` | Находится ли каждый игрок в гоу-гоу-тайме. |
| `state.towerNightNum  -> number` | Коэффициент перехода от дня к ночи в башне, от 0 до 1. |
| `state.towerFloor  -> number` | Текущий этаж, начиная с 0 (игра в башне). |
| `state.towerMaxFloor  -> number` | Число этажей чарта (игра в башне). |
| `state.battleState  -> number` | Код состояния битвы с ИИ. |
| `state.battleWin  -> boolean` | Истина, когда игрок выигрывает битву с ИИ. |
| `state.timeStamp  -> number` | Время, синхронизированное с чартом, в секундах; -1 вне игрового процесса. |
| `state.paused  -> boolean` | Истина, пока игровой процесс на паузе. |
| `state.player  -> number` | Игрок, для которого рисует хост с привязкой к игроку (анимации клира). |
| `state.hitRing  -> number` | Число последних попаданий, которые хранятся в hitNote, hitBig и hitJudge (32). |
| `state.hitCount  -> number[]` | Попадания каждого игрока с момента запуска фона: оценённые ноты (включая промахи), удары по дробям и лопнувшие шары. Попадание номер n, считая от 0, находится по индексу n % hitRing в hitNote, hitBig и hitJudge. |
| `state.hitNote  -> string[][]` | Нота каждого хранимого попадания, по игрокам: "don", "ka" или "kadon". |
| `state.hitBig  -> boolean[][]` | Истина, когда хранимое попадание пришлось на большую ноту, по игрокам. |
| `state.hitJudge  -> string[][]` | Оценка каждого хранимого попадания, по игрокам: "perfect", "great", "good", "poor", "miss", "roll" или "balloon". |
| `state.landCount  -> number[]` | Летящие ноты каждого игрока, долетевшие до конца своего полёта с момента запуска фона. |
| `state:SetFlyTarget(player, x, y)` | Пока показан этот игровой фон, летящие ноты игрока приземляются в точку (x, y) в пикселях экрана, а эффект приземления скина не показывается. |
| `state:ClearFlyTarget(player)` | Летящие ноты игрока снова приземляются в обычном месте скина. |
| `state:SetCrowdHidden(hidden)` | Пока показан этот игровой фон, true убирает танцоров и моба, которые рисуются поверх нижнего фона; false возвращает их. Новый фон начинается с ними. |

## Переходы

### Модуль перехода

Modules/Transitions/{name}/Script.lua, который рисует фазы затемнения, загрузки и появления между двумя сценами.

<div class="callout warn">
Третий аргумент Exit выбирает переход; движок использует "default", когда вызов не указал имя или движок не может найти указанное. Загрузка в игровой процесс после Exit("play") всегда использует переход с именем "song_loading" или "default", если его в скине нет. Движок проводит фазы по порядку: вызывает fadeOut(t) каждый кадр поверх уходящей сцены, пока t не достигнет 1, затем размонтирует уходящую сцену и загружает новую, вызывая каждый кадр loading(progress, elapsed), затем вызывает fadeIn(t) поверх новой сцены, пока t не достигнет 1. Каждая фаза затемнения длится 0,5 секунды, если скрипт не задал FADE_OUT_SECONDS или FADE_IN_SECONDS; значение, не являющееся положительным числом, движок игнорирует. При переключении сцен движок вызывает loading только тогда, когда загрузка длится дольше 0,5 секунды; до этого он вызывает fadeOut(1), чтобы короткие загрузки не мигали экраном загрузки. Путь загрузки песни показывает фазу загрузки сразу. BGM, которую новая сцена запускает во время загрузки или появления, ждёт и начинает играть, когда появление заканчивается, кроме загрузки в игровой процесс; собственные звуки перехода играют сразу. Во время появления новая сцена не получает ввод, кроме случая, когда появление открывает игровой процесс. Если игрок отменяет загрузку в игру, движок возвращается к выбору песни и показывает его через fadeIn(t), поэтому каждый переход заканчивается вызовом fadeIn(1).
</div>

| Метод | Описание |
| --- | --- |
| `FADE_OUT_SECONDS  -> number` | Необязательная глобальная переменная верхнего уровня: длительность затемнения в секундах. |
| `FADE_IN_SECONDS  -> number` | Необязательная глобальная переменная верхнего уровня: длительность появления в секундах. |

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

## Тайминг и камера

### COUNTER

Фабрика счётчиков анимации, которые перемещают значение от начального к конечному за время.

<div class="callout warn">
Регистрируется как глобальный объект COUNTER. Счётчик продвигается только при вызове Tick — на дельту кадра, делённую на interval, где interval — число секунд на единицу значения. Знак interval должен соответствовать направлению: положительный, когда end больше begin, отрицательный, когда меньше. Если знаки не совпадают, счётчик меняет концы местами и завершается на первом же тике. CreateCounterDuration принимает общую длительность и выбирает знак сам. Нулевой interval или равные begin и end завершают счётчик на первом тике. Счётчик вызывает необязательную функцию ended, когда значение достигает конца, и по одному разу на каждый завершённый цикл при зацикливании или отскоке.
</div>

| Метод | Описание |
| --- | --- |
| `COUNTER:CreateCounter(begin, end, interval, ended?)  -> counter` | Создаёт счётчик, движущийся от begin к end со скоростью interval секунд на единицу и вызывающий ended по завершении. |
| `COUNTER:CreateCounterDuration(begin, end, seconds, ended?)  -> counter` | Создаёт счётчик, движущийся от begin к end за указанное число секунд; возвращает пустой счётчик, если seconds не положительно или begin равен end. |
| `COUNTER:EmptyCounter()  -> counter` | Создаёт инертный счётчик, значение которого остаётся 0; пригоден как заглушка. |

### Дескриптор счётчика

Счётчик, созданный через COUNTER.

<div class="callout warn">
Читайте Value каждый кадр и вызывайте Tick каждый кадр, чтобы продвигать счётчик; счётчик, который вы не запустили или который остановился, игнорирует Tick. Begin, End и Interval — поля, доступные для чтения и записи. SetLoop и SetBounce исключают друг друга. SetEasing только формирует сообщаемое Value; внутри счётчик по-прежнему продвигается линейно. Слушатели получают текущее значение на каждом тике, включая последний.
</div>

| Метод | Описание |
| --- | --- |
| `counter.Value  -> number` | Текущее значение с применённой функцией сглаживания, если она задана; присваивание переводит счётчик на это значение. |
| `counter.Begin  -> number` | Начальное значение (чтение и запись). |
| `counter.End  -> number` | Конечное значение (чтение и запись). |
| `counter.Interval  -> number` | Секунд на единицу значения (чтение и запись). |
| `counter:Start()  -> nil` | Сбрасывает значение в Begin и начинает тикать. |
| `counter:Resume()  -> nil` | Начинает тикать без сброса значения. |
| `counter:Stop()  -> nil` | Останавливает тики. |
| `counter:Pause()  -> nil` | То же, что Stop. |
| `counter:Reset()  -> nil` | Возвращает значение в Begin, не меняя того, тикает ли счётчик. |
| `counter:Tick()  -> nil` | Продвигает значение на один кадр, вызывая слушателей и функцию ended при необходимости. |
| `counter:SetLoop(loop)  -> nil` | Возвращает к Begin, когда значение достигает конца; выключает отскок. |
| `counter:SetBounce(bounce)  -> nil` | Меняет направление, когда значение достигает любого из концов; выключает зацикливание. |
| `counter:GetLoop()  -> boolean` | Включено ли зацикливание. |
| `counter:GetBounce()  -> boolean` | Включён ли отскок. |
| `counter:SetEasing(type, function)  -> nil` | Применяет кривую сглаживания к сообщаемому значению; type — IN, OUT, INOUT или OUTIN, function — LINEAR, SINE, QUAD, CUBIC, QUART, QUINT, EXPO, CIRC, ELASTIC, BACK или BOUNCE (без учёта регистра; неизвестное имя счётчик игнорирует). |
| `counter:ClearEasing()  -> nil` | Убирает сглаживание. |
| `counter:Listen(listener)  -> nil` | Регистрирует функцию, вызываемую с текущим значением на каждом тике. |
| `counter:ClearListeners()  -> nil` | Удаляет всех слушателей. |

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

2D-камера всего экрана: она сдвигает, масштабирует и поворачивает весь отрисованный кадр и добавляет затухающую тряску экрана.

<div class="callout warn">
Регистрируется как глобальный объект GLOBALCAMERA. Управляет тем же преобразованием экрана, что и команды #CAMERA в TJA, и влияет на всё нарисованное, включая выведенные 3D-сцены. Смещения задаются в опорных пикселях 1280x720, поворот — в градусах, а зум 1 означает отсутствие масштабирования. Базовое преобразование сохраняется, пока вы его не измените: вызывайте Update(dt) каждый кадр, чтобы применить его и продвинуть тряску, и Reset() при выходе из сцены, чтобы оно не переносилось в следующую. Собственную камеру 3D-сцены вы задаёте на объекте сцены.
</div>

| Метод | Описание |
| --- | --- |
| `GLOBALCAMERA:SetOffset(x, y)  -> nil` | Сдвигает экран на (x, y) пикселей. |
| `GLOBALCAMERA:SetZoom(sx, sy)  -> nil` | Масштабирует экран с раздельными коэффициентами по X и Y. |
| `GLOBALCAMERA:SetUniformZoom(s)  -> nil` | Масштабирует экран равномерно. |
| `GLOBALCAMERA:SetRotation(deg)  -> nil` | Поворачивает экран вокруг его центра. |
| `GLOBALCAMERA:GetOffsetX()  -> number` | Базовое смещение по X. |
| `GLOBALCAMERA:GetOffsetY()  -> number` | Базовое смещение по Y. |
| `GLOBALCAMERA:GetZoomX()  -> number` | Коэффициент зума по X. |
| `GLOBALCAMERA:GetZoomY()  -> number` | Коэффициент зума по Y. |
| `GLOBALCAMERA:GetRotation()  -> number` | Базовый поворот в градусах. |
| `GLOBALCAMERA:Shake(amplitudePx, seconds, rotAmpDeg?)  -> nil` | Запускает тряску, линейно затухающую от указанной амплитуды в пикселях за указанное число секунд, с необязательным вращательным покачиванием в градусах. Вызов с seconds, равным 0 или меньше, камера игнорирует; новая тряска заменяет текущую, только когда её амплитуда равна или больше. |
| `GLOBALCAMERA.IsShaking  -> boolean` | Истина, пока тряска ещё затухает. |
| `GLOBALCAMERA:Update(dt)  -> nil` | Продвигает тряску на dt секунд (ограничено 0,25) и применяет к экрану базовое преобразование плюс тряску. |
| `GLOBALCAMERA:Reset()  -> nil` | Возвращает камеру в центр, сбрасывает зум и поворот и останавливает тряску. |

```lua
function update(timestamp)
    if INPUT:Pressed("LRed") or INPUT:Pressed("RRed") then GLOBALCAMERA:Shake(18, 0.35) end
    GLOBALCAMERA:Update(fps.deltaTime)
end

function deactivate()
    GLOBALCAMERA:Reset()
end
```

## Перечисление песен

Две глобальные функции сообщают состояние сканирования песен. Используйте их вместе с обратным вызовом afterSongEnum.

| Метод | Описание |
| --- | --- |
| `IsSongsEnumerating()  -> boolean` | Истина, пока выполняется проход перечисления песен. |
| `IsSongsEnumDone()  -> boolean` | Истина после завершения сканирования песен. Ложна до начала сканирования и во время него; IsSongsEnumerating ложна и в незапущенном, и в завершённом состоянии, поэтому, чтобы узнать, что список готов, проверяйте эту функцию. |

## Диагностика

### info

Объект только для чтения с базовым состоянием игры и собственным каталогом модуля.

<div class="callout warn">
Регистрируется как глобальный объект info и создаётся для каждого модуля. Каждое поле вычисляет своё значение при обращении; online опрашивает операционную систему при каждом вашем чтении.
</div>

| Метод | Описание |
| --- | --- |
| `info.playerCount  -> number` | Настроенное число игроков. |
| `info.lang  -> string` | Текущий код языка. |
| `info.gameVersion  -> string` | Версия игры: четыре числа в виде main.major.minor.patch (например, `"0.7.0.0"`). |
| `info.skinName  -> string` | `Name=` текущего скина из его SkinConfig.ini (`"Unknown"`, если его нет). |
| `info.skinVersion  -> string` | `Version=` текущего скина из его SkinConfig.ini, например `"0.7.0.0"` (`"Unknown"`, если её нет). |
| `info.skinCreator  -> string` | `Creator=` текущего скина из его SkinConfig.ini (`"Unknown"`, если его нет). |
| `info.simplemode  -> boolean` | Истина, когда включён Simple Mode. |
| `info.p1IsBlue  -> boolean` | Истина, когда игрок 1 использует синюю сторону. |
| `info.online  -> boolean` | Истина, когда доступен пригодный сетевой интерфейс. |
| `info.dir  -> string` | Каталог этого модуля. |

### fps

Объект только для чтения с таймингом кадров и часами высокого разрешения.

| Метод | Описание |
| --- | --- |
| `fps.deltaTime  -> number` | Секунд, прошедших с предыдущего кадра. |
| `fps.fps  -> number` | Текущее измеренное число кадров в секунду. |
| `fps.ms  -> number` | Монотонные часы в миллисекундах для замера участков Lua по разности значений. |

### debugLog

| Метод | Описание |
| --- | --- |
| `debugLog(message)  -> nil` | Записывает строку в журнал трассировки движка с префиксом, помечающим её как запись из Lua. |

## Другие глобальные объекты

Движок регистрирует эти глобальные объекты в каждом модуле; каждый из них описан на своей странице.

| Глобальный объект | Страница |
| --- | --- |
| `GetSaveFile(player)` | [Игроки и профили](players.md). Внутри ROActivity и фонов возвращает дескриптор только для чтения. |
| `RequestSongList(settings)`, `GenerateSongListSettings()` | [Песни и чарты](songs.md). |
| `MODICONS` | [Песни и чарты](songs.md). |
| `CONFIG`, `DATABASE`, `SHARED`, `STORAGE`, `JSONLOADER`, `INILOADER`, `SQL` | [Данные и хранение](data.md). |
| `TEXTURE`, `CANVAS`, `GRAPHICS`, `TEXT`, `VIDEO`, `COLOR`, `GRADIENT`, `SIZE` | [Графика и текст](graphics.md). |
| `SOUND`, `HITSOUNDSLIST` | [Аудио](audio.md). |
| `INPUT` | [Ввод](input.md). |
| `NAMEPLATE`, `NAMEPLATESLIST`, `CHARACTER`, `CHARACTERLIST`, `PUCHICHARALIST`, `PLAYSTATE`, `THEME`, `LANG` | [Игроки и профили](players.md). |
| `VECTOR`, `VECTOR2`, `VECTOR3`, `VECTOR4`, `MATRIX`, `MATRIX2`, `MATRIX3`, `MATRIX4`, `QUATERNION` | [Математика](math.md). |
| `SONGMOUNT`, `REPLAY`, `DANBUILDER`, `VIRTUALSLOTS` | [Песни и чарты](songs.md). |
| `NET` | [Сетевая игра](networking.md). |
| `SCENE3D`, `MODEL`, `PHYSICS`, `COLLIDERS`, `PATHFIND`, `HEIGHTMAP` | [3D-движок: мир растеризатора](3d.md), [3D-движок: мир трассировщика лучей](3d-raytrace.md), [3D-движок: физика](3d-physics.md) <span class="badge-exp">Экспериментально</span>. |
